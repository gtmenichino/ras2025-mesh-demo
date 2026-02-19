using Examples.Resources;
using Geospatial.Features;
using Geospatial.GDALAssist;
using Geospatial.GDALAssist.Vectors;
using Geospatial.IO;
using Geospatial.Vectors;
using Utility.Logging;

namespace Examples.UpperLevel;

/// <summary>
/// This class includes examples of how to read and write geospatial data.
/// </summary>
public static class GeospatialData
{
    /// <summary>
    /// Reading data from a shapefile. The example below uses points, but works simlarly for lines and polygons.
    /// </summary>
    public static void ReadDataFromShapefile(string pointShapefilePath)
    {
        //to reproject the points on load, there is an optional argument to this method
        OperationResult success = ShapefileIO.TryRead(pointShapefilePath, out PointFeatureCollection points);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

        //to see what columns exist in the attribute table
        string[] columnNames = points.AttributeTable.Columns.Select(c => c.Name).ToArray();

        //to see what the column types are 
        Type[] columnTypes = points.AttributeTable.Columns.Select(c => c.Type).ToArray();

        //to read data from the table. optional parameter specifies fallback value, otherwise default. 
        double myData = points.AttributeTable.Rows[0].ValueAs<double>("someDoubleDataColumnName");

        //to get the points
        Point myPoints = points[0];
    }

    public static Projection CreateProjection()
    {
        Projection? projection = null;

        string filepath = "../Resources/NAD_1983_StatePlane_California_II_FIPS_0402_Feet.prj";
        projection = new ESRIProjection(filepath);

        string wkt = BerryessaExampleDataHelper.WktProj;
        projection = new WKTProjection(wkt);

        string proj4 = BerryessaExampleDataHelper.Proj4;
        projection = new Proj4Projection(proj4);

        int epsg = BerryessaExampleDataHelper.EpsgProj;
        projection = new EPSGProjection(epsg);

        return projection;
    }

    public static Projection GetVectorProjection(string fileName)
    {
        using VectorDataset vector = new(fileName);
        VectorLayer vectorLayer = vector.GetLayer(0);
        Projection projection = vectorLayer.GetProjection();
        return projection;
    }

    public static Projection GetRasterProjection(string fileName)
    {
        return GDALRaster.GetProjection(fileName);
    }

    // Use Projector to reproject points, or list of points. 
    public static Point ReprojectPoint(Point point, Projection sourceProj, Projection destProj)
    {
        return Projector.TransformPoint(sourceProj, destProj, point);
    }

    //Create a polygon from points. 
    public static Polygon UnitClockwiseSquare()
    {
        Polygon pgon = new()
        {
            { 0, 0 },
            { 0, 1 },
            { 1, 1 },
            { 1, 0 }
        };
        return pgon;
    }

    public static Polyline VerticalLine()
    {
        Polyline pline = new()
        {
            {0,0},
            {0,1}
        };
        return pline;
    }
    

}
