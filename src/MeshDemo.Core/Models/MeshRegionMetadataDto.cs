namespace MeshDemo.Core.Models;

public class MeshRegionMetadataDto
{
    public string PatchType { get; set; } = "TrianglePaver";
    public string SizeFunction { get; set; } = "Constant";
    public float ConstantSize { get; set; } = 100f;
    public float SecondaryConstantSize { get; set; } = 100f;
    public float RotationDegrees { get; set; } = 0f;
    public float StretchRate { get; set; } = 0.2f;
    public float MultipointPrecision { get; set; } = 1f;
    public float SizeTolerance { get; set; } = 1f;
    public string Recipe { get; set; } = "Default()";
}
