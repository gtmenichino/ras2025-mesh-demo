using Geospatial.GDALAssist;
using Geospatial.IO;
using Geospatial.Rasters;
using Geospatial.Transformers;
using Geospatial.Vectors;
using Ras.Layers;
using Ras.Layers.Terrains;
using Utility.Extensions;
using Utility.Progress;

namespace Examples.UpperLevel;

/// <summary>
/// Demonstrates how to create and inspect a RAS Terrain. 
/// </summary>
public static class TerrainCreation
{
    /// <summary>
    /// Creates a terrain dataset by processing and combining multiple raster input files.
    /// Each input raster is optionally reprojected and rounded, then exported as a GeoTIFF and added to the terrain.
    /// </summary>
    /// <param name="rounding">
    /// The rounding factor to apply to raster values. 
    /// If greater than 0, raster values are rounded to the nearest 1/(2^rounding).
    /// </param>
    /// <param name="inputFiles">An array of file paths to the input raster files to be processed and included in the terrain.</param>
    public static void CreateTerrain(string outputFilePath, Projection destProj, int rounding, string[] inputFiles)
    {
        var pr = ProgressReporter.ConsoleWrite();

        var trShell = Terrain.CreateNew(outputFilePath);
        string? trDir = Path.GetDirectoryName(outputFilePath);
        string trName = Path.GetFileNameWithoutExtension(outputFilePath);

        foreach (string sourceFile in inputFiles)
        {
            IRaster<float> rasterizer;

            // this will be populated later with a handle on native memory. 
            IDisposable? cleanup = null;
            try
            {
                // prepare output filepath
                string justFn = Path.GetFileNameWithoutExtension(sourceFile);
                string tiffOut = Path.Combine(trDir!, trName + "." + justFn + ".tif");
                if (File.Exists(tiffOut))
                {
                    throw new Exception("Output file already exists: " + tiffOut.InDoubleQuotes());
                }

                // read the raster| note cleanup is returned here. cleanup is a pointer to the same memory as the rasterizer.
                rasterizer = RasterReader.TryGetBestRasterizer<float>(sourceFile, out bool supportsMT, out cleanup);
                RasterDefinition exportRdef = rasterizer.RasterDefinition;
                IResample<float> outputResampler = rasterizer;

                // reproject if necessary
                Projection srcPrj = GDALRaster.GetProjection(sourceFile);
                if (!srcPrj.IsEqual(destProj))
                {
                    //this puts a wrapper layer around the raster reader and reprojects on the fly
                    outputResampler = Reproject(srcPrj, destProj, rasterizer, ref exportRdef);
                }

                // round if necessary
                if (rounding > 0)
                {
                    outputResampler = outputResampler.WithTransformer(new RoundValueTransformer<float>(RoundBase.Base2, rounding));
                    Console.WriteLine("Rounding Output: (1/" + Math.Pow(2, rounding).ToString() + ")");
                }

                // export processed input tifs.
                TiffExportEngine.ExportWithOverviews(tiffOut, outputResampler, exportRdef, destProj, pr, supportsMT ? Utility.ParallelizationIntent.Parallel : Utility.ParallelizationIntent.Serial);
                trShell.Add(new RasterTerrainInput(trShell, tiffOut));
            }
            finally
            {
                cleanup?.Dispose();
            }
        }
        // save the terrain
        trShell.Save();

        // to validate the terrain, you can check the extent and compute a histogram
        Extent extent = trShell.ValidExtent;
        Console.WriteLine("Terrain Extent: " + extent.UpperLeft + " to " + extent.LowerRight);
        Histogram histogram = trShell.ComputeHistogram(256, 20);
        Console.WriteLine("Terrain Histogram: " + histogram.DebugDisplay() + "\n");
        Console.WriteLine(trShell.DebugDisplayRasterAsHistogram());
        Console.WriteLine(trShell.DebugDisplayNoData(1000));
    }

    private static IResample<float> Reproject(Projection srcProj, Projection destProj, IRaster<float> rasterizer, ref RasterDefinition exportRdef)
    {
        IResample<float> outputResampler;
        var xf = new ReprojectionTransformer(srcProj, destProj);
        outputResampler = rasterizer.WithTransformer(xf);

        if (!exportRdef.TryTransform(xf, out RasterDefinition warpedRaster))
            throw new Exception("Reprojection error.");

        exportRdef = warpedRaster;
        return outputResampler;
    }
}
