using System.Text.Json.Serialization;

namespace MeshDemo.Core.Models;

public class MeshResultDto
{
    public string MeshId { get; set; } = string.Empty;
    public int CellCount { get; set; }
    public int FaceCount { get; set; }
    public int FacePointCount { get; set; }
    public GeoJsonFeatureCollection Cells { get; set; } = new();
    public GeoJsonFeatureCollection Edges { get; set; } = new();
    public GeoJsonFeatureCollection Vertices { get; set; } = new();
    public GeoJsonFeatureCollection? Perimeter { get; set; }
}

public class GeoJsonFeatureCollection
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "FeatureCollection";

    [JsonPropertyName("features")]
    public List<GeoJsonFeature> Features { get; set; } = new();
}

public class GeoJsonFeature
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "Feature";

    [JsonPropertyName("geometry")]
    public GeoJsonGeometry Geometry { get; set; } = new();

    [JsonPropertyName("properties")]
    public Dictionary<string, object?> Properties { get; set; } = new();
}

public class GeoJsonGeometry
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("coordinates")]
    public object Coordinates { get; set; } = new object();
}
