using Geospatial.GDALAssist;
using Geospatial.IO;
using Geospatial.Vectors;
using Geospatial.Vectors.Meshes;
using Geospatial.Vectors.Topology;
using MeshDemo.Core.Converters;
using MeshDemo.Core.Models;

using Utility.Progress;

namespace Examples.LowerLevel;

/// <summary>
/// This class shows examples of creating meshes from code.
/// </summary>
public static class MeshGeneration
{
    private static readonly string DataDir = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data"));

    // Per-mesh storage for downloads
    private static readonly Dictionary<string, (Ras.Layers.Project Project, Ras.Layers.Geometry Geometry, int EpsgCode)> _storedMeshes = new();

    public static void StoreMesh(string meshId, Ras.Layers.Project project, Ras.Layers.Geometry geometry, int epsgCode)
        => _storedMeshes[meshId] = (project, geometry, epsgCode);

    public static (Ras.Layers.Project Project, Ras.Layers.Geometry Geometry, int EpsgCode)? GetStoredMesh(string meshId)
        => _storedMeshes.TryGetValue(meshId, out var entry) ? entry : null;

    public static bool RemoveStoredMesh(string meshId)
        => _storedMeshes.Remove(meshId);

    /// <summary>
    /// Cleans the data workspace directory so each mesh computation starts fresh.
    /// </summary>
    public static void CleanWorkspace()
    {
        if (Directory.Exists(DataDir))
        {
            foreach (var file in Directory.EnumerateFiles(DataDir))
            {
                if (Path.GetFileName(file) == ".gitkeep") continue;
                File.Delete(file);
            }
            foreach (var dir in Directory.EnumerateDirectories(DataDir))
                Directory.Delete(dir, true);
        }
        else
        {
            Directory.CreateDirectory(DataDir);
        }
    }

