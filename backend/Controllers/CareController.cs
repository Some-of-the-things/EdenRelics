using System.Security.Claims;
using Eden_Relics_BE.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Eden_Relics_BE.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CareController(ICareService care) : ControllerBase
{
    // --- Public (published only) ---

    [HttpGet]
    public async Task<ActionResult<CareIndexDto>> GetIndex()
    {
        return Ok(await care.GetPublishedIndexAsync());
    }

    [HttpGet("fabric/{slug}")]
    public async Task<ActionResult<CareFabricDto>> GetFabric(string slug)
    {
        CareFabricDto? fabric = await care.GetPublishedFabricAsync(slug);
        return fabric is null ? NotFound() : Ok(fabric);
    }

    [HttpGet("problem/{slug}")]
    public async Task<ActionResult<CareIssueDto>> GetIssue(string slug)
    {
        CareIssueDto? issue = await care.GetPublishedIssueAsync(slug);
        return issue is null ? NotFound() : Ok(issue);
    }

    /// <summary>Resolves a product's material to its care guide (for the "how to care" link on product pages).</summary>
    [HttpGet("resolve")]
    public async Task<ActionResult<CareFabricRefDto>> ResolveMaterial([FromQuery] string material)
    {
        CareFabricRefDto? fabric = await care.ResolveFabricForMaterialAsync(material);
        return fabric is null ? NotFound() : Ok(fabric);
    }

    /// <summary>Live products in a given fabric (for the "shop this fabric" block on care pages).</summary>
    [HttpGet("fabric/{slug}/products")]
    public async Task<ActionResult<List<CareProductDto>>> GetFabricProducts(string slug)
    {
        return Ok(await care.GetFabricProductsAsync(slug));
    }

    /// <summary>Interactive care finder: tailored advice for a fabric × problem pair.</summary>
    [HttpGet("finder")]
    public async Task<ActionResult<CareFinderResultDto>> Finder([FromQuery] string fabric, [FromQuery] string issue)
    {
        CareFinderResultDto? result = await care.GetFinderResultAsync(fabric, issue);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>
    /// Assistive fabric identification from an uploaded photo. Cost-bearing (vision model),
    /// so it's rate-limited and only works when AI is configured. Best-guess, never authoritative.
    /// </summary>
    [HttpPost("identify")]
    [RequestSizeLimit(UploadLimits.CarePhotoRequestBytes)]
    [EnableRateLimiting("contact")]
    public async Task<ActionResult<CareIdentifyResultDto>> Identify([FromBody] CareIdentifyRequest req)
    {
        if (!care.AiDraftingAvailable)
        {
            return BadRequest(new { error = "Image identification is not configured." });
        }
        if (string.IsNullOrWhiteSpace(req.ImageBase64))
        {
            return BadRequest(new { error = "No image provided." });
        }
        string mediaType = req.MediaType?.ToLowerInvariant() ?? "";
        if (mediaType is not ("image/jpeg" or "image/png" or "image/webp"))
        {
            return BadRequest(new { error = "Please use a JPEG, PNG or WebP image." });
        }
        // Base64 is ~1.33x the raw bytes; ~8M chars ≈ 6MB image.
        if (req.ImageBase64.Length > 8_000_000)
        {
            return BadRequest(new { error = "Image is too large (max ~5MB)." });
        }

        return Ok(await care.IdentifyFabricAsync(req.ImageBase64, mediaType));
    }

    // --- Admin: finder guidance overrides ---

    [HttpGet("admin/guidance")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareGuidanceDto>> GetGuidance([FromQuery] Guid fabricId, [FromQuery] Guid issueId)
    {
        CareGuidanceDto? g = await care.GetGuidanceAsync(fabricId, issueId);
        return g is null ? NoContent() : Ok(g);
    }

    [HttpPost("admin/guidance")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareGuidanceDto>> SaveGuidance([FromBody] SaveCareGuidanceDto dto)
    {
        CareGuidanceDto? saved = await care.SaveGuidanceAsync(dto);
        return saved is null ? BadRequest(new { error = "Unknown fabric or problem." }) : Ok(saved);
    }

    // --- Admin: worklist ---

    [HttpGet("admin/worklist")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<CareWorklistItemDto>>> GetWorklist()
    {
        return Ok(await care.GetWorklistAsync());
    }

    // --- Admin: fabric ---

    [HttpGet("admin/fabric/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareFabricDto>> GetFabricForEdit(Guid id)
    {
        CareFabricDto? fabric = await care.GetFabricAsync(id);
        return fabric is null ? NotFound() : Ok(fabric);
    }

    [HttpPost("admin/fabric")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareFabricDto>> CreateFabric([FromBody] SaveCareFabricDto dto)
    {
        return Ok(await care.CreateFabricAsync(dto));
    }

    [HttpPut("admin/fabric/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareFabricDto>> UpdateFabric(Guid id, [FromBody] SaveCareFabricDto dto)
    {
        CareFabricDto? updated = await care.UpdateFabricAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("admin/fabric/{id:guid}/publish")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareFabricDto>> PublishFabric(Guid id, [FromBody] CarePublishDto dto)
    {
        CareFabricDto? updated = await care.SetFabricPublishedAsync(id, dto.Published, ReviewerName());
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("admin/fabric/{id:guid}/generate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareFabricDto>> GenerateFabricDraft(Guid id)
    {
        if (!care.AiDraftingAvailable)
        {
            return BadRequest(new { error = "AI drafting is not configured (set Anthropic:ApiKey)." });
        }
        CareFabricDto? updated = await care.GenerateFabricDraftAsync(id);
        return updated is null ? NotFound() : Ok(updated);
    }

    // --- Admin: issue ---

    [HttpGet("admin/issue/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareIssueDto>> GetIssueForEdit(Guid id)
    {
        CareIssueDto? issue = await care.GetIssueAsync(id);
        return issue is null ? NotFound() : Ok(issue);
    }

    [HttpPost("admin/issue")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareIssueDto>> CreateIssue([FromBody] SaveCareIssueDto dto)
    {
        return Ok(await care.CreateIssueAsync(dto));
    }

    [HttpPut("admin/issue/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareIssueDto>> UpdateIssue(Guid id, [FromBody] SaveCareIssueDto dto)
    {
        CareIssueDto? updated = await care.UpdateIssueAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("admin/issue/{id:guid}/publish")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareIssueDto>> PublishIssue(Guid id, [FromBody] CarePublishDto dto)
    {
        CareIssueDto? updated = await care.SetIssuePublishedAsync(id, dto.Published, ReviewerName());
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("admin/issue/{id:guid}/generate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CareIssueDto>> GenerateIssueDraft(Guid id)
    {
        if (!care.AiDraftingAvailable)
        {
            return BadRequest(new { error = "AI drafting is not configured (set Anthropic:ApiKey)." });
        }
        CareIssueDto? updated = await care.GenerateIssueDraftAsync(id);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpGet("admin/ai-available")]
    [Authorize(Roles = "Admin")]
    public ActionResult<object> AiAvailable()
    {
        return Ok(new { available = care.AiDraftingAvailable });
    }

    private string ReviewerName()
    {
        string? first = User.FindFirstValue(ClaimTypes.GivenName);
        string? last = User.FindFirstValue(ClaimTypes.Surname);
        string full = $"{first} {last}".Trim();
        if (!string.IsNullOrWhiteSpace(full))
        {
            return full;
        }
        return User.FindFirstValue(ClaimTypes.Name)
            ?? User.FindFirstValue(ClaimTypes.Email)
            ?? "Eden Relics";
    }
}

public record CarePublishDto(bool Published);
public record CareIdentifyRequest(string ImageBase64, string MediaType);
