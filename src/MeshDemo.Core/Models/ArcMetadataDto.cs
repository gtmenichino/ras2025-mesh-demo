namespace MeshDemo.Core.Models;

public class ArcMetadataDto
{
    public bool Enabled { get; set; }
    public string SizeFunction { get; set; } = "Constant";
    public float? ConstantSize { get; set; } = 100f;
    public int? Count { get; set; } = 10;
    public float? Bias { get; set; } = 1f;
    public bool? ConstrainStretching { get; set; } = true;
    public bool? DistanceStraightLine { get; set; } = true;
    public float? AreaWeight { get; set; } = 0f;
    public float? DiscretizeMagnetism { get; set; } = 0.1f;
    public bool? FollowExactly { get; set; } = true;
}
