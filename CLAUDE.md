# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

This is the HEC-RAS 2025 API examples repository — a C# .NET 9.0 solution demonstrating the HEC-RAS hydraulic modeling API via NuGet packages published by the US Army Corps of Engineers. It includes both console examples and a browser-based mesh generation demo. It is **not** the RAS source code itself; it consumes RAS libraries as NuGet dependencies.

## Repository Structure

```
RAS2025-API/
  src/
    Examples/              ← Console app: HEC-RAS API examples
    MeshDemo.Core/         ← Class library: DTOs and GeoJSON converters
    MeshDemo.Api/          ← ASP.NET Core Web API + SignalR hub
  client/                  ← React frontend (Vite + TypeScript + Leaflet)
  RAS2025-API.sln          ← Solution file (all 3 C# projects)
  nuget.config             ← NuGet sources including HEC-RAS feed
```

## Build Commands

```bash
# Build all C# projects (run from repo root)
dotnet build RAS2025-API.sln

# Build and run the web API
dotnet run --project src/MeshDemo.Api

# Build and run the React frontend (dev mode)
cd client && npm install && npm run dev

# Check latest available RAS NuGet version
nuget search -Source "https://www.hec.usace.army.mil/nexus/repository/ras-nuget-public/" -PreRelease
```

The RAS package version is set via `<RASVersion>` in each `.csproj` that references RAS packages.

## GDAL Dependency

RAS geospatial libraries require GDAL at runtime. `GDALSetup.InitializeMultiplatform()` must be called before any GDAL functionality. GDAL is resolved from:
1. The path passed to `InitializeMultiplatform()` (default in Program.cs: `C:\GDAL`)
2. `C:\Work\GDAL`
3. The `RAS_GDAL` environment variable

Download the HEC-minimal GDAL build from `https://s3.hecdev.net/ras-public-data/ras-GDAL-3.9.1.zip`.

## NuGet Sources

Configured in `nuget.config` at the repo root. The key custom source is `ras-nuget-public` at `https://www.hec.usace.army.mil/nexus/repository/ras-nuget-public/`. NuGet restore picks this up automatically when run from the repo root.

## Architecture

### Console Examples (`src/Examples/`)

#### Two-Tier API Design

- **`UpperLevel/`** — High-level API examples mirroring RAS CLI capabilities: solving plans, creating terrains, mapping results, sampling elevations, reading geospatial data. Start here for standard workflows.
- **`LowerLevel/`** — Low-level API examples with direct access to internals (mesh generation, synthetic solvers, terrain generation). These APIs are **not guaranteed stable**.

### Browser Mesh Demo (`src/MeshDemo.*` + `client/`)

A browser-based proof-of-concept for interactive mesh generation:

- **React frontend** (`client/`): Leaflet map with OpenStreetMap tiles, arc drawing tools, region detection, property editing, and mesh visualization via GeoJSON.
- **ASP.NET Core API** (`src/MeshDemo.Api/`): REST endpoints for mesh computation and defaults. SignalR hub for real-time progress streaming.
- **Shared DTOs** (`src/MeshDemo.Core/`): Data transfer objects and GeoJSON conversion utilities (no RAS dependencies).
- **Mesh computation** lives in `src/Examples/LowerLevel/MeshGeneration.cs` which has access to internal RAS types.

The Vite dev server proxies `/api/*` and `/hubs/*` to the .NET API (default `http://localhost:5000`).

### Key RAS Patterns

- **`OperationResult` / `TryMethod` pattern**: Most RAS operations return `OperationResult` for success/failure with messages (via `GetConcatenatedMessages()`). Check the result before proceeding.
- **`ProgressReporter`**: Pass `ProgressReporter.ConsoleWrite()` to long-running operations for progress output.
- **Project → Plan → Result pipeline**: Load a `Project` from a `.ras` file, get a `Plan`, call `TryPrepareCompute()` to produce a `Result`, then `Compute()`.
- **Important namespace note**: The `Mesh` type is in `Geospatial.Vectors` (not `Geospatial.Vectors.Meshes`). The `Meshes` sub-namespace contains `Cell`, `Face`, `FacePoint`, `MeshPropertyTables`, etc.

### Key NuGet Packages

| Package | Purpose |
|---|---|
| `HEC.RAS.Ras.Core` | Core project/plan/result layer types (`Ras.Layers`) |
| `HEC.RAS.Ras.Engine` | Compute engine, solver (`Ras.Engine`) |
| `HEC.RAS.Geospatial.Core` | Rasters, vectors, meshes, projections (`Geospatial.*`) |
| `HEC.RAS.Geospatial.IO` | Shapefile/Tiff I/O (`Geospatial.IO`) |
| `HEC.RAS.Geospatial.GDALAssist` | GDAL interop (`Geospatial.GDALAssist`) |
| `HEC.RAS.Ras.Mapper` | Result mapping / raster export (`Ras.Mapping`) |
| `HEC.RAS.Ras.Rendering` | Rendering support |
| `HEC.RAS.Ras.Migration` | Project migration tools |

### Entry Points

- **Console examples**: `src/Examples/Program.cs` — configure paths, then call any example method from `Main()`.
- **Web API**: `src/MeshDemo.Api/Program.cs` — starts the ASP.NET Core server.
- **React frontend**: `client/src/App.tsx` — main React application component.

### Example Data

`BerryessaExampleDataHelper` in `src/Examples/Resources/` provides paths into the Berryessa Dam Breach Study dataset (terrains, results, plans, boundary conditions, surface layers). The study directory must be set in `Program.cs`.
