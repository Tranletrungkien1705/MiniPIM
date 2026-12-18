using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>Phục vụ byte ảnh lưu trong DB (POST /media/upload nằm ở ApiV1Wave5Controller).</summary>
[ApiController]
[Route("api/v1/media")]
public class MediaController(IMediaConnectorService mediaSvc) : ControllerBase
{
    // Anonymous để thẻ <img> tải được; Id là số nguyên nên chỉ lộ ảnh sản phẩm, không lộ dữ liệu khác.
    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var (found, contentType, _, bytes) = await mediaSvc.GetContentAsync(id);
        if (!found) return NotFound();
        // nosniff + CSP chặn script trong SVG người dùng tải lên
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:";
        return File(bytes, contentType);
    }

    /// <summary>Xóa tệp hoặc thư mục rỗng trong kho Media (phục vụ VinaImageUploader &amp; Media Repository).</summary>
    [Authorize]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteAsset(int id)
    {
        var res = await mediaSvc.DeleteAssetAsync(id);
        if (!res.Success)
            return res.ErrorCode == "CKFinder_AssetNotFound"
                ? NotFound(new { errorCode = res.ErrorCode, error = res.ErrorMessage })
                : BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(res.Payload);
    }
}
