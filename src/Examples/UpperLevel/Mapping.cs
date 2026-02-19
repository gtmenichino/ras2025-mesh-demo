using Geospatial;
using Geospatial.GDALAssist;
using Geospatial.IO;
using Geospatial.IO.Rasters;
using Geospatial.Rasters;
using Geospatial.Vectors;
using Geospatial.Vectors.Meshes;
using Ras.Layers;
using Ras.Mapping;
using Ras.Output;
using Utility.Progress;

namespace Examples.UpperLevel;

public static class Mapping
{
    #region Profile Maps
    // Profile Maps are the most standard, simple way to write RAS Results to a tif. 
    // They take single profile of results (a timestep) and write it to a tif with the 
    // user specified projection and cell size.

    public static void CreateProfileMapFromResult(Result result, Terrain terrain, string outputFilePath)
    {
        //settings 
        MapTypes mt = MapTypes.Depth;
        int pfIdx = 0;
        double cellSize = 10; 
        Projection destPrj = new EPSGProjection(4232); //arbitrary different projection
        ProgressReporter pr = ProgressReporter.ConsoleWrite(true); 

        Projection sourcePrj = terrain.TryGetProjection();

        //ResultMapResampler takes a result at model resolution and resamples it to the specified resolution "cellSize"
        var res = new ResultMapResampler(mt, result.BaseOutputBlock, terrain, result.Geometry.FlowAreaLayer.AllPropertyTables());
        IResample<float> profile = res.AsSingleProfile(pfIdx);
        Extent ext = result.Geometry.HydraulicExtent;
        RasterDefinition rdef = new(ext, cellSize);

        ///******************************************************
        ///Reprojection Here
        Reproject(sourcePrj, destPrj, ref profile, ref rdef);
        ///******************************************************

        TiffExportEngine.ExportWithOverviews(outputFilePath, profile, rdef, sourcePrj, pr);
    }

    /// <summary>
    /// Reprojects the results into the destination projection
    /// </summary>
    private static void Reproject(Projection srcProj, Projection destProj, ref IResample<float> profileResults, ref RasterDefinition rdef)
    {
        ReprojectionTransformer xf = new(srcProj, destProj);
        IResample<float> warpedMap = profileResults.WithTransformer(xf);

        if (!rdef.TryTransform(xf, out RasterDefinition wmRdef))
            throw new Exception("Reprojection error.");

        profileResults = warpedMap;
        rdef = wmRdef;
    }

    #endregion

    #region Calculated Maps
    ///Calculated Maps are a way to write a map of a calculated result, such as a max depth map, or a duration map.
    ///These maps differ from profile maps in that they are created from value calculated from multiple profiles accumulated into one, rather than
    ///being the spatail representation of a single point in time.
    
    public static void CreateMaxDepthMapFromResult(string resultPath, string terrainPath, string outputFilePath)
    {
        //settings
        //Lower timesteps decrease memory usage, but increase disk I/0. Higher timesteps increase memory usage, but decrease disk I/O.
        //This value is a performance consideration and does not impact result.
        var options = new CalculatedMapTuningParams { TimestepsPerChunk = 100 };
        ProgressReporter pr = ProgressReporter.ConsoleWrite(true);
        MapTypes mt = MapTypes.Depth;
        double cellSize = 10;
        
        Result result = new(resultPath);
        Terrain terr = new(terrainPath);
        Projection prj = terr.TryGetProjection();
    
        //result props
        IHorizontalOutputBlock baseOutputBlock = result.BaseOutputBlock;
        Geometry geometry = result.Geometry;
        MeshPropertyTables[] tables = geometry.FlowAreaLayer.AllPropertyTables();
        Extent hydraulicExtent = geometry.HydraulicExtent;

        //mapper setup
        MapperCache mapperCache = new(baseOutputBlock, tables);
        mapperCache.SetTimestepCacheCount(options.TimestepsPerChunk);
        var mapper = Mapper.CreateMapper(mt, baseOutputBlock, tables, mapperCache);
        //The accumulation function, for every sampled point in the map takes the current val for that location, the cached value, and returns the new value for the cache. 
        // the func, Max is just keeping a running account of the maximum value through time. 
        Func<float, float, float> accumulator = StaticMapAccumulators.Max;
        StaticMapComputer staticMapComputer = new(geometry, terr, mapper, accumulator);

        //output setup
        RasterDefinition rasterDefinition = new(hydraulicExtent, cellSize);
        DiskCacheWriter<float> diskCacheWriter = new(rasterDefinition, Constants.NoDataF);
        var geoTiffWriter = GeoTiffWriter<float>.JustBaseLevel(outputFilePath, rasterDefinition, Constants.NoDataF, prj);

        //compute and write
        CalculatedMapEngine.ComputeAcrossTimeAndSpace(geoTiffWriter.BaseWriter, staticMapComputer, diskCacheWriter, options, pr);
        geoTiffWriter.Dispose();
    }
    #endregion
}
