namespace MeshDemo.Core.Models;

public class ProjectionDto
{
    public string AuthName { get; set; } = string.Empty;
    public int Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AreaName { get; set; } = string.Empty;
    public double SouthLat { get; set; }
    public double NorthLat { get; set; }
    public double WestLon { get; set; }
    public double EastLon { get; set; }
}
