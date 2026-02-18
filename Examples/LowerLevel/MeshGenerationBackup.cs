using Amazon.S3.Model;
using Amazon.Util.Internal;
using Geospatial.Vectors;
using Geospatial.Vectors.Meshes;
using Geospatial.Vectors.Topology;
using OSGeo.GDAL;
using RasMapperLib;
using Utility.Progress;

namespace Examples.LowerLevel;

/// <summary>
/// This clss shows examples of creating meshes from code. 
/// </summary>
public static class MeshGeneration
{
    /// <summary>
    /// Flat bottom, 4-cell mesh with an nValue of .04
    /// </summary>
    public static Mesh FourCellFlatMesh(out MeshPropertyTables props)
    {
        /*                                  (2,2)
         *    fp0_____f1____fp1____f2_____fp2
         *      |            |            |
         *      |            f9           |
         *    f0|     c0     |     c1     |f3
         *      |            |            |
         *   fp7|_____f8____fp8____f10____|fp3
         *      |            |            |
         *      |            |            |
         *    f7|     c2    f11    c3     |f4
         *      |            |            |
         *      |____________|____________|
         *    fp6    f6     fp5    f5     fp4
         * (0,0)
         * 
         */

        // Each cell is 1x1
        var ext = new Extent(0, 2, 0, 2);
        var pg = Polygon.FromExtent(ext);

        int cellCt = 4;
        int faceCt = 12;

        // flat surface at 0, and nvalue of/04 
        float cMinElev = 0;
        float mann = .04f;

        // perimeter faces have enforced CCW orientation - fpA is further CW than fpB
        var f0 = new Face(0, -1) { fpA = 0, fpB = 7 };
        var f1 = new Face(0, -1) { fpA = 1, fpB = 0 };
        var f2 = new Face(1, -1) { fpA = 2, fpB = 1 };
        var f3 = new Face(1, -1) { fpA = 3, fpB = 2 };
        var f4 = new Face(3, -1) { fpA = 4, fpB = 3 };
        var f5 = new Face(3, -1) { fpA = 5, fpB = 4 };
        var f6 = new Face(2, -1) { fpA = 6, fpB = 5 };
        var f7 = new Face(2, -1) { fpA = 7, fpB = 6 };
        var f8 = new Face(2, 0) { fpA = 8, fpB = 7 };
        var f9 = new Face(0, 1) { fpA = 8, fpB = 1 };
        var f10 = new Face(1, 3) { fpA = 8, fpB = 3 };
        var f11 = new Face(3, 2) { fpA = 8, fpB = 5 };
        var faces = new[] { f0, f1, f2, f3, f4, f5, f6, f7, f8, f9, f10, f11 };


        float[] cMinElevs = new float[cellCt];
        for (int i = 0; i < cellCt; i++)
            cMinElevs[i] = cMinElev;


        var cellCenters = new List<Point>
        {
            new(.5, 1.5),
            new(1.5, 1.5),
            new(.5, .5),
            new(1.5, .5)
        };

        // CCW
        Cell c0, c1, c2, c3;
        //Face numbers correspond to the f# in diagram above. 
        c0.Faces = new[] { 1, 0, 8, 9 }; //top left quadrant above. 
        c1.Faces = new[] { 2, 9, 10, 3 };
        c2.Faces = new[] { 8, 7, 6, 11 };
        c3.Faces = new[] { 10, 11, 5, 4 };

        var cells = new[] { c0, c1, c2, c3 };

        //Geospatial.Vectors.Topology.MeshExtensions.BuildConceptualMesh()

        Ras.Layers.Project project = new Ras.Layers.Project("Project");
        Ras.Layers.Geometry geo = new Ras.Layers.Geometry("mesh",project);

        //In a simple web map view, the user draws arcs (line segments) to define a polygon. A polygon can either have 1 or multiple arcs (line segments to it).

        //Get a drawn polygon from the map view, with a list of the arcs that define it. Each arc has a start and end point.

        //Add each of the arcs to the topology, and then we can use the topology to build the mesh.
        geo.TopologyLayer.Topology.AddPolylineAsArc(pline,0.001);

        //The first point of the first arc is the pt for the region control point. Get it as a pt.
        Geospatial.Vectors.Point newpt1 = ;

        //Add the polygon to the topology as a region
        int outCtrlPtId = -1 ;
        geo.TopologyLayer.Topology.AddRegionControlPoint(newpt1, out outCtrlPtId);

        //Add new meshregiondata
        Geospatial.Vectors.Topology.MeshRegionMetadata data1 = new Geospatial.Vectors.Topology.MeshRegionMetadata();
        data1.SizeFunction = SizeFunction.Constant;
        data1.PatchType = PatchType.TrianglePaver;
        data1.ConstantSize = 100f;
        data1.SecondaryConstantSize = 100f;
        data1.RotationDegrees = 0f;
        data1.RegionRecipe = null;
        data1.StretchRate = 0.2f;
        data1.MultipointPrecision = 1f;
        data1.SizeTolerance = 1f;
        String recipe = "Default()";
        geo.TopologyLayer.Topology.SetControlPointData(outCtrlPtId, data1.PatchType, data1.SizeFunction, data1.ConstantSize, data1.StretchRate, data1.SecondaryConstantSize, data1.RotationDegrees, recipe, data1.MultipointPrecision, data1.SizeTolerance);

        Utility.Progress.ProgressReporter pr = ProgressReporter.ConsoleWrite();
        //Utility.Progress.ProgressReporter pr2 = new ProgressReporter();

        geo.RecomputeMesh(pr);

        //if (tableRow["SizeFunction"] == null)
        //{
        //    tableRow["SizeFunction"] = SizeFunction.Constant;
        //}
        //if (tableRow["PatchType"] == null)
        //{
        //    tableRow["PatchType"] = PatchType.TrianglePaver;
        //}
        //else if ((int)tableRow["PatchType"] == 1)
        //{
        //    tableRow["PatchType"] = PatchType.Quad;
        //}
        //if (tableRow["ConstantSize"] == null)
        //{
        //    tableRow["ConstantSize"] = 100f;
        //}
        //if (tableRow["SecondaryConstantSize"] == null)
        //{
        //    tableRow["SecondaryConstantSize"] = 100f;
        //}
        //if (tableRow["RotationDegrees"] == null)
        //{
        //    tableRow["RotationDegrees"] = 0f;
        //}
        //if (tableRow["Recipe"] == null)
        //{
        //    tableRow["Recipe"] = "Default()";
        //}
        //if (tableRow["StretchRate"] == null)
        //{
        //    tableRow["StretchRate"] = 0.2f;
        //}
        //if (tableRow["Multipoint"] == null)
        //{
        //    tableRow["Multipoint"] = 1f;
        //}
        //if (tableRow["TINResolution"] == null)
        //{
        //    tableRow["TINResolution"] = 1f;
        //}
        //if (tableRow["SizeTolerance"] == null)
        //{
        //    tableRow["SizeTolerance"] = 1f;



        // I suspect perimeter facepoints have enforced orientation too, but not positive which direction TODO:
        //Facepoints establish include the xy coordinate in teh constructor, and the id of the attached faces in the Faces property.
        var fp0 = new FacePoint(0, 2) { Faces = [0, 1] };
        var fp1 = new FacePoint(1, 2) { Faces = [1, 9, 2] };
        var fp2 = new FacePoint(2, 2) { Faces = [2, 3] };
        var fp3 = new FacePoint(2, 1) { Faces = [3, 10, 4] };
        var fp4 = new FacePoint(2, 0) { Faces = [4, 5] };
        var fp5 = new FacePoint(1, 0) { Faces = [5, 11, 6] };
        var fp6 = new FacePoint(0, 0) { Faces = [6, 7] };
        var fp7 = new FacePoint(0, 1) { Faces = [7, 8, 0] };
        var fp8 = new FacePoint(1, 1) { Faces = [8, 11, 10, 9] };
        var facepoints = new[] { fp0, fp1, fp2, fp3, fp4, fp5, fp6, fp7, fp8 };

        //This establishes the geometric mesh without property tables completed. Those are created below. 
        var retn = new Mesh(pg, cells, faces, facepoints, cellCenters.ToArray(), null);

        props = MeshPropertyTables.CreateEmpty(retn);
        props.InitCellTables(cellCt * 2); //why *2?
        props.InitFaceTables(faceCt * 2); //why *2?

        // I don't think we do this before we send it to the engine in v6,
        // but it's easier to inject a final point
        // to tell the engines about the exact cell surface area.
        for (int i = 0; i < cellCt; i++)
        {
            props.CellTableStart[i] = i * 2;
            props.CellTableCount[i] = 2;

            props.CellElevationTable[i * 2] = 0;
            props.CellVolumeTable[i * 2] = 0;

            // Cell area is 1
            props.CellElevationTable[i * 2 + 1] = .1f;
            props.CellVolumeTable[i * 2 + 1] = .1f;
        }

        // Compute from above inputs
        props.ComputeCellWettedAreaTables();

        for (int i = 0; i < faceCt; i++)
        {
            props.FaceTableStart[i] = i * 2;
            props.FaceTableCount[i] = 2;

            props.FaceElevationTable[i * 2] = 0;
            props.FaceAreaTable[i * 2] = 0;

            // Length is 1
            props.FaceElevationTable[i * 2 + 1] = .1f;
            props.FaceAreaTable[i * 2 + 1] = .1f;

            props.FaceManningsTable[i * 2] = mann;
            props.FaceManningsTable[i * 2 + 1] = mann;

            props.FaceWettedPerimeterTable[i * 2] = 0;
            props.FaceWettedPerimeterTable[i * 2 + 1] = 1;
        }

        // Compute from above inputs
        props.ComputeFaceHydraulicRadiusTables();
        return retn;
    }


}