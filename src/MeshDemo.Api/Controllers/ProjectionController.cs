using MeshDemo.Api.Services;
using MeshDemo.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace MeshDemo.Api.Controllers;

[ApiController]
[Route("api/projections")]
public class ProjectionController : ControllerBase
{
    private readonly ProjDbService _projDb;

    public ProjectionController(ProjDbService projDb)
    {
        _projDb = projDb;
    }

    [HttpGet("search")]
    public ActionResult<List<ProjectionDto>> Search(
        [FromQuery] string q,
        [FromQuery] int limit = 50)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            return BadRequest(new { error = "Query must be at least 2 characters." });

        var results = _projDb.SearchByName(q, limit);
        return Ok(results);
    }

    [HttpGet("by-location")]
    public ActionResult<List<ProjectionDto>> ByLocation(
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] int limit = 50)
    {
        var results = _projDb.SearchByLocation(lat, lng, limit);
        return Ok(results);
    }

    [HttpGet("by-code")]
    public ActionResult<ProjectionDto> ByCode(
        [FromQuery] string authName = "EPSG",
        [FromQuery] int code = 0)
    {
        if (code <= 0)
            return BadRequest(new { error = "Code must be a positive integer." });

        var result = _projDb.GetByCode(authName, code);
        if (result == null)
            return NotFound(new { error = $"No projected CRS found for {authName}:{code}." });

        return Ok(result);
    }
}
