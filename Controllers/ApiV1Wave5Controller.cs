using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON Wave 5 (HOÀN TẤT 100% 2019.4.ProductCenter) cho 7 màn còn lại:
/// - CKFinder Connector (connector.aspx) + Media Repository (standalone.aspx, popup.aspx, popups.aspx)
/// - Cổng hệ thống About (Home/About.cshtml), Contact (Home/Contact.cshtml) &amp; Biz API Explorer (ProductCenter.Biz.Web/Home/Index.cshtml).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Wave5Controller(IMediaConnectorService mediaSvc, IPlatformPortalService portalSvc) : ControllerBase
{
    // ==================== CKFinder Connector & Media Assets ====================

    /// <summary>
    /// Port 1:1 CKFinder connector.aspx — điều phối lệnh Init, GetFolders, GetFiles, CreateFolder, RenameFile, DeleteFiles, DeleteFolder.
    /// </summary>
    [HttpGet("media/connector")]
    [HttpPost("media/connector")]
    public async Task<IActionResult> Connector(
        [FromQuery] string? command,
        [FromQuery] string? type,
        [FromQuery] string? currentFolder,
        [FromQuery] string? newFolderName,
        [FromQuery] string? fileName,
        [FromQuery] string? newFileName)
    {
        var actor = User?.Identity?.Name ?? "system";
        var res = await mediaSvc.DispatchConnectorCommandAsync(
            command, type, currentFolder, newFolderName, fileName, newFileName, actor);
        if (!res.Success)
            return BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(res.Payload);
    }

    /// <summary>
    /// Liệt kê thư mục và tệp trong kho tài nguyên Media (standalone.aspx, popup.aspx, popups.aspx).
    /// </summary>
    [HttpGet("media")]
    public async Task<IActionResult> ListMedia(
        [FromQuery] string? resourceType,
        [FromQuery] string? folderPath,
        [FromQuery] string? q,
        [FromQuery] bool includeFolders = true,
        [FromQuery] string? tag = null,
        [FromQuery] string? assetCategory = null,
        [FromQuery] string? productCode = null)
    {
        var items = await mediaSvc.ListAssetsAsync(resourceType, folderPath, q, includeFolders, tag, assetCategory, productCode);
        return Ok(new { items, count = items.Count });
    }

    [HttpGet("media/dam-stats")]
    public async Task<IActionResult> GetDamStats()
        => Ok(await mediaSvc.GetDamStatsAsync());

    /// <summary>
    /// Tạo thư mục mới trong kho Media CKFinder.
    /// </summary>
    [HttpPost("media/folders")]
    public async Task<IActionResult> CreateFolder([FromBody] MediaFolderReq req)
    {
        var actor = User?.Identity?.Name ?? req.CreateBy ?? "system";
        var res = await mediaSvc.CreateFolderAsync(req, actor);
        if (!res.Success)
            return BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(new { folder = res.Payload, message = "Tạo thư mục thành công!" });
    }

    /// <summary>
    /// Tải lên tệp qua multipart/form-data (tương thích UploadFileServer &amp; CKFinder FileUpload).
    /// </summary>
    [HttpPost("media/upload-file")]
    [RequestSizeLimit(MediaConnectorService.MaxUploadBytes + 1024)]
    public async Task<IActionResult> UploadMultipart(
        [FromForm] IFormFile? file,
        [FromForm] string? resourceType,
        [FromForm] string? folderPath,
        [FromForm] string? description,
        [FromForm] string? tags = null,
        [FromForm] string? assetCategory = null,
        [FromForm] string? productCode = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { errorCode = "CKFinder_EmptyFile", error = "Chưa chọn tệp tải lên!" });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var actor = User?.Identity?.Name ?? "system";
        var res = await mediaSvc.SaveUploadAsync(
            resourceType, folderPath, file.FileName, file.ContentType, ms.ToArray(), description, actor,
            tags, assetCategory, 0, 0, productCode);
        if (!res.Success)
            return BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(new { asset = res.Payload, message = "Tải lên tệp thành công!" });
    }

    /// <summary>
    /// Tải lên tệp qua JSON Base64 hoặc văn bản/SVG (thuận tiện cho React SPA &amp; tích hợp API).
    /// </summary>
    [HttpPost("media/upload")]
    public async Task<IActionResult> UploadJson([FromBody] MediaUploadJsonReq req)
    {
        byte[] bytes;
        var b64 = string.IsNullOrWhiteSpace(req.DataBase64) ? req.DataUrl : req.DataBase64;
        if (!string.IsNullOrWhiteSpace(b64))
        {
            var raw = b64.Trim();
            var commaIdx = raw.IndexOf(',');
            if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && commaIdx >= 0)
            {
                // MIME thật nằm ở header data URL (uploader nén về webp dù tên tệp là .png)
                if (string.IsNullOrWhiteSpace(req.ContentType))
                    req.ContentType = raw[5..commaIdx].Split(';')[0];
                raw = raw[(commaIdx + 1)..];
            }
            try
            {
                bytes = Convert.FromBase64String(raw);
            }
            catch
            {
                return BadRequest(new { errorCode = "CKFinder_InvalidBase64", error = "Chuỗi Base64 không hợp lệ!" });
            }
        }
        else if (!string.IsNullOrEmpty(req.TextContent))
        {
            bytes = Encoding.UTF8.GetBytes(req.TextContent);
        }
        else
        {
            return BadRequest(new { errorCode = "CKFinder_EmptyFile", error = "Cần DataBase64 hoặc TextContent!" });
        }

        var actor = User?.Identity?.Name ?? req.CreateBy ?? "system";
        var res = await mediaSvc.SaveUploadAsync(
            req.ResourceType, req.FolderPath, req.FileName, req.ContentType, bytes, req.Description, actor,
            req.Tags, req.AssetCategory, req.WidthPx, req.HeightPx,
            req.ProductCode ?? (string.Equals(req.OwnerType, "product", StringComparison.OrdinalIgnoreCase) ? req.OwnerId : null));
        if (!res.Success)
            return BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        var dto = (MediaAssetDto)res.Payload!;
        var resolvedUrl = !string.IsNullOrWhiteSpace(dto.UrlPath) ? dto.UrlPath : $"/api/v1/media/{dto.Id}";
        return Ok(new
        {
            id = dto.Id,
            url = resolvedUrl,
            storage = resolvedUrl.Contains("/edge/media/", StringComparison.OrdinalIgnoreCase) ? "cloudflare-r2" : "db",
            asset = dto,
            message = "Lưu tài nguyên Media thành công!"
        });
    }

    [HttpPost("media/{id:int}/tag")]
    public async Task<IActionResult> TagAsset(int id, [FromBody] MediaUpdateReq req)
    {
        var res = await mediaSvc.UpdateAssetAsync(id, req);
        if (!res.Success)
            return res.ErrorCode == "CKFinder_AssetNotFound"
                ? NotFound(new { errorCode = res.ErrorCode, error = res.ErrorMessage })
                : BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(new { asset = res.Payload, message = "Đã cập nhật thẻ DAM & phân loại!" });
    }

    /// <summary>
    /// Đổi tên hoặc cập nhật mô tả cho tệp/thư mục Media.
    /// </summary>
    [HttpPut("media/{id:int}")]
    public async Task<IActionResult> UpdateAsset(int id, [FromBody] MediaUpdateReq req)
    {
        var res = await mediaSvc.UpdateAssetAsync(id, req);
        if (!res.Success)
            return res.ErrorCode == "CKFinder_AssetNotFound"
                ? NotFound(new { errorCode = res.ErrorCode, error = res.ErrorMessage })
                : BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(new { asset = res.Payload, message = "Cập nhật tài nguyên thành công!" });
    }

    /// <summary>
    /// Xóa tệp hoặc thư mục rỗng trong kho Media.
    /// </summary>
    [HttpDelete("media/{id:int}")]
    public async Task<IActionResult> DeleteAsset(int id)
    {
        var res = await mediaSvc.DeleteAssetAsync(id);
        if (!res.Success)
            return res.ErrorCode == "CKFinder_AssetNotFound"
                ? NotFound(new { errorCode = res.ErrorCode, error = res.ErrorMessage })
                : BadRequest(new { errorCode = res.ErrorCode, error = res.ErrorMessage });
        return Ok(res.Payload);
    }

    /// <summary>
    /// Trả nội dung tệp trực tiếp theo Id để hiển thị ảnh hoặc tải tài liệu.
    /// </summary>
    [HttpGet("media/content/{id:int}")]
    [Produces("application/octet-stream", "image/svg+xml", "image/png", "image/jpeg", "application/pdf")]
    public async Task<IActionResult> GetMediaContent(int id)
    {
        var (found, contentType, fileName, bytes) = await mediaSvc.GetContentAsync(id);
        if (!found) return NotFound(new { errorCode = "CKFinder_AssetNotFound", error = "Không tìm thấy tệp." });
        Response.Headers["Content-Disposition"] = $"inline; filename=\"{Uri.EscapeDataString(fileName)}\"";
        return File(bytes, contentType);
    }

    // ==================== System Portal (About / Contact / Biz.Web Index) ====================

    /// <summary>
    /// Port 1:1 Home/About.cshtml — trả thông tin phiên bản, kiến trúc và tỷ lệ phủ 100% 1:1.
    /// </summary>
    [HttpGet("portal/about")]
    public async Task<IActionResult> GetAbout()
        => Ok(await portalSvc.GetAboutAsync());

    /// <summary>
    /// Port 1:1 Home/Contact.cshtml — trả danh bạ hỗ trợ doanh nghiệp và các chi nhánh khu vực.
    /// </summary>
    [HttpGet("portal/contact")]
    public IActionResult GetContact()
        => Ok(portalSvc.GetContact());

    /// <summary>
    /// Port 1:1 ProductCenter.Biz.Web/Views/Home/Index.cshtml — trả danh mục Web API nghiệp vụ cho cổng tích hợp.
    /// </summary>
    [HttpGet("portal/biz-index")]
    public IActionResult GetBizPortalIndex()
        => Ok(portalSvc.GetBizPortalIndex());
}
