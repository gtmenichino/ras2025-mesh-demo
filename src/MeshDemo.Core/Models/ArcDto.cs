namespace MeshDemo.Core.Models;

public class ArcDto
{
    public string Id { get; set; } = string.Empty;
    public List<double[]> Coordinates { get; set; } = new();
}
