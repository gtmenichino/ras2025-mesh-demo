namespace MeshDemo.Core.Models;

public class ComputeMeshRequest
{
    public List<ArcDto> Arcs { get; set; } = new();
    public List<RegionDto> Regions { get; set; } = new();
    public MeshRegionMetadataDto Metadata { get; set; } = new();
    public Dictionary<string, ArcMetadataDto>? ArcMetadata { get; set; }
    public int ProjectionCode { get; set; }
    public string UnitSystem { get; set; } = "US Customary";
}
