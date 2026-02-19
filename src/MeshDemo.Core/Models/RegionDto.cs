namespace MeshDemo.Core.Models;

public class RegionDto
{
    public string Id { get; set; } = string.Empty;
    public List<string> ArcIds { get; set; } = new();
}