    /// <summary>
    /// Creates a polygon mesh from user-drawn arcs. The arcs define the boundary of a region,
    /// and mesh parameters control the generated mesh properties.
    /// </summary>
    /// <param name="arcs">List of polylines representing the arcs that define the polygon boundary.</param>
    /// <param name="metadata">Mesh region metadata controlling patch type, size function, etc.</param>
    /// <param name="reporter">Progress reporter for streaming status updates.</param>
    /// <param name="log">Callback for sending messages to the web console.</param>
    /// <returns>The Geometry object containing the computed mesh.</returns>
    public static (Ras.Layers.Project Project, Ras.Layers.Geometry Geometry, List<Point> Boundary) CreatePolygonMeshFromUserInput(
        List<Polyline> arcs,
        MeshRegionMetadata metadata,
        ProgressReporter reporter,
        Action<string> log,
        List<ArcMetadataDto?>? arcMetadataList = null,
        int projectionCode = 3857)
    {
        CleanWorkspace();

        Ras.Layers.Project project = Ras.Layers.Project.CreateInMemory("Project");

        Ras.Layers.ProjectionDefinition projDef = new Ras.Layers.ProjectionDefinition(
            Ras.Layers.ProjectionType.EPSG, projectionCode.ToString());
        project.ProjectionDefinition = projDef;


        Ras.Layers.Geometry geo = Ras.Layers.Geometry.CreateInMemory("Geometry");
        project.AddGeometry(geo);

        // --- Phase 1: Validate arcs ---
        foreach (var arc in arcs)
        {
            if (arc == null || arc.PointCount < 2)
                throw new InvalidOperationException("bad polyline");
        }

        // --- Phase 2: Chain arcs into a continuous boundary ---
        // Arcs arrive in chain order (via ArcIds) but individual arcs may be
        // pointing in the wrong direction. Orient each arc so its start connects
        // to the previous arc's end, forming a continuous ring.
        // Tolerance in projected coordinate units (typically meters or feet)
        const double tolerance = 1.0;
        var oriented = new List<List<Point>>();

        for (int i = 0; i < arcs.Count; i++)
        {
            var pts = arcs[i].Points.ToList();

            if (i == 0)
            {
                // First arc: check if its end connects to the second arc's start or end.
                // If not, reverse it so the chain can continue.
                if (arcs.Count > 1)
                {
                    var nextPts = arcs[1].Points.ToList();
                    Point thisEnd = pts[^1];
                    bool connectsForward = PointsClose(thisEnd, nextPts[0], tolerance)
                                        || PointsClose(thisEnd, nextPts[^1], tolerance);
                    if (!connectsForward)
                        pts.Reverse();
                }
            }
            else
            {
                // Subsequent arcs: orient so start matches previous arc's end
                Point prevEnd = oriented[i - 1][^1];
                if (!PointsClose(pts[0], prevEnd, tolerance))
                    pts.Reverse();
            }

            oriented.Add(pts);
        }

        // Build the full boundary (skip duplicate junction points)
        var boundary = new List<Point>(oriented[0]);
        for (int i = 1; i < oriented.Count; i++)
        {
            // Skip first point of each subsequent arc (it duplicates previous arc's end)
            for (int j = 1; j < oriented[i].Count; j++)
                boundary.Add(oriented[i][j]);
        }

        // Compute centroid from the boundary
        double sumX = 0, sumY = 0;
        foreach (var pt in boundary)
        {
            sumX += pt.X;
            sumY += pt.Y;
        }
        Point centroid = new(sumX / boundary.Count, sumY / boundary.Count);

        // --- Phase 3: Add topology (nodes + arcs) ---
        var topo = geo.TopologyLayer.Topology;

        for (int i = 0; i < oriented.Count; i++)
        {
            var pts = oriented[i];
            Point startPt = pts[0];
            Point endPt = pts[^1];

            // Find or create start node
            int startNodeIndex;
            if (topo.HitTestNode(startPt, tolerance, out var foundStart))
            {
                startNodeIndex = foundStart;
            }
            else
            {
                topo.AddNode(startPt);
                startNodeIndex = topo.Nodes.Count - 1;
            }

            // Find or create end node
            int endNodeIndex;
            if (topo.HitTestNode(endPt, tolerance, out var foundEnd))
            {
                endNodeIndex = foundEnd;
            }
            else
            {
                topo.AddNode(endPt);
                endNodeIndex = topo.Nodes.Count - 1;
            }

            // Add the arc with correct node indices
            int fid = -1;

            topo.AddArc(startNodeIndex, endNodeIndex, pts, out fid);

            if (arcMetadataList != null && i < arcMetadataList.Count)
            {
                var arcMeta = arcMetadataList[i];
                if (arcMeta is { Enabled: true })
                {
                    topo.SetArcData(fid,
                        LinearSizeFunction.Constant,
                        arcMeta.ConstantSize ?? 100f,
                        arcMeta.Count ?? 10,
                        arcMeta.Bias ?? 1f,
                        arcMeta.ConstrainStretching ?? true,
                        arcMeta.DistanceStraightLine ?? true,
                        arcMeta.AreaWeight ?? 0f,
                        arcMeta.DiscretizeMagnetism ?? 0.1f,
                        arcMeta.FollowExactly ?? true);
                }
            }
        }

        // --- Phase 4: Region + compute ---
        int outCtrlPtId = -1;
        topo.AddRegionControlPoint(centroid, out outCtrlPtId);

        string recipe = "Default()";
        topo.SetControlPointData(
            outCtrlPtId,
            metadata.PatchType,
            metadata.SizeFunction,
            metadata.ConstantSize,
            metadata.StretchRate,
            metadata.SecondaryConstantSize,
            metadata.RotationDegrees,
            recipe,
            metadata.MultipointPrecision,
            metadata.SizeTolerance);

        Utility.Logging.OperationResult result = geo.RecomputeMesh(reporter);

        if (result.Result == true)
            log("Mesh computation completed.");
        else
            log("Mesh computation failed.");

        //if result.Result is True, then log the the Mesh computation completed

        string messages = result.GetConcatenatedMessages();
        if (!string.IsNullOrEmpty(messages))
            log(messages);

        return (project, geo, boundary);
    }

