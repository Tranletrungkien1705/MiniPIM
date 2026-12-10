namespace MiniPIM.Services;

/// <summary>
/// DTO thông tin một tệp hoặc thư mục trong kho tài nguyên Media (CKFinder Connector 1:1).
/// </summary>
public sealed record MediaAssetDto(
    int Id,
    string ResourceType,
    string FolderPath,
    string FileName,
    string Extension,
    string ContentType,
    long SizeBytes,
    bool IsFolder,
    string UrlPath,
    string? ThumbUrl,
    string? Description,
    string? Tags,
    string AssetCategory,
    int WidthPx,
    int HeightPx,
    string? Sha256Hash,
    string? ProductCode,
    bool IsDuplicate,
    string? CreateBy,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

/// <summary>
/// DTO yêu cầu tải lên tài nguyên qua JSON (dành cho client SPA / API tích hợp).
/// </summary>
public sealed class MediaUploadJsonReq
{
    /// <summary>Nhóm tài nguyên: Images hoặc Files.</summary>
    public string? ResourceType { get; set; }
    /// <summary>Đường dẫn thư mục đích (mặc định '/').</summary>
    public string? FolderPath { get; set; }
    /// <summary>Tên tệp gốc kèm phần mở rộng.</summary>
    public string FileName { get; set; } = "";
    /// <summary>MIME type (nếu bỏ trống sẽ tự suy diễn từ phần mở rộng).</summary>
    public string? ContentType { get; set; }
    /// <summary>Dữ liệu Base64 hoặc Data URL (data:...;base64,...).</summary>
    public string? DataBase64 { get; set; }
    /// <summary>Alias của DataBase64 cho VinaImageUploader (data:image/...;base64,...).</summary>
    public string? DataUrl { get; set; }
    /// <summary>Loại chủ sở hữu ('product' → OwnerId là mã SKU, lưu vào ProductCode).</summary>
    public string? OwnerType { get; set; }
    public string? OwnerId { get; set; }
    /// <summary>Nội dung văn bản/SVG thuần (tùy chọn khi tạo nhanh tài nguyên vector/text).</summary>
    public string? TextContent { get; set; }
    /// <summary>Mô tả / ghi chú tài nguyên.</summary>
    public string? Description { get; set; }
    /// <summary>DAM Tags phân cách dấu phẩy.</summary>
    public string? Tags { get; set; }
    /// <summary>Nhóm DAM (ProductHero | Gallery | Datasheet | Manual | ChannelBanner).</summary>
    public string? AssetCategory { get; set; }
    /// <summary>Chiều rộng ảnh (px).</summary>
    public int WidthPx { get; set; }
    /// <summary>Chiều cao ảnh (px).</summary>
    public int HeightPx { get; set; }
    /// <summary>Mã SKU gắn với tài nguyên.</summary>
    public string? ProductCode { get; set; }
    /// <summary>Người thực hiện tải lên.</summary>
    public string? CreateBy { get; set; }
}

/// <summary>
/// DTO yêu cầu tạo thư mục mới trong CKFinder Media Repository.
/// </summary>
public sealed class MediaFolderReq
{
    /// <summary>Nhóm tài nguyên: Images hoặc Files.</summary>
    public string? ResourceType { get; set; }
    /// <summary>Đường dẫn thư mục cha.</summary>
    public string? ParentFolder { get; set; }
    /// <summary>Tên thư mục mới.</summary>
    public string FolderName { get; set; } = "";
    /// <summary>Người tạo thư mục.</summary>
    public string? CreateBy { get; set; }
}

/// <summary>
/// DTO yêu cầu đổi tên hoặc cập nhật mô tả tài nguyên Media.
/// </summary>
public sealed class MediaUpdateReq
{
    /// <summary>Tên tệp / thư mục mới (tùy chọn).</summary>
    public string? FileName { get; set; }
    /// <summary>Mô tả mới (tùy chọn).</summary>
    public string? Description { get; set; }
    /// <summary>Thẻ tag DAM mới.</summary>
    public string? Tags { get; set; }
    /// <summary>Nhóm DAM mới.</summary>
    public string? AssetCategory { get; set; }
    /// <summary>Chiều rộng ảnh (px).</summary>
    public int? WidthPx { get; set; }
    /// <summary>Chiều cao ảnh (px).</summary>
    public int? HeightPx { get; set; }
    /// <summary>Mã SKU liên kết.</summary>
    public string? ProductCode { get; set; }
}

/// <summary>
/// Kết quả chuẩn hóa từ dịch vụ Media Connector (tránh ném exception cho lỗi nghiệp vụ).
/// </summary>
public sealed record MediaOpResult(
    bool Success,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    object? Payload = null
);

/// <summary>
/// Giao diện dịch vụ quản lý kho tài nguyên &amp; CKFinder Connector (SOLID — Dependency Inversion).
/// Port 1:1 từ CKFinder config.ascx, connector.aspx, standalone.aspx, popup.aspx, popups.aspx và HomeController.UploadFileServer.
/// </summary>
public interface IMediaConnectorService
{
    /// <summary>Liệt kê danh sách thư mục và tệp theo ResourceType, FolderPath, tag, category và từ khóa tìm kiếm.</summary>
    Task<List<MediaAssetDto>> ListAssetsAsync(string? resourceType, string? folderPath, string? q, bool includeFolders = true, string? tag = null, string? assetCategory = null, string? productCode = null);

    /// <summary>Thống kê kho tài nguyên DAM (tổng file, trùng lặp SHA-256, phủ chuẩn ảnh sàn >=800px, độ phủ SKU).</summary>
    Task<object> GetDamStatsAsync();

    /// <summary>Lấy chi tiết cấu hình &amp; danh sách cây thư mục theo chuẩn lệnh CKFinder Init / GetFolders / GetFiles.</summary>
    Task<MediaOpResult> DispatchConnectorCommandAsync(string? command, string? resourceType, string? currentFolder, string? newFolderName, string? fileName, string? newFileName, string? actor);

    /// <summary>Tạo thư mục mới với kiểm tra ký tự an toàn và chống trùng tên.</summary>
    Task<MediaOpResult> CreateFolderAsync(MediaFolderReq req, string? actor);

    /// <summary>Lưu tệp tải lên (từ IFormFile hoặc JSON Base64/SVG) với kiểm tra định dạng, double-extension và dung lượng tối đa 25MB.</summary>
    Task<MediaOpResult> SaveUploadAsync(string? resourceType, string? folderPath, string fileName, string? contentType, byte[] bytes, string? description, string? actor, string? tags = null, string? assetCategory = null, int widthPx = 0, int heightPx = 0, string? productCode = null);

    /// <summary>Đổi tên tệp/thư mục hoặc cập nhật mô tả.</summary>
    Task<MediaOpResult> UpdateAssetAsync(int id, MediaUpdateReq req);

    /// <summary>Xóa tệp hoặc thư mục rỗng.</summary>
    Task<MediaOpResult> DeleteAssetAsync(int id);

    /// <summary>Đọc nội dung nhị phân của tệp theo Id để phục vụ preview/download.</summary>
    Task<(bool Found, string ContentType, string FileName, byte[] Bytes)> GetContentAsync(int id);
}
