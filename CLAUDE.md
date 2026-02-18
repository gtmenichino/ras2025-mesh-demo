# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

This is the HEC-RAS 2025 API examples repository — a C# .NET 9.0 console application demonstrating the HEC-RAS hydraulic modeling API via NuGet packages published by the US Army Corps of Engineers. It is **not** the RAS source code itself; it consumes RAS libraries as NuGet dependencies.

## Build Commands

```bash
# Restore and build (run from repo root)
dotnet build

# Check latest available RAS NuGet version
nuget search -Source "https://www.hec.usace.army.mil/nexus/repository/ras-nuget-public/" -PreRelease
```

The RAS package version is set once via `<RASVersion>` in `Examples/Examples.csproj` and shared across all package references. To target a different RAS version, change only that property.

## GDAL Dependency

RAS geospatial libraries require GDAL at runtime. `GDALSetup.InitializeMultiplatform()` must be called before any GDAL functionality. GDAL is resolved from:
1. The path passed to `InitializeMultiplatform()` (default in Program.cs: `C:\GDAL`)
2. `C:\Work\GDAL`
3. The `RAS_GDAL` environment variable

Download the HEC-minimal GDAL build from `https://s3.hecdev.net/ras-public-data/ras-GDAL-3.9.1.zip`.

## NuGet Sources

Configured in `nuget.config` at the repo root. The key custom source is `ras-nuget-public` at `https://www.hec.usace.army.mil/nexus/repository/ras-nuget-public/`. NuGet restore picks this up automatically when run from the repo root.

## Architecture

### Two-Tier API Design

- **`Examples/UpperLevel/`** — High-level API examples mirroring RAS CLI capabilities: solving plans, creating terrains, mapping results, sampling elevations, reading geospatial data. Start here for standard workflows.
- **`Examples/LowerLevel/`** — Low-level API examples with direct access to internals (mesh generation, synthetic solvers, terrain generation). These APIs are **not guaranteed stable**.

### Key RAS Patterns

- **`OperationResult` / `TryMethod` pattern**: Most RAS operations return `OperationResult` for success/failure with messages (via `GetConcatenatedMessages()`). Check the result before proceeding. `OperationResult` is developer-facing flow control; `ProgressReporter` is user-facing.
- **`ProgressReporter`**: Pass `ProgressReporter.ConsoleWrite()` to long-running operations for progress output.
- **Project → Plan → Result pipeline**: Load a `Project` from a `.ras` file, get a `Plan`, call `TryPrepareCompute()` to produce a `Result`, then `Compute()`. Alternatively, solve directly from a ready-to-run (`.r2r.h5`) file.
- **Reprojection**: Wrap rasters/resamplers with `WithTransformer(new ReprojectionTransformer(...))` for on-the-fly coordinate transformation.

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

### Entry Point

`Examples/Program.cs` — configure the Berryessa example data path and GDAL path, then call any example method from `Main()`.

### Example Data

`BerryessaExampleDataHelper` in `Examples/Resources/` provides paths into the Berryessa Dam Breach Study dataset (terrains, results, plans, boundary conditions, surface layers). The study directory must be set in `Program.cs`.
