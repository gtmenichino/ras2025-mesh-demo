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

    public static MeshResultDto ExtractMeshGeoJson(
        Ras.Layers.Geometry geo,
        Func<double, double, double[]>? reproject = null,
        List<Point>? topologyBoundary = null)
    {
        var meshCollection = geo.FlowAreaLayer.AsMeshCollection();
        var meshList = meshCollection.ToList();

        if (meshList.Count == 0)
            throw new InvalidOperationException("Mesh computation produced no mesh cells.");

        var mesh = meshList[0];

        // ── Boundary mapping ────────────────────────────────────────────
        // Maps face point index → parametric position on boundary ring.
        // Only populated when a topology boundary is provided.
        Dictionary<int, double>? boundaryMap = null;

        // Pre-computed sub-paths between consecutive boundary face points.
        // Key: (fromFpIndex, toFpIndex) → list of projected [x,y] coords.
        Dictionary<(int, int), List<double[]>>? subPaths = null;

        if (topologyBoundary != null && topologyBoundary.Count >= 3)
        {
            boundaryMap = MapFacePointsToBoundary(mesh, topologyBoundary);

            if (boundaryMap.Count >= 2)
            {
                // Sort boundary face points by position on the ring
                var sorted = boundaryMap.OrderBy(kv => kv.Value).ToList();

                // Build sub-paths between consecutive pairs (both directions)
                subPaths = new Dictionary<(int, int), List<double[]>>();
                for (int i = 0; i < sorted.Count; i++)
                {
                    int next = (i + 1) % sorted.Count;
                    var fpA = sorted[i];
                    var fpB = sorted[next];

                    var path = GetBoundarySubPath(topologyBoundary, fpA.Value, fpB.Value);
                    var projected = path.Select(p =>
                        reproject != null ? reproject(p.X, p.Y) : new[] { p.X, p.Y }).ToList();
                    subPaths[(fpA.Key, fpB.Key)] = projected;

                    // Reverse direction
                    var reversed = new List<double[]>(projected);
                    reversed.Reverse();
                    subPaths[(fpB.Key, fpA.Key)] = reversed;
                }
            }
        }

        // ── Vertices ────────────────────────────────────────────────────
        var vertices = new List<double[]>();
        for (int i = 0; i < mesh.FacePointCount; i++)
        {
            var fp = mesh.FacePoints[i];
            vertices.Add(reproject != null
                ? reproject(fp.Point.X, fp.Point.Y)
                : new[] { fp.Point.X, fp.Point.Y });
        }

        // ── Edges (face lines) ──────────────────────────────────────────
        var edges = new List<List<double[]>>();
        for (int i = 0; i < mesh.FaceCount; i++)
        {
            var face = mesh.Faces[i];
            var pA = mesh.FacePoints[face.fpA].Point;
            var pB = mesh.FacePoints[face.fpB].Point;

            // Check if this is a boundary face with a curved sub-path
            if (boundaryMap != null && subPaths != null
                && boundaryMap.ContainsKey(face.fpA) && boundaryMap.ContainsKey(face.fpB)
                && IsFaceMidpointNearBoundary(pA, pB, topologyBoundary!)
                && subPaths.TryGetValue((face.fpA, face.fpB), out var edgePath))
            {
                edges.Add(edgePath);
            }
            else
            {
                edges.Add(new List<double[]>
                {
                    reproject != null ? reproject(pA.X, pA.Y) : new[] { pA.X, pA.Y },
                    reproject != null ? reproject(pB.X, pB.Y) : new[] { pB.X, pB.Y }
                });
            }
        }

        // ── Cell polygons ───────────────────────────────────────────────
        // Build a coordinate → face point index lookup for matching cell corners
        // to face points. Uses a rounded key to handle floating-point differences.
        var coordToFp = new Dictionary<long, int>();
        for (int i = 0; i < mesh.FacePointCount; i++)
        {
            var fp = mesh.FacePoints[i];
            long key = CoordKey(fp.Point.X, fp.Point.Y);
            coordToFp[key] = i;
        }

        var cells = new List<List<double[]>>();
        for (int i = 0; i < mesh.CellCount; i++)
        {
            if (mesh.CellIsVirtual(i))
                continue;

            Point[] corners = mesh.CellCornerPoints(i, false);
            var ring = new List<double[]>();

            for (int c = 0; c < corners.Length; c++)
            {
                var ptA = corners[c];
                var ptB = corners[(c + 1) % corners.Length];

                // Always add the first corner point
                ring.Add(reproject != null
                    ? reproject(ptA.X, ptA.Y)
                    : new[] { (double)ptA.X, (double)ptA.Y });

                // Check if this edge can be replaced with a boundary sub-path
                if (boundaryMap != null && subPaths != null)
                {
                    long keyA = CoordKey(ptA.X, ptA.Y);
                    long keyB = CoordKey(ptB.X, ptB.Y);

                    if (coordToFp.TryGetValue(keyA, out int fpIdxA)
                        && coordToFp.TryGetValue(keyB, out int fpIdxB)
                        && boundaryMap.ContainsKey(fpIdxA)
                        && boundaryMap.ContainsKey(fpIdxB)
                        && IsFaceMidpointNearBoundary(ptA, ptB, topologyBoundary!)
                        && subPaths.TryGetValue((fpIdxA, fpIdxB), out var cellPath)
                        && cellPath.Count > 2)
                    {
                        // Insert intermediate vertices (skip first and last — they are the corners)
                        for (int v = 1; v < cellPath.Count - 1; v++)
                            ring.Add(cellPath[v]);
                    }
                }
            }

            cells.Add(ring);
        }

        var result = MeshToGeoJsonConverter.Convert(cells, edges, vertices);

        // ── Perimeter polygon ───────────────────────────────────────────
        if (topologyBoundary != null && topologyBoundary.Count >= 3)
        {
            var perimeterRing = topologyBoundary.Select(p =>
                reproject != null ? reproject(p.X, p.Y) : new[] { p.X, p.Y }).ToList();
            // Ensure ring closure
            if (perimeterRing.Count > 0)
                perimeterRing.Add(new[] { perimeterRing[0][0], perimeterRing[0][1] });

            result.Perimeter = new GeoJsonFeatureCollection
            {
                Features = new List<GeoJsonFeature>
                {
                    new GeoJsonFeature
                    {
                        Geometry = new GeoJsonGeometry
                        {
                            Type = "Polygon",
                            Coordinates = new[] { perimeterRing.ToArray() }
                        },
                        Properties = new Dictionary<string, object?>()
                    }
                }
            };
        }

        return result;
    }

    /// <summary>
    /// Returns the squared distance from point P to the nearest point on segment (A, B),
    /// plus the parametric position along the segment as segIndex + t.
    /// </summary>
    private static (double distSq, double position) PointToSegmentDistSq(
        Point p, Point a, Point b, int segIndex)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;

        double t;
        if (lenSq < 1e-12)
        {
            t = 0;
        }
        else
        {
            t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            t = Math.Clamp(t, 0.0, 1.0);
        }

        double closestX = a.X + t * dx;
        double closestY = a.Y + t * dy;
        double ex = p.X - closestX;
        double ey = p.Y - closestY;

        return (ex * ex + ey * ey, segIndex + t);
    }

    /// <summary>
    /// Maps each face point to its parametric position on the boundary ring.
    /// Only face points within 1.0 projected unit of a boundary segment are included.
    /// </summary>
    private static Dictionary<int, double> MapFacePointsToBoundary(Mesh mesh, List<Point> boundary)
    {
        const double maxDistSq = 1.0 * 1.0; // 1.0 projected unit threshold
        var map = new Dictionary<int, double>();

        int segCount = boundary.Count; // open ring: segments 0..N-2 connect consecutive, N-1 wraps

        for (int fpIdx = 0; fpIdx < mesh.FacePointCount; fpIdx++)
        {
            var pt = mesh.FacePoints[fpIdx].Point;
            double bestDistSq = double.MaxValue;
            double bestPos = 0;

            for (int s = 0; s < segCount; s++)
            {
                var a = boundary[s];
                var b = boundary[(s + 1) % boundary.Count];
                var (distSq, pos) = PointToSegmentDistSq(pt, a, b, s);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestPos = pos;
                }
            }

            if (bestDistSq <= maxDistSq)
                map[fpIdx] = bestPos;
        }

        return map;
    }

    /// <summary>
    /// Extracts the sub-path along the boundary ring between two parametric positions.
    /// Includes interpolated start/end points and all intermediate ring vertices (corners).
    /// Always takes the shorter (forward) direction around the ring.
    /// </summary>
    private static List<Point> GetBoundarySubPath(List<Point> boundary, double posA, double posB)
    {
        int n = boundary.Count;
        var path = new List<Point>();

        // Determine forward distance (posA → posB going forward around ring)
        double forward = posB - posA;
        if (forward < 0) forward += n;

        // Determine backward distance
        double backward = n - forward;

        double startPos, endPos;
        bool goForward;
        if (forward <= backward)
        {
            startPos = posA;
            endPos = posB;
            goForward = true;
        }
        else
        {
            startPos = posB;
            endPos = posA;
            goForward = true;
            // Swap so we always go forward from startPos to endPos (shorter direction)
        }

        // Interpolated start point
        int startSeg = (int)Math.Floor(startPos);
        double startT = startPos - startSeg;
        var sA = boundary[startSeg % n];
        var sB = boundary[(startSeg + 1) % n];
        path.Add(new Point(sA.X + startT * (sB.X - sA.X), sA.Y + startT * (sB.Y - sA.Y)));

        // Add intermediate ring vertices
        // First full vertex after startPos
        int firstVert = ((int)Math.Floor(startPos)) + 1;
        int lastVert = (int)Math.Floor(endPos);

        // Handle forward wrapping
        double effectiveEnd = endPos;
        if (effectiveEnd <= startPos) effectiveEnd += n;
        int firstV = (int)Math.Floor(startPos) + 1;
        int lastV = (int)Math.Floor(effectiveEnd);

        if (goForward)
        {
            for (int v = firstV; v <= lastV; v++)
            {
                path.Add(boundary[v % n]);
            }
        }

        // Interpolated end point
        int endSeg = (int)Math.Floor(endPos);
        double endT = endPos - endSeg;
        // Only add if endT > 0 (otherwise the last vertex IS the end point, already added)
        if (endT > 1e-9)
        {
            var eA = boundary[endSeg % n];
            var eB = boundary[(endSeg + 1) % n];
            path.Add(new Point(eA.X + endT * (eB.X - eA.X), eA.Y + endT * (eB.Y - eA.Y)));
        }

        // If we swapped direction (original was posB → posA shorter), reverse
        if (posA != startPos)
            path.Reverse();

        return path;
    }

    /// <summary>
    /// Checks if the midpoint of two points is near the boundary ring.
    /// Used to distinguish true boundary faces from interior faces connecting two boundary face points.
    /// </summary>
    private static bool IsFaceMidpointNearBoundary(Point pA, Point pB, List<Point> boundary)
    {
        const double maxDistSq = 1.0 * 1.0;
        var mid = new Point((pA.X + pB.X) / 2, (pA.Y + pB.Y) / 2);

        int n = boundary.Count;
        for (int s = 0; s < n; s++)
        {
            var a = boundary[s];
            var b = boundary[(s + 1) % n];
            var (distSq, _) = PointToSegmentDistSq(mid, a, b, s);
            if (distSq <= maxDistSq)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Produces a hash key from coordinates, rounding to ~0.001 unit precision.
    /// </summary>
    private static long CoordKey(double x, double y)
    {
        long ix = (long)Math.Round(x * 1000);
        long iy = (long)Math.Round(y * 1000);
        return ix * 100_000_000L + iy;
    }

    /// <summary>
    /// Full mesh generation service method — takes DTOs, produces GeoJSON result.
    /// </summary>
    public static async Task<MeshResultDto> ComputeMeshFromRequestAsync(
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

        var (project, geo, boundaryRing) = await Task.Run(() =>
        {
            // Reorder arcs from draw order to chain order using region.ArcIds
            var region = request.Regions[0];
            var arcLookup = request.Arcs.ToDictionary(a => a.Id);
            var orderedArcDtos = region.ArcIds.Select(id => arcLookup[id]).ToList();

            // Project WGS84 (lon, lat) → user's projection
            // Densify arcs first: add intermediate WGS84 points along each segment
            // so the projected boundary closely follows the map-drawn boundary.
            // Without this, straight lines on the map become curves in the projected
            // CRS, causing the mesh to "cut corners" at sharp polygon vertices.
            var arcs = orderedArcDtos.Select(a =>
            {
                var projectedPts = new List<Point>();
                var coords = a.Coordinates;
                for (int i = 0; i < coords.Count; i++)
                {
                    if (i < coords.Count - 1)
                    {
                        // Interpolate intermediate WGS84 points along this segment
                        double lon0 = coords[i][0], lat0 = coords[i][1];
                        double lon1 = coords[i + 1][0], lat1 = coords[i + 1][1];
                        double dlon = lon1 - lon0, dlat = lat1 - lat0;
                        double segDeg = Math.Sqrt(dlon * dlon + dlat * dlat);
                        int steps = Math.Max(1, (int)Math.Ceiling(segDeg / 0.005));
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
                        // Last vertex
                        var pt = Projector.TransformPoint(wgs84, userProj, new Point(coords[i][0], coords[i][1]));
                        projectedPts.Add(new Point(pt.X, pt.Y));
                    }
                }
                return new Polyline(projectedPts.ToArray());
            }).ToList();

            // Convert cell sizes from UI units to projection units
            float constantSize = request.Metadata.ConstantSize * sizeFactor;
            float secondarySize = request.Metadata.SecondaryConstantSize * sizeFactor;

            // Build ordered arc metadata list matching chain order from region.ArcIds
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

        // Extract mesh and reproject from user's projection back to WGS84
        var result = ExtractMeshGeoJson(geo, (x, y) =>
        {
            var wgs84Pt = Projector.TransformPoint(userProj, wgs84, new Point(x, y));
            return new[] { wgs84Pt.X, wgs84Pt.Y };
        }, boundaryRing);
        result.MeshId = Guid.NewGuid().ToString("N")[..8];

        // Store project + geometry + projection code for per-mesh downloads
        StoreMesh(result.MeshId, project, geo, projectionCode);

        progressCallback($"Mesh generated: {result.CellCount} cells, {result.FaceCount} faces, {result.FacePointCount} vertices");

        return result;
    }

    private static bool PointsClose(Point a, Point b, double tolerance)
        => Math.Abs(a.X - b.X) < tolerance && Math.Abs(a.Y - b.Y) < tolerance;

    private const double MetersPerFoot = 0.3048;
}
