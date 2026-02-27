// Entry point for the .NET WASM runtime.
// This file is referenced by WasmMainJSPath in the .csproj.
// The actual interop is done via [JSExport]/[JSImport] attributes in C#.
import { dotnet } from './_framework/dotnet.js';

const { setModuleImports, getAssemblyExports, getConfig } = await dotnet
  .withDiagnosticTracing(false)
  .create();

// Register JS functions that C# can call via [JSImport]
setModuleImports('main.js', {
  wasmProgress: (message) => {
    if (typeof globalThis.wasmProgress === 'function') {
      globalThis.wasmProgress(message);
    }
  },
});

const config = getConfig();
const exports = await getAssemblyExports(config.mainAssemblyName);

// Expose the C# exports to the global scope for the worker to call
globalThis.__meshEngine = {
  computeMesh: exports.MeshEngine.Wasm.MeshEngineInterop.ComputeMesh,
};

// Signal that the engine is ready
if (typeof globalThis.onMeshEngineReady === 'function') {
  globalThis.onMeshEngineReady();
}