    /// <summary>
    /// Saves the project to a temporary directory and returns the file path.
    /// The caller is responsible for cleaning up the temp directory after streaming.
    /// </summary>
    public static string SaveProjectToTemp(Ras.Layers.Project project, string filename)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ras-download-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        var name = Path.GetFileNameWithoutExtension(filename);
        project.SaveAs(tempDir, name);
        return tempDir;
    }

    /// <summary>
    /// Saves the geometry to a temporary directory and returns the directory path.
    /// The caller is responsible for cleaning up the temp directory after streaming.
    /// </summary>
    public static string SaveGeometryToTemp(Ras.Layers.Geometry geo, string filename)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ras-download-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(tempDir, filename);
        geo.SaveAs(path);
        return tempDir;
    }

    public static string SaveHECRAS6MeshToTemp(Ras.Layers.Geometry geo, string filename)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ras-download-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        var destinationPath = Path.Combine(tempDir, filename);

        var mesh = geo.FlowAreaLayer.AsMeshCollection().First();
        MeshExport.ExportToV6(mesh, destinationPath, "Mesh");

        return tempDir;
    }

    /// <summary>
    /// Extracts the outer perimeter polygon from the mesh and saves it as a GeoJSON file.
    /// Coordinates are reprojected from the user's projection to WGS84 for GeoJSON compliance.
    /// </summary>
    public static string SavePerimeterToTemp(Ras.Layers.Geometry geo, string filename, int epsgCode)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ras-download-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);

        var mesh = geo.FlowAreaLayer.AsMeshCollection().First();
        var perimeterCoords = MeshExport.ExtractPerimeterCoordinates(mesh);

        // Reproject perimeter vertices from user's projection to WGS84
        var userProj = new EPSGProjection(epsgCode);
        var wgs84 = new EPSGProjection(4326);
        var ring = new List<double[]>();
        foreach (var coord in perimeterCoords)
        {
            var wgs84Pt = Projector.TransformPoint(userProj, wgs84, new Point(coord[0], coord[1]));
            ring.Add(new[] { wgs84Pt.X, wgs84Pt.Y });
        }
        // Ensure ring closure for GeoJSON
        if (ring.Count > 0)
            ring.Add(new[] { ring[0][0], ring[0][1] });

        // Build GeoJSON FeatureCollection
        var geojson = new
        {
            type = "FeatureCollection",
            features = new object[]
            {
                new
                {
                    type = "Feature",
                    geometry = new
                    {
                        type = "Polygon",
                        coordinates = new[] { ring }
                    },
                    properties = new { }
                }
            }
        };

        var json = System.Text.Json.JsonSerializer.Serialize(geojson,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(tempDir, filename), json);
        return tempDir;
    }

    /// <summary>
    /// Extracts the outer perimeter polygon from the mesh and saves it as a shapefile (.shp/.shx/.dbf/.prj).
    /// Coordinates remain in the user's projection; a .prj file is written from the projection's WKT.
    /// </summary>
    public static string SavePerimeterShapefileToTemp(Ras.Layers.Geometry geo, int epsgCode)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ras-download-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);

        var mesh = geo.FlowAreaLayer.AsMeshCollection().First();
        var perimeterCoords = MeshExport.ExtractPerimeterCoordinates(mesh);

        // Build a Geospatial.Vectors.Polygon in the user's projected coordinates
        var points = perimeterCoords.Select(c => new Point(c[0], c[1])).ToList();
        // Ensure ring closure
        if (points.Count > 0 && (points[0].X != points[^1].X || points[0].Y != points[^1].Y))
            points.Add(points[0]);
        var polygon = new Polygon(points);

        // Write shapefile
        var shpPath = Path.Combine(tempDir, "Perimeter.shp");
        var attrTable = new Utility.Memory.Table();
        attrTable.AddColumn("Name", typeof(string));
        var row = attrTable.AddNewRow();
        row[0] = "Perimeter";
        ShapefileIO.Write(shpPath, new[] { polygon } as IReadOnlyList<Polygon>, attrTable);

        // Write .prj from the user's projection (ESRI WKT format)
        var userProj = new EPSGProjection(epsgCode);
        userProj.ExportEsri(Path.Combine(tempDir, "Perimeter.prj"));

        return tempDir;
    }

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

        // flat surface at 0, and nvalue of .04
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
        c0.Faces = new[] { 1, 0, 8, 9 };
        c1.Faces = new[] { 2, 9, 10, 3 };
        c2.Faces = new[] { 8, 7, 6, 11 };
        c3.Faces = new[] { 10, 11, 5, 4 };

        var cells = new[] { c0, c1, c2, c3 };

        // Facepoints with xy coordinates and attached face indices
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

        var retn = new Mesh(pg, cells, faces, facepoints, cellCenters.ToArray(), null);

        props = MeshPropertyTables.CreateEmpty(retn);
        props.InitCellTables(cellCt * 2);
        props.InitFaceTables(faceCt * 2);

        for (int i = 0; i < cellCt; i++)
        {
            props.CellTableStart[i] = i * 2;
            props.CellTableCount[i] = 2;

            props.CellElevationTable[i * 2] = 0;
            props.CellVolumeTable[i * 2] = 0;

            props.CellElevationTable[i * 2 + 1] = .1f;
            props.CellVolumeTable[i * 2 + 1] = .1f;
        }

        props.ComputeCellWettedAreaTables();

        for (int i = 0; i < faceCt; i++)
        {
            props.FaceTableStart[i] = i * 2;
            props.FaceTableCount[i] = 2;

            props.FaceElevationTable[i * 2] = 0;
            props.FaceAreaTable[i * 2] = 0;

            props.FaceElevationTable[i * 2 + 1] = .1f;
            props.FaceAreaTable[i * 2 + 1] = .1f;

            props.FaceManningsTable[i * 2] = mann;
            props.FaceManningsTable[i * 2 + 1] = mann;

            props.FaceWettedPerimeterTable[i * 2] = 0;
            props.FaceWettedPerimeterTable[i * 2 + 1] = 1;
        }

        props.ComputeFaceHydraulicRadiusTables();
        return retn;
    }

    /// <summary>
    /// Raw extracted mesh coordinate data — used for streaming serialization.
    /// </summary>
    public class MeshRawData
    {
        public List<List<double[]>> Cells { get; init; } = new();
        public List<List<double[]>> Edges { get; init; } = new();
        public List<double[]> Vertices { get; init; } = new();
        public List<double[]>? PerimeterRing { get; init; }
        public int EnhancedEdgeCount { get; init; }
    }

    /// <summary>
    /// Extracts raw mesh coordinate data without building GeoJSON objects.
    /// Use this for streaming serialization via Utf8JsonWriter.
    /// </summary>
    public static MeshRawData ExtractMeshRawData(
        Ras.Layers.Geometry geo,
        Func<double, double, double[]>? reproject = null,
        List<Point>? topologyBoundary = null)
    {
        var meshCollection = geo.FlowAreaLayer.AsMeshCollection();
        var meshList = meshCollection.ToList();

        if (meshList.Count == 0)
            throw new InvalidOperationException("Mesh computation produced no mesh cells.");

        var mesh = meshList[0];

        // Pre-reproject all face points once into a cache to avoid redundant GDAL calls
        var reprojectedFP = new double[mesh.FacePointCount][];
        for (int i = 0; i < mesh.FacePointCount; i++)
        {
            var fp = mesh.FacePoints[i];
            reprojectedFP[i] = reproject != null
                ? reproject(fp.Point.X, fp.Point.Y)
                : new[] { fp.Point.X, fp.Point.Y };
        }

        List<Point>? boundaryRing = null;
        Dictionary<(int, int), List<double[]>> subPaths = BuildFaceSubPaths(mesh, reproject, reprojectedFP);

        if (topologyBoundary != null && topologyBoundary.Count >= 3)
        {
            boundaryRing = NormalizeBoundaryRing(topologyBoundary);
        }

        var vertices = new List<double[]>(reprojectedFP);

        var edges = new List<List<double[]>>();
        int enhancedEdgeCount = 0;
        for (int i = 0; i < mesh.FaceCount; i++)
        {
            var face = mesh.Faces[i];

            if (TryGetSubPath(subPaths, face.fpA, face.fpB, out var edgePath))
            {
                edges.Add(edgePath);
                if (edgePath.Count > 2)
                    enhancedEdgeCount++;
            }
            else
            {
                edges.Add(new List<double[]>
                {
                    reprojectedFP[face.fpA],
                    reprojectedFP[face.fpB]
                });
            }
        }

        var cells = new List<List<double[]>>();
        for (int i = 0; i < mesh.CellCount; i++)
        {
            if (mesh.CellIsVirtual(i))
                continue;

            var facePointIndices = mesh.CellFacePoints(i);
            var ring = new List<double[]>();

            for (int c = 0; c < facePointIndices.Count; c++)
            {
                int fpIdxA = facePointIndices[c];
                ring.Add(reprojectedFP[fpIdxA]);

                int fpIdxB = facePointIndices[(c + 1) % facePointIndices.Count];
                if (TryGetSubPath(subPaths, fpIdxA, fpIdxB, out var cellPath) && cellPath.Count > 2)
                {
                    for (int v = 1; v < cellPath.Count - 1; v++)
                        ring.Add(cellPath[v]);
                }
            }

            cells.Add(ring);
        }

        List<double[]>? perimeterRing = null;
        if (boundaryRing != null && boundaryRing.Count >= 3)
        {
            perimeterRing = boundaryRing.Select(p =>
                reproject != null ? reproject(p.X, p.Y) : new[] { p.X, p.Y }).ToList();
        }

        return new MeshRawData
        {
            Cells = cells,
            Edges = edges,
            Vertices = vertices,
            PerimeterRing = perimeterRing,
            EnhancedEdgeCount = enhancedEdgeCount
        };
    }

    public static MeshResultDto ExtractMeshGeoJson(
        Ras.Layers.Geometry geo,
        Func<double, double, double[]>? reproject = null,
        List<Point>? topologyBoundary = null)
    {
        var raw = ExtractMeshRawData(geo, reproject, topologyBoundary);
        var result = MeshToGeoJsonConverter.Convert(raw.Cells, raw.Edges, raw.Vertices);

        if (raw.PerimeterRing != null && raw.PerimeterRing.Count >= 3)
        {
            var ring = new List<double[]>(raw.PerimeterRing);
            ring.Add(new[] { ring[0][0], ring[0][1] });

            result.Perimeter = new GeoJsonFeatureCollection
            {
                Features = new List<GeoJsonFeature>
                {
                    new GeoJsonFeature
                    {
                        Geometry = new GeoJsonGeometry
                        {
                            Type = "Polygon",
                            Coordinates = new[] { ring.ToArray() }
                        },
                        Properties = new Dictionary<string, object?>()
                    }
                }
            };
        }

        return result;
    }

    private static List<Point> NormalizeBoundaryRing(List<Point> boundary)
    {
        const double dedupeTol = 1e-9;
        var normalized = new List<Point>(boundary.Count);

        foreach (var pt in boundary)
        {
            if (normalized.Count == 0 || !PointsNearlyEqual(normalized[^1], pt, dedupeTol))
                normalized.Add(pt);
        }

        if (normalized.Count > 1 && PointsNearlyEqual(normalized[0], normalized[^1], dedupeTol))
            normalized.RemoveAt(normalized.Count - 1);

        return normalized;
    }

    /// <summary>
    /// Looks up a sub-path in either (fpA, fpB) or (fpB, fpA) direction,
    /// reversing on demand to avoid storing duplicate reversed copies.
    /// </summary>
    private static bool TryGetSubPath(
        Dictionary<(int, int), List<double[]>> subPaths,
        int fpA, int fpB,
        out List<double[]> path)
    {
        if (subPaths.TryGetValue((fpA, fpB), out path!))
            return true;

        if (subPaths.TryGetValue((fpB, fpA), out var reversed))
        {
            path = new List<double[]>(reversed);
            path.Reverse();
            return true;
        }

        path = null!;
        return false;
    }

    private static Dictionary<(int, int), List<double[]>> BuildFaceSubPaths(
        Mesh mesh,
        Func<double, double, double[]>? reproject,
        double[][] reprojectedFP)
    {
        // Identify boundary faces: faces referenced by only one non-virtual cell.
        // Interior faces (between two real cells) are always straight lines and
        // never need FacePolyline or ReprojectPathAdaptive — a massive speedup
        // (e.g. 100K faces → ~500 boundary faces to process).
        var faceCellCount = new int[mesh.FaceCount];
        for (int i = 0; i < mesh.CellCount; i++)
        {
            if (mesh.CellIsVirtual(i))
                continue;
            var cellFaces = mesh.Cells[i].Faces.Span;
            for (int j = 0; j < cellFaces.Length; j++)
            {
                int fIdx = cellFaces[j];
                if (fIdx >= 0 && fIdx < faceCellCount.Length)
                    faceCellCount[fIdx]++;
            }
        }

        var subPaths = new Dictionary<(int, int), List<double[]>>();

        for (int f = 0; f < mesh.FaceCount; f++)
        {
            // Skip interior faces — they are straight lines between face points
            if (faceCellCount[f] >= 2)
                continue;

            var face = mesh.Faces[f];
            var path = BuildProjectedFacePath(mesh, f, face.fpA, face.fpB, reproject, reprojectedFP);

            // Skip straight faces (2 points) — the edge fallback already handles them
            if (path.Count <= 2)
                continue;

            // Store only the canonical (fpA, fpB) direction; TryGetSubPath handles reversal
            subPaths[(face.fpA, face.fpB)] = path;
        }

        return subPaths;
    }

    private static List<double[]> BuildProjectedFacePath(
        Mesh mesh,
        int faceIndex,
        int fpStart,
        int fpEnd,
        Func<double, double, double[]>? reproject,
        double[][] reprojectedFP)
    {
        var fallbackStart = mesh.FacePoints[fpStart].Point;
        var fallbackEnd = mesh.FacePoints[fpEnd].Point;

        Point[] polyPts;
        try
        {
            polyPts = mesh.FacePolyline(faceIndex).Points.ToArray();
        }
        catch
        {
            polyPts = Array.Empty<Point>();
        }

        Point[] sourcePts = polyPts.Length >= 2
            ? polyPts
            : new[] { fallbackStart, fallbackEnd };

        List<double[]> projected = reproject != null
            ? ReprojectPathAdaptive(sourcePts, reproject)
            : sourcePts.Select(p => new[] { p.X, p.Y }).ToList();

        // Use cached reprojected endpoints instead of re-calling reproject
        var startXY = reprojectedFP[fpStart];
        var endXY = reprojectedFP[fpEnd];

        double forward = DistSq(projected[0], startXY) + DistSq(projected[^1], endXY);
        double reverse = DistSq(projected[0], endXY) + DistSq(projected[^1], startXY);
        if (reverse < forward)
            projected.Reverse();

        return projected;
    }

    private const int MaxReprojectSubdivisionDepth = 6;
    private const double ReprojectMidpointToleranceDeg = 1e-5;

    private static List<double[]> ReprojectPathAdaptive(
        IReadOnlyList<Point> sourcePts,
        Func<double, double, double[]> reproject)
    {
        var output = new List<double[]>();
        if (sourcePts.Count == 0)
            return output;

        var first = reproject(sourcePts[0].X, sourcePts[0].Y);
        output.Add(first);

        for (int i = 0; i < sourcePts.Count - 1; i++)
        {
            var aProj = sourcePts[i];
            var bProj = sourcePts[i + 1];
            var aWgs = output[^1];
            var bWgs = reproject(bProj.X, bProj.Y);
            AppendReprojectedSegmentAdaptive(aProj, bProj, aWgs, bWgs, reproject, output, 0);
        }

        return output;
    }

    private static void AppendReprojectedSegmentAdaptive(
        Point aProj,
        Point bProj,
        double[] aWgs,
        double[] bWgs,
        Func<double, double, double[]> reproject,
        List<double[]> output,
        int depth)
    {
        if (depth >= MaxReprojectSubdivisionDepth)
        {
            output.Add(bWgs);
            return;
        }

        var midProj = new Point((aProj.X + bProj.X) * 0.5, (aProj.Y + bProj.Y) * 0.5);
        var midWgs = reproject(midProj.X, midProj.Y);
        var linearMid = new[] { (aWgs[0] + bWgs[0]) * 0.5, (aWgs[1] + bWgs[1]) * 0.5 };
        double errSq = DistSq(midWgs, linearMid);

        if (errSq <= ReprojectMidpointToleranceDeg * ReprojectMidpointToleranceDeg)
        {
            output.Add(bWgs);
            return;
        }

        AppendReprojectedSegmentAdaptive(aProj, midProj, aWgs, midWgs, reproject, output, depth + 1);
        AppendReprojectedSegmentAdaptive(midProj, bProj, midWgs, bWgs, reproject, output, depth + 1);
    }

    private static bool PointsNearlyEqual(Point a, Point b, double tol)
        => Math.Abs(a.X - b.X) <= tol && Math.Abs(a.Y - b.Y) <= tol;

    private static double DistSq(double[] a, double[] b)
    {
        double dx = a[0] - b[0];
        double dy = a[1] - b[1];
        return dx * dx + dy * dy;
    }

    /// <summary>
    /// Shared mesh computation logic — returns project, geometry, boundary and raw data.
    /// Used by both the DTO-based and streaming endpoints.
    /// </summary>
    public static async Task<(MeshRawData RawData, string MeshId)> ComputeMeshRawAsync(
        ComputeMeshRequest request,
        Action<string> progressCallback,
        CancellationToken cancellationToken = default)
    {
        if (request.ProjectionCode <= 0)
            throw new InvalidOperationException("A projection must be selected before computing a mesh.");

        var projectionCode = request.ProjectionCode;
        progressCallback($"Starting mesh generation with {request.Arcs.Count} arcs (EPSG:{projectionCode})...");

        // Create projections for coordinate transforms
        var wgs84 = new EPSGProjection(4326);
        var userProj = new EPSGProjection(projectionCode);

        // Determine unit conversion factor: if UI sends feet, convert to projection units (assumed meters)
        bool convertToMeters = request.UnitSystem == "US Customary";
        float sizeFactor = convertToMeters ? (float)MetersPerFoot : 1f;

        double densifyStepMeters = ComputeDensifyStepMeters(request);

        var (project, geo, boundaryRing) = await Task.Run(() =>
        {
            // Reorder arcs from draw order to chain order using region.ArcIds
            var region = request.Regions[0];
            var arcLookup = request.Arcs.ToDictionary(a => a.Id);
            var orderedArcDtos = region.ArcIds.Select(id => arcLookup[id]).ToList();

            var arcs = orderedArcDtos.Select(a =>
            {
                var projectedPts = new List<Point>();
                var coords = a.Coordinates;
                for (int i = 0; i < coords.Count; i++)
                {
                    if (i < coords.Count - 1)
                    {
                        double lon0 = coords[i][0], lat0 = coords[i][1];
                        double lon1 = coords[i + 1][0], lat1 = coords[i + 1][1];
                        double dlon = lon1 - lon0;
                        double dlat = lat1 - lat0;
                        double segMeters = HaversineMeters(lon0, lat0, lon1, lat1);
                        int steps = Math.Max(1, (int)Math.Ceiling(segMeters / densifyStepMeters));
                        for (int j = 0; j < steps; j++)
                        {
                            double t = (double)j / steps;
                            double lon = lon0 + t * dlon;
                            double lat = lat0 + t * dlat;
                            var pt = Projector.TransformPoint(wgs84, userProj, new Point(lon, lat));
                            projectedPts.Add(new Point(pt.X, pt.Y));
                        }
                    }
                    else
                    {
                        var pt = Projector.TransformPoint(wgs84, userProj, new Point(coords[i][0], coords[i][1]));
                        projectedPts.Add(new Point(pt.X, pt.Y));
                    }
                }
                return new Polyline(projectedPts.ToArray());
            }).ToList();

            float constantSize = request.Metadata.ConstantSize * sizeFactor;
            float secondarySize = request.Metadata.SecondaryConstantSize * sizeFactor;

            List<ArcMetadataDto?>? orderedArcMeta = null;
            if (request.ArcMetadata != null)
            {
                orderedArcMeta = region.ArcIds.Select(id =>
                {
                    if (!request.ArcMetadata.TryGetValue(id, out var dto) || !dto.Enabled)
                        return null;
                    return new ArcMetadataDto
                    {
                        Enabled = true,
                        SizeFunction = dto.SizeFunction,
                        ConstantSize = dto.ConstantSize.HasValue ? dto.ConstantSize.Value * sizeFactor : null,
                        Count = dto.Count,
                        Bias = dto.Bias,
                        ConstrainStretching = dto.ConstrainStretching,
                        DistanceStraightLine = dto.DistanceStraightLine,
                        AreaWeight = dto.AreaWeight,
                        DiscretizeMagnetism = dto.DiscretizeMagnetism,
                        FollowExactly = dto.FollowExactly,
                    };
                }).ToList();
            }

            return CreatePolygonMeshFromUserInput(
                arcs,
                new MeshRegionMetadata
                {
                    PatchType = request.Metadata.PatchType switch
                    {
                        "Quad" => PatchType.Quad,
                        _ => PatchType.TrianglePaver
                    },
                    SizeFunction = SizeFunction.Constant,
                    ConstantSize = constantSize,
                    SecondaryConstantSize = secondarySize,
                    RotationDegrees = request.Metadata.RotationDegrees,
                    StretchRate = request.Metadata.StretchRate,
                    MultipointPrecision = request.Metadata.MultipointPrecision,
                    SizeTolerance = request.Metadata.SizeTolerance
                },
                ProgressReporter.ConsoleWrite(),
                progressCallback,
                orderedArcMeta,
                projectionCode);
        }, cancellationToken);

        progressCallback("Mesh computation complete. Converting to GeoJSON...");

        var rawData = ExtractMeshRawData(geo, (x, y) =>
        {
            var wgs84Pt = Projector.TransformPoint(userProj, wgs84, new Point(x, y));
            return new[] { wgs84Pt.X, wgs84Pt.Y };
        }, boundaryRing);

        var meshId = Guid.NewGuid().ToString("N")[..8];

        progressCallback($"Face enhancement: {rawData.EnhancedEdgeCount} edges include intermediate face vertices.");

        // Store project + geometry + projection code for per-mesh downloads
        StoreMesh(meshId, project, geo, projectionCode);

        progressCallback($"Mesh generated: {rawData.Cells.Count} cells, {rawData.Edges.Count} faces, {rawData.Vertices.Count} vertices");

        return (rawData, meshId);
    }

    /// <summary>
    /// Full mesh generation service method — takes DTOs, produces GeoJSON result.
    /// Kept for backward compatibility with non-streaming callers.
    /// </summary>
    public static async Task<MeshResultDto> ComputeMeshFromRequestAsync(
        ComputeMeshRequest request,
        Action<string> progressCallback,
        CancellationToken cancellationToken = default)
    {
        var (rawData, meshId) = await ComputeMeshRawAsync(request, progressCallback, cancellationToken);
        var result = MeshToGeoJsonConverter.Convert(rawData.Cells, rawData.Edges, rawData.Vertices);
        result.MeshId = meshId;

        if (rawData.PerimeterRing != null && rawData.PerimeterRing.Count >= 3)
        {
            var ring = new List<double[]>(rawData.PerimeterRing);
            ring.Add(new[] { ring[0][0], ring[0][1] });

            result.Perimeter = new GeoJsonFeatureCollection
            {
                Features = new List<GeoJsonFeature>
                {
                    new GeoJsonFeature
                    {
                        Geometry = new GeoJsonGeometry
                        {
                            Type = "Polygon",
                            Coordinates = new[] { ring.ToArray() }
                        },
                        Properties = new Dictionary<string, object?>()
                    }
                }
            };
        }

        return result;
    }

    private static bool PointsClose(Point a, Point b, double tolerance)
        => Math.Abs(a.X - b.X) < tolerance && Math.Abs(a.Y - b.Y) < tolerance;

    private static double ComputeDensifyStepMeters(ComputeMeshRequest request)
    {
        double baseSizeMeters = request.UnitSystem == "US Customary"
            ? request.Metadata.ConstantSize * MetersPerFoot
            : request.Metadata.ConstantSize;

        if (double.IsNaN(baseSizeMeters) || double.IsInfinity(baseSizeMeters) || baseSizeMeters <= 0)
            return 50.0;

        // Keep boundary interpolation meaningfully finer than target cells,
        // while avoiding extreme point counts on very large meshes.
        return Math.Clamp(baseSizeMeters * 0.5, 5.0, 75.0);
    }

    private static double HaversineMeters(double lon0Deg, double lat0Deg, double lon1Deg, double lat1Deg)
    {
        const double earthRadiusMeters = 6_371_008.8;
        double degToRad = Math.PI / 180.0;

        double lat0 = lat0Deg * degToRad;
        double lat1 = lat1Deg * degToRad;
        double dLat = (lat1Deg - lat0Deg) * degToRad;
        double dLon = (lon1Deg - lon0Deg) * degToRad;

        double sinDLat = Math.Sin(dLat / 2.0);
        double sinDLon = Math.Sin(dLon / 2.0);
        double a = sinDLat * sinDLat
            + Math.Cos(lat0) * Math.Cos(lat1) * sinDLon * sinDLon;
        double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
        return earthRadiusMeters * c;
    }

    private const double MetersPerFoot = 0.3048;
}
