using System.IO.Compression;
using Examples.LowerLevel;
using MeshDemo.Api.Hubs;
using MeshDemo.Core.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace MeshDemo.Api.Controllers;

[ApiController]
[Route("api/mesh")]
public class MeshController : ControllerBase
{
    private readonly IHubContext<MeshHub> _hubContext;

    public MeshController(IHubContext<MeshHub> hubContext)
    {
        _hubContext = hubContext;
    }

    [HttpPost("compute")]
    public async Task<ActionResult<MeshResultDto>> ComputeMesh(
        [FromBody] ComputeMeshRequest request,
        [FromHeader(Name = "X-SignalR-ConnectionId")] string? connectionId,
        CancellationToken cancellationToken)
    {
        Action<string> progressCallback;

        if (!string.IsNullOrEmpty(connectionId))
        {
            progressCallback = message =>
            {
                _hubContext.Clients.Client(connectionId)
                    .SendAsync("ReceiveProgress", message, cancellationToken)
                    .ConfigureAwait(false);
            };
        }
        else
        {
            progressCallback = message => { };
        }

        try
        {
            var result = await MeshGeneration.ComputeMeshFromRequestAsync(
                request, progressCallback, cancellationToken);

            return Ok(result);
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(connectionId))
            {
                await _hubContext.Clients.Client(connectionId)
                    .SendAsync("MeshError", ex.Message, cancellationToken);
            }

            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("download/project")]
    public IActionResult DownloadProject([FromQuery] string meshId)
    {
        var stored = MeshGeneration.GetStoredMesh(meshId);
        if (stored == null)
            return BadRequest(new { error = $"No project found for mesh '{meshId}'." });

        try
        {
            var tempDir = MeshGeneration.SaveProjectToTemp(stored.Value.Project, "Project.prj");
            var zipPath = tempDir + ".zip";
            ZipFile.CreateFromDirectory(tempDir, zipPath);

            var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Response.RegisterForDispose(stream);
            Response.OnCompleted(() =>
            {
                try { Directory.Delete(tempDir, true); } catch { }
                try { System.IO.File.Delete(zipPath); } catch { }
                return Task.CompletedTask;
            });

            return File(stream, "application/zip", "Project.zip");
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("download/v6mesh")]
    public IActionResult DownloadV6Mesh([FromQuery] string meshId)
    {
        var stored = MeshGeneration.GetStoredMesh(meshId);
        if (stored == null)
            return BadRequest(new { error = $"No geometry found for mesh '{meshId}'." });

        try
        {
            var tempDir = MeshGeneration.SaveHECRAS6MeshToTemp(stored.Value.Geometry, "Geometry.hdf");
            var zipPath = tempDir + ".zip";
            ZipFile.CreateFromDirectory(tempDir, zipPath);

            var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Response.RegisterForDispose(stream);
            Response.OnCompleted(() =>
            {
                try { Directory.Delete(tempDir, true); } catch { }
                try { System.IO.File.Delete(zipPath); } catch { }
                return Task.CompletedTask;
            });

            return File(stream, "application/zip", "Geometry_v6.zip");
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("download/perimeter")]
    public IActionResult DownloadPerimeter([FromQuery] string meshId)
    {
        var stored = MeshGeneration.GetStoredMesh(meshId);
        if (stored == null)
            return BadRequest(new { error = $"No geometry found for mesh '{meshId}'." });

        try
        {
            var tempDir = MeshGeneration.SavePerimeterToTemp(stored.Value.Geometry, "Perimeter.geojson", stored.Value.EpsgCode);

            var filePath = Path.Combine(tempDir, "Perimeter.geojson");
            var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Response.RegisterForDispose(stream);
            Response.OnCompleted(() =>
            {
                try { Directory.Delete(tempDir, true); } catch { }
                return Task.CompletedTask;
            });

            return File(stream, "application/geo+json", "Perimeter.geojson");
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("download/perimeter-shp")]
    public IActionResult DownloadPerimeterShapefile([FromQuery] string meshId)
    {
        var stored = MeshGeneration.GetStoredMesh(meshId);
        if (stored == null)
            return BadRequest(new { error = $"No geometry found for mesh '{meshId}'." });

        try
        {
            var tempDir = MeshGeneration.SavePerimeterShapefileToTemp(stored.Value.Geometry, stored.Value.EpsgCode);
            var zipPath = tempDir + ".zip";
            ZipFile.CreateFromDirectory(tempDir, zipPath);

            var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Response.RegisterForDispose(stream);
            Response.OnCompleted(() =>
            {
                try { Directory.Delete(tempDir, true); } catch { }
                try { System.IO.File.Delete(zipPath); } catch { }
                return Task.CompletedTask;
            });

            return File(stream, "application/zip", "Perimeter_shp.zip");
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("{meshId}")]
    public IActionResult DeleteMesh(string meshId)
    {
        MeshGeneration.RemoveStoredMesh(meshId);
        return NoContent();
    }

    [HttpGet("defaults")]
    public ActionResult<object> GetDefaults()
    {
        return Ok(new
        {
            metadata = new MeshRegionMetadataDto(),
            enumValues = new Dictionary<string, string[]>
            {
                ["PatchType"] = new[] { "TrianglePaver", "Quad" },
                ["SizeFunction"] = new[] { "Constant" }
            }
        });
    }
}
