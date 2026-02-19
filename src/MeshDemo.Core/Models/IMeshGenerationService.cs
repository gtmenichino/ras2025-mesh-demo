namespace MeshDemo.Core.Models;

public interface IMeshGenerationService
{
    Task<MeshResultDto> ComputeMeshAsync(
        ComputeMeshRequest request,
        Action<string> progressCallback,
        CancellationToken cancellationToken = default);

    MeshRegionMetadataDto GetDefaults();
    Dictionary<string, string[]> GetEnumValues();
}
