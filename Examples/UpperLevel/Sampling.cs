using Geospatial.Features;
using Geospatial.GDALAssist;
using Geospatial.IO;
using Geospatial.Vectors;
using Ras.Layers;
using Ras.Mapping;

namespace Examples.UpperLevel;

public static class Sampling
{
    /// <summary>
    /// This is an example of reading points from shapefile and querying a tiff for their elevations.
    /// </summary>
    /// <returns></returns>
    public static float[] GetElevationDataFromTiff(string tiffPath, string pointShapefilePath)
    {
        // read in points 
        Projection targetProj = GDALRaster.GetProjection(tiffPath);
        Memory<Point> memPoints = LoadPointsFromShapefile(targetProj, pointShapefilePath);

        GdalBandedRaster<float> resultsGrid = new(tiffPath);
        float[] elevations = new float[memPoints.Length];
        resultsGrid.SamplePoints(memPoints, 0, elevations);
        return elevations;
    }

    /// <summary>
    /// Load points from a shapefile, establish projection. For loading points from other sources refer to Geospatial Helpers
    /// </summary>
    private static Memory<Point> LoadPointsFromShapefile(Projection destProj, string pointShapefilePath)
    {
        ShapefileIO.TryRead(pointShapefilePath, out PointFeatureCollection points, destProj);
        Memory<Point> memPoints = points.Features.ToArray();
        return memPoints;
    }

    /// <summary>
    /// This is an example of reading points from shapefile and querying a RAS terrain for their elevations. 
    /// </summary>
    public static float[] GetElevationDataFromRASTerrain(string terrainfile, string pointShapefilePath)
    {
        // read in points 
        Terrain terrain = new(terrainfile);
        Projection targetProj = terrain.TryGetProjection();
        Memory<Point> memPoints = LoadPointsFromShapefile(targetProj, pointShapefilePath);

        float[] elevations = new float[memPoints.Length];
        terrain.SamplePoints(memPoints, elevations);
        return elevations;
    }

    /// <summary>
    /// Sample depths from a Ras Result.
    /// </summary>
    public static float[] GetDepthsFromRASResult(string resultFile, string terrainfile, string pointShapefilePath)
    {
        // read in points 
        Terrain terrain = new(terrainfile);
        Projection targetProj = terrain.TryGetProjection();

        Memory<Point> memPoints = LoadPointsFromShapefile(targetProj, pointShapefilePath);
        float[] depths = new float[memPoints.Length];
        Result res = new(resultFile);

        //Changing MapType changes the return variable result.
        ResultMapResampler map = new(MapTypes.Depth, res.BaseOutputBlock, terrain, res.Geometry.FlowAreaLayer.AllPropertyTables());
        map.SamplePoints(memPoints, res.BaseOutputBlock.ProfileCount - 1, depths);
        return depths;
    }
}
