using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API Nhật ký kiểm toán &amp; So sánh chênh lệch cấp trường (Audit Trail, Field Diff, Dry-Run Restore Preview).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1/audit-trail")]
[Produces("application/json")]
public class AuditTrailController(IAuditTrailService auditSvc) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Search(
        [FromQuery] string? entityType,
        [FromQuery] string? entityId,
        [FromQuery] string? actor,
        [FromQuery] string? from,
        [FromQuery] string? to,
        [FromQuery] string? action,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await auditSvc.SearchAsync(
            new AuditSearchQuery(entityType, entityId, actor, from, to, action, q, page, pageSize),
            ct);
        return Ok(result);
    }

    [HttpGet("{entryId:long}/diff")]
    public async Task<IActionResult> GetDiff(long entryId, CancellationToken ct = default)
    {
        var diff = await auditSvc.GetDiffAsync(entryId, ct);
        if (diff == null)
            return NotFound(new { errorCode = "Audit_Entry_NotFound", error = $"Không tìm thấy bản ghi kiểm toán #{entryId}." });
        return Ok(diff);
    }

    [HttpPost("{entryId:long}/restore-preview")]
    public async Task<IActionResult> RestorePreview(long entryId, CancellationToken ct = default)
    {
        var preview = await auditSvc.PreviewRestoreAsync(entryId, ct);
        if (preview == null)
            return NotFound(new { errorCode = "Audit_Entry_NotFound", error = $"Không tìm thấy bản ghi kiểm toán #{entryId}." });
        return Ok(preview);
    }

    [HttpPost("{entryId:long}/restore")]
    public async Task<IActionResult> Restore(long entryId, CancellationToken ct = default)
    {
        var actorCtx = HttpContext != null ? PimActorAuth.ResolveActor(HttpContext) : null;
        if (actorCtx != null &&
            actorCtx.Roles.Any(r => string.Equals(r, "Guest", StringComparison.OrdinalIgnoreCase)) &&
            !actorCtx.Roles.Any(r => r is "Admin" or "Product Manager" or "Merchandising") &&
            (HttpContext?.User?.Identity?.IsAuthenticated == true ||
             HttpContext?.Request.Cookies.ContainsKey(PimActorAuth.SessionCookieName) == true))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                errorCode = "Audit_Restore_Forbidden",
                error = "Vai trò Khách xem (Guest) không có quyền thực thi khôi phục dữ liệu."
            });
        }

        var actorName = actorCtx is { UserId: not "guest" }
            ? (actorCtx.Email ?? actorCtx.FullName)
            : (User?.Identity?.Name ?? "system");
        actorName = string.IsNullOrWhiteSpace(actorName) ? "system" : actorName;
        var actorRole = actorCtx is { Roles.Count: > 0 } ? string.Join(", ", actorCtx.Roles) : "Admin";

        var (ok, message, appliedDiff) = await auditSvc.ApplyRestoreAsync(entryId, actorName, actorRole, ct);
        if (!ok)
            return BadRequest(new { errorCode = "Audit_Restore_Blocked", error = message });

        return Ok(new { ok = true, message, appliedDiff });
    }
}
