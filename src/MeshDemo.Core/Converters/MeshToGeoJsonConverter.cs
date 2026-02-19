using MeshDemo.Core.Models;

namespace MeshDemo.Core.Converters;

/// <summary>
/// Converts raw mesh coordinate data to GeoJSON format.
/// Works with extracted arrays rather than RAS Mesh types directly.
/// </summary>
public static class MeshToGeoJsonConverter
{
    /// <summary>
    /// Build GeoJSON from extracted mesh data arrays.
    /// </summary>
    /// <param name="cellPolygons">Each cell is a list of (x, y) vertices forming a closed polygon.</param>
    /// <param name="edgeLines">Each edge is a list of [x,y] points forming a LineString.</param>
    /// <param name="vertices">Each vertex is (x, y).</param>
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
