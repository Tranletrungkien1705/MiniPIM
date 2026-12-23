using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using VinaCore.Core.Media;

namespace MiniPIM.Services;

/// <summary>
/// Dịch vụ xử lý kho tài nguyên &amp; CKFinder Connector — port 1:1 từ CKFinder (config.ascx, connector.aspx)
/// và HomeController.UploadFileServer (2019.4.ProductCenter).
/// </summary>
public sealed class MediaConnectorService(AppDbContext db) : IMediaConnectorService
{
    /// <summary>Dung lượng tải lên tối đa 25MB theo HomeController.FileUploadSize.</summary>
    public const long MaxUploadBytes = 26_214_400;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "bmp", "gif", "jpeg", "jpg", "png", "webp", "svg"
    };

    private static readonly HashSet<string> FileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "7z", "bmp", "csv", "doc", "docx", "gif", "gz", "htm", "html", "jpeg", "jpg",
        "mdb", "mp4", "ods", "odt", "pdf", "png", "pps", "ppsx", "ppt", "pptx", "psd",
        "rar", "rtf", "svg", "txt", "webm", "webp", "xls", "xlsx", "xml", "zip"
    };

    private static readonly HashSet<string> DangerousMiddleExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "dll", "bat", "cmd", "ps1", "sh", "php", "asp", "aspx", "jsp", "cgi"
    };

    private static readonly Regex UnsafeNameRx = new(@"[<>:""/\\|?*\x00-\x1F]", RegexOptions.Compiled);

    /// <inheritdoc />
    public async Task<List<MediaAssetDto>> ListAssetsAsync(string? resourceType, string? folderPath, string? q, bool includeFolders = true, string? tag = null, string? assetCategory = null, string? productCode = null)
    {
        var rType = NormalizeResourceType(resourceType, allowAll: true);
        var folder = string.IsNullOrWhiteSpace(folderPath) ? null : NormalizeFolderPath(folderPath);

        var query = db.MediaAssets.Where(x => x.FlagActive == "1").AsQueryable();
        if (!string.IsNullOrEmpty(rType))
            query = query.Where(x => x.ResourceType == rType);
        if (!string.IsNullOrEmpty(folder))
            query = query.Where(x => x.FolderPath == folder);
        if (!includeFolders)
            query = query.Where(x => !x.IsFolder);
        if (!string.IsNullOrWhiteSpace(assetCategory))
            query = query.Where(x => x.AssetCategory == assetCategory.Trim());
        if (!string.IsNullOrWhiteSpace(productCode))
            query = query.Where(x => x.ProductCode == productCode.Trim());

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(x =>
                EF.Functions.Like(x.FileName, pat) ||
                (x.Description != null && EF.Functions.Like(x.Description, pat)) ||
                (x.Tags != null && EF.Functions.Like(x.Tags, pat)) ||
                (x.ProductCode != null && EF.Functions.Like(x.ProductCode, pat)) ||
                EF.Functions.Like(x.Extension, pat));
        }

        var rows = await query
            .OrderByDescending(x => x.IsFolder)
            .ThenBy(x => x.FolderPath)
            .ThenBy(x => x.FileName)
            .AsNoTracking().ToListAsync();

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var tagKw = tag.Trim();
            rows = rows.Where(x => !string.IsNullOrWhiteSpace(x.Tags) &&
                x.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(t => t.Equals(tagKw, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        var hashCounts = rows
            .Where(x => !x.IsFolder && !string.IsNullOrWhiteSpace(x.Sha256Hash))
            .GroupBy(x => x.Sha256Hash!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return rows.Select(x => ToDto(x, !string.IsNullOrWhiteSpace(x.Sha256Hash) && hashCounts.GetValueOrDefault(x.Sha256Hash) > 1)).ToList();
    }

    /// <inheritdoc />
    public async Task<object> GetDamStatsAsync()
    {
        var files = await db.MediaAssets.AsNoTracking().Where(x => x.FlagActive == "1" && !x.IsFolder).ToListAsync();
        var products = await db.Products.AsNoTracking().Where(p => p.Status == ProductStatus.Active).ToListAsync();
        var hashGroups = files.Where(f => !string.IsNullOrWhiteSpace(f.Sha256Hash))
            .GroupBy(f => f.Sha256Hash!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .ToList();
        var images = files.Where(f => f.ResourceType == "Images").ToList();
        var channelReadyImages = images.Count(f => f.WidthPx >= 800 && f.HeightPx >= 800);
        var taggedFiles = files.Count(f => !string.IsNullOrWhiteSpace(f.Tags));
        var linkedSkus = files.Where(f => !string.IsNullOrWhiteSpace(f.ProductCode))
            .Select(f => f.ProductCode!).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var prodsWithImage = products.Count(p => !string.IsNullOrWhiteSpace(p.ImageUrl));
        var topTags = files
            .Where(f => !string.IsNullOrWhiteSpace(f.Tags))
            .SelectMany(f => f.Tags!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(t => t.ToLowerInvariant())
            .Select(g => new { tag = g.Key, count = g.Count() })
            .OrderByDescending(g => g.count)
            .Take(12)
            .ToList();
        var byCategory = files
            .GroupBy(f => string.IsNullOrWhiteSpace(f.AssetCategory) ? "Gallery" : f.AssetCategory)
            .Select(g => new { category = g.Key, count = g.Count() })
            .OrderByDescending(g => g.count)
            .ToList();

        return new
        {
            totalAssets = files.Count,
            totalImages = images.Count,
            totalDocuments = files.Count - images.Count,
            taggedFiles,
            channelReadyImages,
            duplicateHashGroups = hashGroups.Count,
            duplicateAssetsCount = hashGroups.Sum(g => g.Count() - 1),
            linkedSkuCount = linkedSkus,
            productImageCoveragePct = products.Count > 0 ? Math.Round(prodsWithImage * 100.0 / products.Count, 1) : 100.0,
            totalSizeKb = Math.Round(files.Sum(f => f.SizeBytes) / 1024.0, 1),
            topTags,
            byCategory
        };
    }

    /// <inheritdoc />
    public async Task<MediaOpResult> DispatchConnectorCommandAsync(
        string? command,
        string? resourceType,
        string? currentFolder,
        string? newFolderName,
        string? fileName,
        string? newFileName,
        string? actor)
    {
        var cmd = (command ?? "Init").Trim();
        var rType = NormalizeResourceType(resourceType, allowAll: false);
        var folder = NormalizeFolderPath(currentFolder);

        switch (cmd.ToUpperInvariant())
        {
            case "INIT":
                return new MediaOpResult(true, Payload: new
                {
                    command = "Init",
                    ckfinderVersion = "2.6-1to1",
                    maxUploadBytes = MaxUploadBytes,
                    resourceTypes = new[]
                    {
                        new { name = "Images", allowedExtensions = ImageExtensions.OrderBy(x => x).ToArray() },
                        new { name = "Files", allowedExtensions = FileExtensions.OrderBy(x => x).ToArray() }
                    },
                    acl = new { folderView = true, folderCreate = true, folderRename = true, folderDelete = true, fileView = true, fileUpload = true, fileRename = true, fileDelete = true }
                });

            case "GETFOLDERS":
            {
                var folders = await db.MediaAssets
                    .Where(x => x.FlagActive == "1" && x.IsFolder && x.ResourceType == rType && x.FolderPath == folder)
                    .OrderBy(x => x.FileName)
                    .AsNoTracking().ToListAsync();
                return new MediaOpResult(true, Payload: new
                {
                    command = "GetFolders",
                    resourceType = rType,
                    currentFolder = folder,
                    folders = folders.Select(f => ToDto(f)).ToList()
                });
            }

            case "GETFILES":
            {
                var files = await db.MediaAssets
                    .Where(x => x.FlagActive == "1" && !x.IsFolder && x.ResourceType == rType && x.FolderPath == folder)
                    .OrderBy(x => x.FileName)
                    .AsNoTracking().ToListAsync();
                return new MediaOpResult(true, Payload: new
                {
                    command = "GetFiles",
                    resourceType = rType,
                    currentFolder = folder,
                    files = files.Select(f => ToDto(f)).ToList()
                });
            }

            case "CREATEFOLDER":
                return await CreateFolderAsync(new MediaFolderReq
                {
                    ResourceType = rType,
                    ParentFolder = folder,
                    FolderName = newFolderName ?? "",
                    CreateBy = actor
                }, actor);

            case "RENAMEFILE":
            {
                if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(newFileName))
                    return new MediaOpResult(false, "CKFinder_InvalidFileName", "Cần tên tệp hiện tại và tên tệp mới!");
                var target = await db.MediaAssets.FirstOrDefaultAsync(x =>
                    !x.IsFolder && x.ResourceType == rType && x.FolderPath == folder && x.FileName == fileName.Trim());
                if (target == null)
                    return new MediaOpResult(false, "CKFinder_FileNotFound", $"Không tìm thấy tệp \"{fileName}\".");
                return await UpdateAssetAsync(target.Id, new MediaUpdateReq { FileName = newFileName });
            }

            case "DELETEFILES":
            {
                if (string.IsNullOrWhiteSpace(fileName))
                    return new MediaOpResult(false, "CKFinder_InvalidFileName", "Chưa chỉ định tên tệp cần xóa!");
                var target = await db.MediaAssets.FirstOrDefaultAsync(x =>
                    !x.IsFolder && x.ResourceType == rType && x.FolderPath == folder && x.FileName == fileName.Trim());
                if (target == null)
                    return new MediaOpResult(false, "CKFinder_FileNotFound", $"Không tìm thấy tệp \"{fileName}\".");
                return await DeleteAssetAsync(target.Id);
            }

            case "DELETEFOLDER":
            {
                var trimmed = folder.Trim('/');
                if (string.IsNullOrEmpty(trimmed))
                    return new MediaOpResult(false, "CKFinder_CannotDeleteRootFolder", "Không thể xóa thư mục gốc '/'!");
                var parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
                var folderName = parts[^1];
                var parentPath = parts.Length == 1 ? "/" : "/" + string.Join("/", parts[..^1]) + "/";
                var target = await db.MediaAssets.FirstOrDefaultAsync(x =>
                    x.IsFolder && x.ResourceType == rType && x.FolderPath == parentPath && x.FileName == folderName);
                if (target == null)
                    return new MediaOpResult(false, "CKFinder_FolderNotFound", $"Không tìm thấy thư mục \"{folder}\".");
                return await DeleteAssetAsync(target.Id);
            }

            default:
                return new MediaOpResult(false, "CKFinder_UnsupportedCommand", $"Lệnh CKFinder \"{cmd}\" không được hỗ trợ.");
        }
    }

    /// <inheritdoc />
    public async Task<MediaOpResult> CreateFolderAsync(MediaFolderReq req, string? actor)
    {
        var rType = NormalizeResourceType(req.ResourceType, allowAll: false);
        var parent = NormalizeFolderPath(req.ParentFolder);
        var name = (req.FolderName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name) || UnsafeNameRx.IsMatch(name) || name is "." or "..")
            return new MediaOpResult(false, "CKFinder_InvalidFolderName", "Tên thư mục không hợp lệ hoặc chứa ký tự cấm!");

        if (await db.MediaAssets.AnyAsync(x => x.IsFolder && x.ResourceType == rType && x.FolderPath == parent && x.FileName == name))
            return new MediaOpResult(false, "CKFinder_FolderAlreadyExists", $"Thư mục \"{name}\" đã tồn tại!");

        var childPath = parent == "/" ? $"/{name}/" : $"{parent}{name}/";
        var entity = new MediaAsset
        {
            ResourceType = rType,
            FolderPath = parent,
            FileName = name,
            Extension = "",
            ContentType = "inode/directory",
            SizeBytes = 0,
            IsFolder = true,
            UrlPath = childPath,
            FlagActive = "1",
            CreateBy = actor ?? req.CreateBy ?? "system",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.MediaAssets.Add(entity);
        await db.SaveChangesAsync();
        return new MediaOpResult(true, Payload: ToDto(entity));
    }

    /// <inheritdoc />
    public async Task<MediaOpResult> SaveUploadAsync(
        string? resourceType,
        string? folderPath,
        string fileName,
        string? contentType,
        byte[] bytes,
        string? description,
        string? actor,
        string? tags = null,
        string? assetCategory = null,
        int widthPx = 0,
        int heightPx = 0,
        string? productCode = null)
    {
        var rType = NormalizeResourceType(resourceType, allowAll: false);
        var folder = NormalizeFolderPath(folderPath);
        var cleanName = Path.GetFileName((fileName ?? "").Trim());

        if (string.IsNullOrWhiteSpace(cleanName) || UnsafeNameRx.IsMatch(cleanName))
            return new MediaOpResult(false, "CKFinder_InvalidFileName", "Tên tệp không hợp lệ hoặc chứa ký tự không an toàn!");

        // Guard CheckDoubleExtension theo config.ascx:110
        var dotParts = cleanName.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (dotParts.Length < 2)
            return new MediaOpResult(false, "CKFinder_MissingExtension", "Tệp tải lên phải có phần mở rộng hợp lệ!");
        for (int i = 1; i < dotParts.Length - 1; i++)
        {
            if (DangerousMiddleExtensions.Contains(dotParts[i]))
                return new MediaOpResult(false, "CKFinder_UnsafeDoubleExtension", $"Tên tệp chứa phần mở rộng kép bị cấm (.{dotParts[i]})!");
        }

        var ext = dotParts[^1].ToLowerInvariant();
        var allowed = rType == "Images" ? ImageExtensions : FileExtensions;
        if (!allowed.Contains(ext))
            return new MediaOpResult(false, "CKFinder_InvalidExtension", $"Định dạng .{ext} không được phép trong nhóm {rType}!");

        if (bytes.LongLength > MaxUploadBytes)
            return new MediaOpResult(false, "CKFinder_FileTooLarge", "File đính kèm có dung lượng vượt quá 25MB!");

        // Tự động tránh ghi đè bằng hậu tố thời gian nếu trùng tên trong cùng thư mục
        var finalName = cleanName;
        if (await db.MediaAssets.AnyAsync(x => !x.IsFolder && x.ResourceType == rType && x.FolderPath == folder && x.FileName == finalName))
        {
            var baseName = Path.GetFileNameWithoutExtension(cleanName);
            finalName = $"{baseName}_{DateTime.UtcNow:HHmmssfff}.{ext}";
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var hasDuplicate = await db.MediaAssets.AnyAsync(x => !x.IsFolder && x.Sha256Hash == sha256);
        var (w, h) = InferImageDimensions(ext, bytes, widthPx, heightPx);
        var category = string.IsNullOrWhiteSpace(assetCategory)
            ? (rType == "Images" ? "Gallery" : "Datasheet")
            : assetCategory.Trim();

        var mime = string.IsNullOrWhiteSpace(contentType) ? InferContentType(ext) : contentType.Trim();
        var r2 = await CloudflareR2EdgeUploader.TryUploadAsync(
            bytes, finalName, mime, "minipim", string.IsNullOrWhiteSpace(productCode) ? rType : productCode.Trim());

        var entity = new MediaAsset
        {
            ResourceType = rType,
            FolderPath = folder,
            FileName = finalName,
            Extension = ext,
            ContentType = mime,
            SizeBytes = bytes.LongLength,
            IsFolder = false,
            DataBase64 = r2.Ok ? null : Convert.ToBase64String(bytes),
            Description = description?.Trim(),
            Tags = NormalizeTags(tags),
            AssetCategory = category,
            WidthPx = w,
            HeightPx = h,
            Sha256Hash = sha256,
            ProductCode = string.IsNullOrWhiteSpace(productCode) ? null : productCode.Trim(),
            FlagActive = "1",
            CreateBy = actor ?? "system",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.MediaAssets.Add(entity);
        await db.SaveChangesAsync();

        entity.UrlPath = r2.Ok && !string.IsNullOrWhiteSpace(r2.Url) ? r2.Url : $"/api/v1/media/content/{entity.Id}";
        entity.ThumbUrl = ImageExtensions.Contains(ext) ? entity.UrlPath : null;
        await db.SaveChangesAsync();

        return new MediaOpResult(true, Payload: ToDto(entity, hasDuplicate));
    }

    /// <inheritdoc />
    public async Task<MediaOpResult> UpdateAssetAsync(int id, MediaUpdateReq req)
    {
        var entity = await db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id);
        if (entity == null)
            return new MediaOpResult(false, "CKFinder_AssetNotFound", "Không tìm thấy tài nguyên Media.");

        if (!string.IsNullOrWhiteSpace(req.FileName))
        {
            var nextName = Path.GetFileName(req.FileName.Trim());
            if (string.IsNullOrWhiteSpace(nextName) || UnsafeNameRx.IsMatch(nextName))
                return new MediaOpResult(false, "CKFinder_InvalidFileName", "Tên mới chứa ký tự không hợp lệ!");

            if (!entity.IsFolder)
            {
                var nextExt = Path.GetExtension(nextName).TrimStart('.').ToLowerInvariant();
                var allowed = entity.ResourceType == "Images" ? ImageExtensions : FileExtensions;
                if (string.IsNullOrEmpty(nextExt) || !allowed.Contains(nextExt))
                    return new MediaOpResult(false, "CKFinder_InvalidExtension", $"Phần mở rộng mới .{nextExt} không hợp lệ cho nhóm {entity.ResourceType}!");
                entity.Extension = nextExt;
                entity.ContentType = InferContentType(nextExt);
            }

            if (await db.MediaAssets.AnyAsync(x => x.Id != id && x.IsFolder == entity.IsFolder &&
                x.ResourceType == entity.ResourceType && x.FolderPath == entity.FolderPath && x.FileName == nextName))
                return new MediaOpResult(false, "CKFinder_DuplicateName", $"Tên \"{nextName}\" đã tồn tại trong thư mục!");

            if (entity.IsFolder)
            {
                var oldChildPrefix = entity.FolderPath == "/" ? $"/{entity.FileName}/" : $"{entity.FolderPath}{entity.FileName}/";
                var newChildPrefix = entity.FolderPath == "/" ? $"/{nextName}/" : $"{entity.FolderPath}{nextName}/";
                var children = await db.MediaAssets.Where(x => x.ResourceType == entity.ResourceType && x.FolderPath.StartsWith(oldChildPrefix)).ToListAsync();
                foreach (var c in children)
                    c.FolderPath = newChildPrefix + c.FolderPath[oldChildPrefix.Length..];
                entity.UrlPath = newChildPrefix;
            }
            entity.FileName = nextName;
        }

        if (req.Description != null) entity.Description = req.Description.Trim();
        if (req.Tags != null) entity.Tags = NormalizeTags(req.Tags);
        if (!string.IsNullOrWhiteSpace(req.AssetCategory)) entity.AssetCategory = req.AssetCategory.Trim();
        if (req.WidthPx.HasValue && req.WidthPx.Value >= 0) entity.WidthPx = req.WidthPx.Value;
        if (req.HeightPx.HasValue && req.HeightPx.Value >= 0) entity.HeightPx = req.HeightPx.Value;
        if (req.ProductCode != null) entity.ProductCode = string.IsNullOrWhiteSpace(req.ProductCode) ? null : req.ProductCode.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var dup = !entity.IsFolder && !string.IsNullOrWhiteSpace(entity.Sha256Hash) &&
            await db.MediaAssets.AnyAsync(x => x.Id != id && !x.IsFolder && x.Sha256Hash == entity.Sha256Hash);
        return new MediaOpResult(true, Payload: ToDto(entity, dup));
    }

    /// <inheritdoc />
    public async Task<MediaOpResult> DeleteAssetAsync(int id)
    {
        var entity = await db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id);
        if (entity == null)
            return new MediaOpResult(false, "CKFinder_AssetNotFound", "Không tìm thấy tài nguyên Media cần xóa.");

        if (entity.IsFolder)
        {
            var childFolderPath = entity.FolderPath == "/" ? $"/{entity.FileName}/" : $"{entity.FolderPath}{entity.FileName}/";
            if (await db.MediaAssets.AnyAsync(x => x.ResourceType == entity.ResourceType && x.FolderPath.StartsWith(childFolderPath)))
                return new MediaOpResult(false, "CKFinder_FolderNotEmpty", $"Thư mục \"{entity.FileName}\" đang chứa tệp hoặc thư mục con, không thể xóa!");
        }

        else
        {
            string[] urls = [$"/api/v1/media/{id}", $"/api/v1/media/content/{id}", entity.UrlPath ?? ""];
            var usedBy = (await db.Products.AsNoTracking()
                    .Where(p => urls.Contains(p.ImageUrl) || urls.Contains(p.ProductDrawing) || urls.Contains(p.ProductMnfUrl)
                        || (p.ProductImagePathList != null && urls.Any(u => u != "" && p.ProductImagePathList.Contains(u)))
                        || (p.ProductFilePathList != null && urls.Any(u => u != "" && p.ProductFilePathList.Contains(u))))
                    .Select(p => new { p.Code, Refs = p.ImageUrl + "\n" + p.ProductDrawing + "\n" + p.ProductMnfUrl + "\n" + p.ProductImagePathList + "\n" + p.ProductFilePathList })
                    .ToListAsync())
                .FirstOrDefault(p => urls.Any(u => u != "" && Regex.IsMatch(p.Refs, Regex.Escape(u) + @"(?!\d)")));
            if (usedBy != null)
                return new MediaOpResult(false, "CKFinder_AssetInUse", $"Tệp \"{entity.FileName}\" đang dùng ở hàng hóa {usedBy.Code}. Hãy gỡ khỏi hàng hóa trước khi xóa.");
        }

        if (CloudflareR2EdgeUploader.IsCloudflareR2Url(entity.UrlPath))
            await CloudflareR2EdgeUploader.TryDeleteAsync(entity.UrlPath);

        db.MediaAssets.Remove(entity);
        await db.SaveChangesAsync();
        return new MediaOpResult(true, Payload: new { deleted = 1 });
    }

    /// <inheritdoc />
    public async Task<(bool Found, string ContentType, string FileName, byte[] Bytes)> GetContentAsync(int id)
    {
        var entity = await db.MediaAssets.FirstOrDefaultAsync(x => x.Id == id && !x.IsFolder);
        if (entity == null) return (false, "application/octet-stream", "", []);

        if (!string.IsNullOrWhiteSpace(entity.DataBase64))
        {
            try
            {
                return (true, entity.ContentType, entity.FileName, Convert.FromBase64String(entity.DataBase64));
            }
            catch (Exception ex)
            {
                // Fallback bên dưới nếu chuỗi base64 bị lỗi định dạng
                Console.Error.WriteLine($"[MiniPIM] Media base64 decode fallback ({ex.GetType().Name})");
            }
        }
        if (CloudflareR2EdgeUploader.IsCloudflareR2Url(entity.UrlPath))
        {
            var r2Bytes = await CloudflareR2EdgeUploader.TryDownloadAsync(entity.UrlPath);
            if (r2Bytes != null && r2Bytes.Length > 0)
                return (true, entity.ContentType, entity.FileName, r2Bytes);
        }

        var fallbackSvg = BuildPlaceholderSvg(entity.FileName, entity.ResourceType);
        return (true, "image/svg+xml", entity.FileName, Encoding.UTF8.GetBytes(fallbackSvg));
    }

    private static string NormalizeResourceType(string? resourceType, bool allowAll)
    {
        var raw = (resourceType ?? "").Trim();
        if (string.IsNullOrEmpty(raw)) return allowAll ? "" : "Images";
        if (raw.Equals("Files", StringComparison.OrdinalIgnoreCase)) return "Files";
        if (raw.Equals("Images", StringComparison.OrdinalIgnoreCase)) return "Images";
        return allowAll ? "" : "Images";
    }

    private static string NormalizeFolderPath(string? folderPath)
    {
        var f = (folderPath ?? "/").Trim().Replace('\\', '/');
        if (!f.StartsWith('/')) f = "/" + f;
        if (!f.EndsWith('/')) f += "/";
        return Regex.Replace(f, "/{2,}", "/");
    }

    private static string InferContentType(string ext) => ext.ToLowerInvariant() switch
    {
        "jpg" or "jpeg" => "image/jpeg",
        "png" => "image/png",
        "gif" => "image/gif",
        "webp" => "image/webp",
        "svg" => "image/svg+xml",
        "bmp" => "image/bmp",
        "pdf" => "application/pdf",
        "mp4" => "video/mp4",
        "webm" => "video/webm",
        "txt" or "csv" => "text/plain; charset=utf-8",
        "html" or "htm" => "text/html; charset=utf-8",
        "xml" => "application/xml",
        "json" => "application/json",
        "xls" => "application/vnd.ms-excel",
        "xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "doc" => "application/msword",
        "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "zip" => "application/zip",
        _ => "application/octet-stream"
    };

    private static string BuildPlaceholderSvg(string label, string rType)
    {
        var safe = System.Net.WebUtility.HtmlEncode(label);
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="320" height="200" viewBox="0 0 320 200">
              <rect width="320" height="200" rx="12" fill="#ecfdf5" stroke="#059669" stroke-width="2"/>
              <text x="160" y="90" text-anchor="middle" font-family="sans-serif" font-size="14" font-weight="700" fill="#065f46">{rType}</text>
              <text x="160" y="118" text-anchor="middle" font-family="monospace" font-size="12" fill="#047857">{safe}</text>
            </svg>
            """;
    }

    private static string? NormalizeTags(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags)) return null;
        var clean = tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var joined = string.Join(",", clean);
        return string.IsNullOrEmpty(joined) ? null : joined;
    }

    private static (int w, int h) InferImageDimensions(string ext, byte[] bytes, int reqW, int reqH)
    {
        if (reqW > 0 && reqH > 0) return (reqW, reqH);
        if (ext == "svg")
        {
            var txt = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
            var wm = Regex.Match(txt, @"\bwidth\s*=\s*[""'](\d+)", RegexOptions.IgnoreCase);
            var hm = Regex.Match(txt, @"\bheight\s*=\s*[""'](\d+)", RegexOptions.IgnoreCase);
            if (wm.Success && hm.Success && int.TryParse(wm.Groups[1].Value, out var sw) && int.TryParse(hm.Groups[1].Value, out var sh))
                return (sw, sh);
        }
        else if (ext == "png" && bytes.Length >= 24 && bytes[0] == 0x89 && bytes[1] == 0x50)
        {
            var pw = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
            var ph = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
            if (pw > 0 && ph > 0) return (pw, ph);
        }
        return (reqW, reqH);
    }

    private static MediaAssetDto ToDto(MediaAsset x, bool isDuplicate = false) => new(
        x.Id,
        x.ResourceType,
        x.FolderPath,
        x.FileName,
        x.Extension,
        x.ContentType,
        x.SizeBytes,
        x.IsFolder,
        string.IsNullOrWhiteSpace(x.UrlPath) ? $"/api/v1/media/content/{x.Id}" : x.UrlPath,
        x.ThumbUrl,
        x.Description,
        x.Tags,
        string.IsNullOrWhiteSpace(x.AssetCategory) ? (x.ResourceType == "Images" ? "Gallery" : "Datasheet") : x.AssetCategory,
        x.WidthPx,
        x.HeightPx,
        x.Sha256Hash,
        x.ProductCode,
        isDuplicate,
        x.CreateBy,
        x.CreatedAt,
        x.UpdatedAt
    );
}
