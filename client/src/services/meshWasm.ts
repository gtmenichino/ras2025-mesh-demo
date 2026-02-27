/**
 * WASM lifecycle manager.
 * Loads the .NET WASM runtime and exposes the mesh computation API.
 *
 * The engine is loaded eagerly when the app mounts (during the drawing phase).
 * By the time the user draws arcs and clicks "Compute", the engine should be ready.
 */

type ProgressCallback = (message: string) => void;

interface WorkerMessage {
  type: 'init' | 'compute';
  requestJson?: string;
}

interface WorkerResponse {
  type: 'ready' | 'progress' | 'result' | 'error';
  message?: string;
  buffer?: ArrayBuffer;
}

let worker: Worker | null = null;
let engineReady = false;
let initPromise: Promise<void> | null = null;

// Queue of pending computation resolvers
let pendingResolve: ((buffer: ArrayBuffer) => void) | null = null;
let pendingReject: ((error: Error) => void) | null = null;
let progressCallback: ProgressCallback | null = null;

function handleWorkerMessage(event: MessageEvent<WorkerResponse>) {
  const data = event.data;

  switch (data.type) {
    case 'ready':
      engineReady = true;
      break;

    case 'progress':
      if (progressCallback && data.message) {
        progressCallback(data.message);
      }
      break;

    case 'result':
      if (pendingResolve && data.buffer) {
        pendingResolve(data.buffer);
        pendingResolve = null;
        pendingReject = null;
      }
      break;

    case 'error':
      if (pendingReject) {
        pendingReject(new Error(data.message || 'WASM computation failed'));
        pendingResolve = null;
        pendingReject = null;
      }
      break;
  }
}

/**
 * Initializes the WASM mesh engine in a Web Worker.
 * Call this eagerly when the app mounts.
 */
export function initMeshEngine(onProgress?: ProgressCallback): Promise<void> {
  if (initPromise) return initPromise;

  progressCallback = onProgress || null;

  initPromise = new Promise<void>((resolve, reject) => {
    try {
      worker = new Worker(
        new URL('./meshWasmWorker.ts', import.meta.url),
        { type: 'module' },
      );

      const timeout = setTimeout(() => {
        reject(new Error('WASM engine initialization timed out after 30s'));
      }, 30_000);

      worker.onmessage = (event: MessageEvent<WorkerResponse>) => {
        if (event.data.type === 'ready') {
          clearTimeout(timeout);
          engineReady = true;
          resolve();
        } else if (event.data.type === 'error') {
          clearTimeout(timeout);
          reject(new Error(event.data.message || 'WASM engine initialization failed'));
        }
        handleWorkerMessage(event);
      };

      worker.onerror = (err) => {
        clearTimeout(timeout);
        reject(new Error(`WASM Worker error: ${err.message}`));
      };

      // Tell the worker to initialize the WASM engine
      worker.postMessage({ type: 'init' } as WorkerMessage);
    } catch (err) {
      reject(err);
    }
  });

  return initPromise;
}

/**
 * Returns whether the WASM engine is loaded and ready.
 */
export function isEngineReady(): boolean {
  return engineReady;
}

/**
 * Computes a mesh via the WASM engine running in a Web Worker.
 *
 * @param requestJson JSON string with arcs (projected coords), metadata, arc metadata
 * @param onProgress Callback for progress messages from the engine
 * @returns Binary mesh data (ArrayBuffer) compatible with parseBinaryMesh()
 */
export async function computeMeshWasm(
  requestJson: string,
  onProgress?: ProgressCallback,
): Promise<ArrayBuffer> {
  if (!worker) {
    throw new Error('WASM engine not initialized. Call initMeshEngine() first.');
  }

  // Wait for engine to be ready if still loading
  if (!engineReady && initPromise) {
    await initPromise;
  }

  progressCallback = onProgress || null;

  return new Promise<ArrayBuffer>((resolve, reject) => {
    pendingResolve = resolve;
    pendingReject = reject;

    // Re-attach the message handler to use the computation callbacks
    worker!.onmessage = handleWorkerMessage;

    worker!.postMessage({
      type: 'compute',
      requestJson,
    } as WorkerMessage);
  });
}
