using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using MeshDemo.Core.Models;

namespace MeshDemo.Core.Converters;

/// <summary>
/// Converts raw mesh coordinate data to GeoJSON format.
/// Works with extracted arrays rather than RAS Mesh types directly.
/// </summary>
public static class MeshToGeoJsonConverter
{
    /// <summary>
    /// Build GeoJSON from extracted mesh data arrays (object-based, for downloads etc.).
    /// </summary>
    public static MeshResultDto Convert(
        List<List<double[]>> cellPolygons,
        List<List<double[]>> edgeLines,
        List<double[]> vertices)
    {
        return new MeshResultDto
        {
            CellCount = cellPolygons.Count,
            FaceCount = edgeLines.Count,
            FacePointCount = vertices.Count,
            Cells = BuildCellCollection(cellPolygons),
            Edges = BuildEdgeCollection(edgeLines),
            Vertices = BuildVertexCollection(vertices)
        };
    }

    /// <summary>
    /// Writes a compact representation with raw coordinate arrays (no GeoJSON Feature wrapping).
    /// Reduces payload by ~40% compared to WriteDirect for large meshes.
    /// </summary>
    public static void WriteCompact(
        Utf8JsonWriter writer,
        string meshId,
        List<List<double[]>> cellPolygons,
        List<List<double[]>> edgeLines,
        List<double[]> vertices,
        List<double[]>? perimeterRing = null)
    {
        writer.WriteStartObject();

        writer.WriteString("meshId", meshId);
        writer.WriteNumber("cellCount", cellPolygons.Count);
        writer.WriteNumber("faceCount", edgeLines.Count);
        writer.WriteNumber("facePointCount", vertices.Count);

        // cellRings: array of rings, each ring is array of [lng,lat] pairs
        writer.WriteStartArray("cellRings");
        for (int i = 0; i < cellPolygons.Count; i++)
        {
            var ring = cellPolygons[i];
            writer.WriteStartArray();
            for (int j = 0; j < ring.Count; j++)
                WriteCoord(writer, ring[j]);
            // Ensure closed ring
            if (ring.Count > 0 && (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1]))
                WriteCoord(writer, ring[0]);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();

        // edgeLines: array of lines, each line is array of [lng,lat] pairs
        writer.WriteStartArray("edgeLines");
        for (int i = 0; i < edgeLines.Count; i++)
        {
            var line = edgeLines[i];
            writer.WriteStartArray();
            for (int j = 0; j < line.Count; j++)
                WriteCoord(writer, line[j]);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();

        // vertexPoints: array of [lng,lat] pairs
        writer.WriteStartArray("vertexPoints");
        for (int i = 0; i < vertices.Count; i++)
            WriteCoord(writer, vertices[i]);
        writer.WriteEndArray();

        // perimeterRing: single ring as array of [lng,lat] pairs, or null
        if (perimeterRing != null && perimeterRing.Count >= 3)
        {
            writer.WriteStartArray("perimeterRing");
            foreach (var coord in perimeterRing)
                WriteCoord(writer, coord);
            // Close ring
            if (perimeterRing[0][0] != perimeterRing[^1][0] || perimeterRing[0][1] != perimeterRing[^1][1])
                WriteCoord(writer, perimeterRing[0]);
            writer.WriteEndArray();
        }
        else
        {
            writer.WriteNull("perimeterRing");
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes the full MeshResultDto directly to a Utf8JsonWriter, avoiding intermediate
    /// GeoJSON Feature/Geometry/Dictionary heap objects (~1.5M fewer allocations for 100K cells).
    /// </summary>
    public static void WriteDirect(
        Utf8JsonWriter writer,
        string meshId,
        List<List<double[]>> cellPolygons,
        List<List<double[]>> edgeLines,
        List<double[]> vertices,
        List<double[]>? perimeterRing = null)
    {
        writer.WriteStartObject();

        writer.WriteString("meshId", meshId);
        writer.WriteNumber("cellCount", cellPolygons.Count);
        writer.WriteNumber("faceCount", edgeLines.Count);
        writer.WriteNumber("facePointCount", vertices.Count);

        // Cells
        writer.WritePropertyName("cells");
        WriteCellCollection(writer, cellPolygons);

        // Edges
        writer.WritePropertyName("edges");
        WriteEdgeCollection(writer, edgeLines);

        // Vertices
        writer.WritePropertyName("vertices");
        WriteVertexCollection(writer, vertices);

        // Perimeter (optional)
        if (perimeterRing != null && perimeterRing.Count >= 3)
        {
            writer.WritePropertyName("perimeter");
            WritePerimeterCollection(writer, perimeterRing);
        }
        else
        {
            writer.WriteNull("perimeter");
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Magic number for the binary mesh format header: "MESH" as uint32 LE.
    /// </summary>
    private const uint BinaryMagic = 0x4D455348;

    /// <summary>
    /// Current binary format version.
    /// </summary>
    private const uint BinaryVersion = 1;

    /// <summary>
    /// Writes mesh data in a compact binary format designed for zero-copy consumption
    /// by the browser client via typed array views over an ArrayBuffer.
    ///
    /// Wire format (all values little-endian):
    ///   HEADER (48 bytes):
    ///     [0..3]   magic        uint32  0x4D455348 ("MESH")
    ///     [4..7]   version      uint32  1
    ///     [8..15]  meshId       8 ASCII bytes (null-padded)
    ///     [16..19] cellCount    uint32
    ///     [20..23] edgeCount    uint32
    ///     [24..27] vertexCount  uint32
    ///     [28..31] perimPtCnt   uint32  (0 if no perimeter)
    ///     [32..35] totalCellPts uint32  (sum of all cell ring lengths)
    ///     [36..39] totalEdgePts uint32  (sum of all edge line lengths)
    ///     [40..47] reserved     8 bytes (zeroed)
    ///
    ///   CELLS SECTION:
    ///     cellLengths:  Uint16[cellCount]           — points per ring (incl. closing point)
    ///     padding:      align to 8-byte boundary
    ///     cellCoords:   Float64[totalCellPts * 2]   — interleaved [lng, lat, ...]
    ///
    ///   EDGES SECTION:
    ///     edgeLengths:  Uint16[edgeCount]
    ///     padding:      align to 8-byte boundary
    ///     edgeCoords:   Float64[totalEdgePts * 2]
    ///
    ///   VERTICES SECTION:
    ///     vertexCoords: Float64[vertexCount * 2]
    ///
    ///   PERIMETER SECTION (if perimPtCnt > 0):
    ///     perimCoords:  Float64[perimPtCnt * 2]
    /// </summary>
    public static void WriteBinary(
        Stream output,
        string meshId,
        List<List<double[]>> cellPolygons,
        List<List<double[]>> edgeLines,
        List<double[]> vertices,
        List<double[]>? perimeterRing = null)
    {
        // --- Pre-compute counts and ensure closed rings ---
        int cellCount = cellPolygons.Count;
        int edgeCount = edgeLines.Count;
        int vertexCount = vertices.Count;

        // For cells, each ring needs to be closed (last point == first point).
        // Count total points including the closing point if needed.
        var cellPointCounts = new int[cellCount];
        int totalCellPts = 0;
        for (int i = 0; i < cellCount; i++)
        {
            var ring = cellPolygons[i];
            int len = ring.Count;
            bool needsClose = len > 0 &&
                (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1]);
            cellPointCounts[i] = needsClose ? len + 1 : len;
            totalCellPts += cellPointCounts[i];
        }

        var edgePointCounts = new int[edgeCount];
        int totalEdgePts = 0;
        for (int i = 0; i < edgeCount; i++)
        {
            edgePointCounts[i] = edgeLines[i].Count;
            totalEdgePts += edgePointCounts[i];
        }

        bool hasPerimeter = perimeterRing != null && perimeterRing.Count >= 3;
        int perimPtCnt = 0;
        bool perimNeedsClose = false;
        if (hasPerimeter)
        {
            perimNeedsClose = perimeterRing![0][0] != perimeterRing[^1][0] ||
                              perimeterRing[0][1] != perimeterRing[^1][1];
            perimPtCnt = perimNeedsClose ? perimeterRing.Count + 1 : perimeterRing.Count;
        }

        // Use a BinaryWriter over the output stream (little-endian is default).
        using var bw = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);

        // --- HEADER (48 bytes) ---
        bw.Write(BinaryMagic);       // [0..3]
        bw.Write(BinaryVersion);     // [4..7]

        // meshId: 8 ASCII bytes, null-padded
        Span<byte> idBytes = stackalloc byte[8];
        idBytes.Clear();
        int idLen = Math.Min(meshId.Length, 8);
        Encoding.ASCII.GetBytes(meshId.AsSpan(0, idLen), idBytes);
        bw.Write(idBytes);           // [8..15]

        bw.Write((uint)cellCount);   // [16..19]
        bw.Write((uint)edgeCount);   // [20..23]
        bw.Write((uint)vertexCount); // [24..27]
        bw.Write((uint)perimPtCnt);  // [28..31]
        bw.Write((uint)totalCellPts);// [32..35]
        bw.Write((uint)totalEdgePts);// [36..39]
        bw.Write(0L);                // [40..47] reserved

        // --- CELLS SECTION ---
        // Cell lengths as uint16
        for (int i = 0; i < cellCount; i++)
            bw.Write((ushort)cellPointCounts[i]);

        // Pad to 8-byte alignment
        WritePadding(bw, cellCount * 2);

        // Cell coordinates: interleaved [lng, lat, ...]
        for (int i = 0; i < cellCount; i++)
        {
            var ring = cellPolygons[i];
            for (int j = 0; j < ring.Count; j++)
            {
                bw.Write(Math.Round(ring[j][0], 7));
                bw.Write(Math.Round(ring[j][1], 7));
            }
            // Close ring if needed
            if (cellPointCounts[i] > ring.Count)
            {
                bw.Write(Math.Round(ring[0][0], 7));
                bw.Write(Math.Round(ring[0][1], 7));
            }
        }

        // --- EDGES SECTION ---
        for (int i = 0; i < edgeCount; i++)
            bw.Write((ushort)edgePointCounts[i]);

        WritePadding(bw, edgeCount * 2);

        for (int i = 0; i < edgeCount; i++)
        {
            var line = edgeLines[i];
            for (int j = 0; j < line.Count; j++)
            {
                bw.Write(Math.Round(line[j][0], 7));
                bw.Write(Math.Round(line[j][1], 7));
            }
        }

        // --- VERTICES SECTION ---
        for (int i = 0; i < vertexCount; i++)
        {
            bw.Write(Math.Round(vertices[i][0], 7));
            bw.Write(Math.Round(vertices[i][1], 7));
        }

        // --- PERIMETER SECTION ---
        if (hasPerimeter)
        {
            for (int i = 0; i < perimeterRing!.Count; i++)
            {
                bw.Write(Math.Round(perimeterRing[i][0], 7));
                bw.Write(Math.Round(perimeterRing[i][1], 7));
            }
            if (perimNeedsClose)
            {
                bw.Write(Math.Round(perimeterRing[0][0], 7));
                bw.Write(Math.Round(perimeterRing[0][1], 7));
            }
        }

        bw.Flush();
    }

    /// <summary>
    /// Writes zero-padding bytes so that (bytesWrittenInSection + padding) is a multiple of 8.
    /// </summary>
    private static void WritePadding(BinaryWriter bw, int bytesWritten)
    {
        int remainder = bytesWritten % 8;
        if (remainder != 0)
        {
            int padCount = 8 - remainder;
            for (int i = 0; i < padCount; i++)
                bw.Write((byte)0);
        }
    }

    private static void WriteCoord(Utf8JsonWriter w, double[] coord)
    {
        w.WriteStartArray();
        w.WriteNumberValue(Math.Round(coord[0], 7));
        w.WriteNumberValue(Math.Round(coord[1], 7));
        w.WriteEndArray();
    }

    private static void WriteCellCollection(Utf8JsonWriter w, List<List<double[]>> cellPolygons)
    {
        w.WriteStartObject();
        w.WriteString("type", "FeatureCollection");
        w.WriteStartArray("features");

        for (int i = 0; i < cellPolygons.Count; i++)
        {
            var ring = cellPolygons[i];

            w.WriteStartObject(); // Feature
            w.WriteString("type", "Feature");

            w.WriteStartObject("geometry");
            w.WriteString("type", "Polygon");
            w.WriteStartArray("coordinates");
            w.WriteStartArray(); // outer ring

            for (int j = 0; j < ring.Count; j++)
                WriteCoord(w, ring[j]);

            // Ensure closed ring
            if (ring.Count > 0 && (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1]))
                WriteCoord(w, ring[0]);

            w.WriteEndArray(); // outer ring
            w.WriteEndArray(); // coordinates
            w.WriteEndObject(); // geometry

            w.WriteStartObject("properties");
            w.WriteNumber("cellIndex", i);
            w.WriteEndObject();

            w.WriteEndObject(); // Feature
        }

        w.WriteEndArray(); // features
        w.WriteEndObject(); // FeatureCollection
    }

    private static void WriteEdgeCollection(Utf8JsonWriter w, List<List<double[]>> edgeLines)
    {
        w.WriteStartObject();
        w.WriteString("type", "FeatureCollection");
        w.WriteStartArray("features");

        for (int i = 0; i < edgeLines.Count; i++)
        {
            var line = edgeLines[i];

            w.WriteStartObject();
            w.WriteString("type", "Feature");

            w.WriteStartObject("geometry");
            w.WriteString("type", "LineString");
            w.WriteStartArray("coordinates");

            for (int j = 0; j < line.Count; j++)
                WriteCoord(w, line[j]);

            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteStartObject("properties");
            w.WriteNumber("faceIndex", i);
            w.WriteEndObject();

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteVertexCollection(Utf8JsonWriter w, List<double[]> vertices)
    {
        w.WriteStartObject();
        w.WriteString("type", "FeatureCollection");
        w.WriteStartArray("features");

        for (int i = 0; i < vertices.Count; i++)
        {
            w.WriteStartObject();
            w.WriteString("type", "Feature");

            w.WriteStartObject("geometry");
            w.WriteString("type", "Point");
            w.WriteStartArray("coordinates");
            w.WriteNumberValue(vertices[i][0]);
            w.WriteNumberValue(vertices[i][1]);
            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteStartObject("properties");
            w.WriteNumber("vertexIndex", i);
            w.WriteEndObject();

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WritePerimeterCollection(Utf8JsonWriter w, List<double[]> perimeterRing)
    {
        w.WriteStartObject();
        w.WriteString("type", "FeatureCollection");
        w.WriteStartArray("features");

        w.WriteStartObject();
        w.WriteString("type", "Feature");

        w.WriteStartObject("geometry");
        w.WriteString("type", "Polygon");
        w.WriteStartArray("coordinates");
        w.WriteStartArray(); // ring

        foreach (var coord in perimeterRing)
            WriteCoord(w, coord);

        // Close ring
        if (perimeterRing.Count > 0)
            WriteCoord(w, perimeterRing[0]);

        w.WriteEndArray(); // ring
        w.WriteEndArray(); // coordinates
        w.WriteEndObject(); // geometry

        w.WriteStartObject("properties");
        w.WriteEndObject();

        w.WriteEndObject(); // Feature

        w.WriteEndArray(); // features
        w.WriteEndObject(); // FeatureCollection
    }

    private static GeoJsonFeatureCollection BuildCellCollection(List<List<double[]>> cellPolygons)
    {
        var collection = new GeoJsonFeatureCollection();

        for (int i = 0; i < cellPolygons.Count; i++)
        {
            var ring = cellPolygons[i];
            // Ensure closed ring
            if (ring.Count > 0 && (ring[0][0] != ring[^1][0] || ring[0][1] != ring[^1][1]))
            {
                ring.Add(new[] { ring[0][0], ring[0][1] });
            }

            collection.Features.Add(new GeoJsonFeature
            {
                Geometry = new GeoJsonGeometry
                {
                    Type = "Polygon",
                    Coordinates = new[] { ring.ToArray() }
                },
                Properties = new Dictionary<string, object?> { ["cellIndex"] = i }
            });
        }

        return collection;
    }

    private static GeoJsonFeatureCollection BuildEdgeCollection(List<List<double[]>> edgeLines)
    {
        var collection = new GeoJsonFeatureCollection();

        for (int i = 0; i < edgeLines.Count; i++)
        {
            collection.Features.Add(new GeoJsonFeature
            {
                Geometry = new GeoJsonGeometry
                {
                    Type = "LineString",
                    Coordinates = edgeLines[i].ToArray()
                },
                Properties = new Dictionary<string, object?> { ["faceIndex"] = i }
            });
        }

        return collection;
    }

    private static GeoJsonFeatureCollection BuildVertexCollection(List<double[]> vertices)
    {
        var collection = new GeoJsonFeatureCollection();

        for (int i = 0; i < vertices.Count; i++)
        {
            collection.Features.Add(new GeoJsonFeature
            {
                Geometry = new GeoJsonGeometry
                {
                    Type = "Point",
                    Coordinates = new[] { vertices[i][0], vertices[i][1] }
                },
                Properties = new Dictionary<string, object?> { ["vertexIndex"] = i }
            });
        }

        return collection;
    }
}
