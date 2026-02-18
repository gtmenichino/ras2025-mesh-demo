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
    /// Test case that demonstrates how to create a polygon mesh from user input. In this example, the user draws a polygon on the map view, and we use that polygon to create a mesh.
    /// </summary>
    public static bool CreatePolygonMeshFromUserInput()
    {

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

        //this should be the mesh if it succeeds, otherwise it will throw an exception with the error message.
        Object OpResult = geo.RecomputeMesh(pr);

        //the final mesh will be added to the flow area layer of the geometry ("CALLED MESH in RAS2025")
        int countMesh = geo.FlowAreaLayer.AsMeshCollection().Count();

        return true;
    }


}