/**
 * Web Worker that runs the .NET WASM mesh engine off the main thread.
 *
 * Communication protocol:
 *   Main → Worker: { type: 'init' }           Initialize the WASM runtime
 *   Main → Worker: { type: 'compute', requestJson }  Compute a mesh
 *   Worker → Main: { type: 'ready' }           Engine is loaded
 *   Worker → Main: { type: 'progress', message }  Progress update
 *   Worker → Main: { type: 'result', buffer }  Binary mesh result (transferable)
 *   Worker → Main: { type: 'error', message }  Error during computation
 */

// Interface for the exported C# methods
interface MeshEngineExports {
  computeMesh: (requestJson: string) => Uint8Array;
}

let meshEngine: MeshEngineExports | null = null;

// Proxy worker console — only forward errors and warnings to suppress .NET runtime noise
for (const level of ['error', 'warn'] as const) {
  const orig = console[level];
  (console as unknown as Record<string, unknown>)[level] = (...args: unknown[]) => {
    orig.apply(console, args);
    const text = args.map(a => typeof a === 'string' ? a : JSON.stringify(a)).join(' ');
    if (text) self.postMessage({ type: 'progress', message: `[wasm:${level}] ${text}` });
  };
}

// Register the progress callback that C# [JSImport] calls
(globalThis as Record<string, unknown>).wasmProgress = (message: string) => {
  self.postMessage({ type: 'progress', message });
};

async function initEngine(): Promise<void> {
  try {
    self.postMessage({ type: 'progress', message: 'Importing dotnet.js...' });
    // Derive base path from this worker's URL to handle subpath deployments (e.g. GitHub Pages)
    const base = self.location.href.replace(/assets\/.*$/, '');
    const wasmUrl = `${base}wasm/_framework/dotnet.js`;
    const dotnetModule = await import(/* @vite-ignore */ wasmUrl);
    const dotnet = dotnetModule.dotnet;

    self.postMessage({ type: 'progress', message: 'Creating .NET WASM runtime...' });
    const { setModuleImports, getAssemblyExports, getConfig } = await dotnet
      .withDiagnosticTracing(false)
      .withConfigSrc('./blazor.boot.json')
      .create();

    self.postMessage({ type: 'progress', message: 'Registering JS imports...' });
    setModuleImports('main.js', {
      wasmProgress: (message: string) => {
        self.postMessage({ type: 'progress', message });
      },
    });

    self.postMessage({ type: 'progress', message: 'Loading assembly exports...' });
    const config = getConfig();
    const exports = await getAssemblyExports(config.mainAssemblyName);

    meshEngine = {
      computeMesh: exports.MeshEngine.Wasm.MeshEngineInterop.ComputeMesh,
    };

    self.postMessage({ type: 'ready' });
  } catch (err) {
    self.postMessage({
      type: 'error',
      message: `Failed to initialize WASM engine: ${err instanceof Error ? err.message : String(err)}`,
    });
  }
}

function computeMesh(requestJson: string): void {
  if (!meshEngine) {
    self.postMessage({ type: 'error', message: 'WASM engine not initialized' });
    return;
  }

  try {
    // Call the C# [JSExport] method — returns a Uint8Array
    const resultBytes = meshEngine.computeMesh(requestJson);

    // Copy to an ArrayBuffer for transfer
    const buffer = resultBytes.buffer.slice(
      resultBytes.byteOffset,
      resultBytes.byteOffset + resultBytes.byteLength,
    );

    // Transfer the buffer (zero-copy) to the main thread
    self.postMessage({ type: 'result', buffer }, { transfer: [buffer] });
  } catch (err) {
    self.postMessage({
      type: 'error',
      message: `Mesh computation failed: ${err instanceof Error ? err.message : String(err)}`,
    });
  }
}

// Handle messages from the main thread
// IMPORTANT: Use addEventListener instead of setting self.onmessage directly.
// Setting onmessage causes dotnet.js to misidentify this worker as a pthread
// (managed by a main thread), which prevents asset-ready promises from resolving
// and makes dotnet.create() hang forever.
self.addEventListener('message', (event: MessageEvent) => {
  const data = event.data;

  switch (data.type) {
    case 'init':
      initEngine();
      break;

    case 'compute':
      computeMesh(data.requestJson);
      break;

    default:
      console.warn('Unknown message type:', data.type);
  }
});
