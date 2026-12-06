namespace MiniPIM.Services;

/// <summary>
/// DTO thông tin giới thiệu hệ thống ProductCenter PIM Pro (port 1:1 Home/About.cshtml).
/// </summary>
public sealed record PlatformAboutDto(
    string ApplicationName,
    string Version,
    string Edition,
    string SourceOrigin,
    string Description,
    string DatabaseProvider,
    bool CacheEnabled,
    IReadOnlyList<string> ArchitectureStack,
    IReadOnlyList<PlatformModuleCoverageDto> Modules,
    PlatformRuntimeStatsDto Stats
);

/// <summary>
/// DTO tỷ lệ phủ chuyển đổi 1:1 theo từng phân hệ nguồn 2019.4.ProductCenter.
/// </summary>
public sealed record PlatformModuleCoverageDto(
    string ModuleName,
    string SourceScreens,
    string TargetRoute,
    string Status
);

/// <summary>
/// DTO thống kê trực tiếp từ cơ sở dữ liệu cho màn About &amp; Portal.
/// </summary>
public sealed record PlatformRuntimeStatsDto(
    int Products,
    int ProductGroups,
    int Customers,
    int OrderPos,
    int MediaAssets,
    int Areas
);

/// <summary>
/// DTO thông tin liên hệ &amp; hỗ trợ doanh nghiệp (port 1:1 Home/Contact.cshtml).
/// </summary>
public sealed record PlatformContactDto(
    string CompanyName,
    string SupportEmail,
    string MarketingEmail,
    string Hotline,
    string SlaSummary,
    IReadOnlyList<BranchContactDto> Branches
);

/// <summary>
/// DTO thông tin chi nhánh hỗ trợ khu vực.
/// </summary>
public sealed record BranchContactDto(
    string Region,
    string OfficeName,
    string Address,
    string Phone,
    string Email
);

/// <summary>
/// DTO mô tả cổng Web API Biz (port 1:1 ProductCenter.Biz.Web/Views/Home/Index.cshtml).
/// </summary>
public sealed record BizPortalIndexDto(
    string ServiceName,
    string BaseUrlHint,
    string AuthScheme,
    string SwaggerUrl,
    IReadOnlyList<BizEndpointGroupDto> EndpointGroups
);

/// <summary>
/// DTO nhóm endpoint API trong cổng ProductCenter.Biz.Web.
/// </summary>
public sealed record BizEndpointGroupDto(
    string GroupTitle,
    string Description,
    IReadOnlyList<BizEndpointItemDto> Endpoints
);

/// <summary>
/// DTO mô tả từng endpoint API phục vụ tra cứu và kiểm thử trực tiếp trên giao diện.
/// </summary>
public sealed record BizEndpointItemDto(
    string Method,
    string Path,
    string Summary,
    string SamplePath
);

/// <summary>
/// Giao diện dịch vụ thông tin cổng hệ thống (About, Contact, Biz API Portal — SOLID DIP).
/// </summary>
public interface IPlatformPortalService
{
    /// <summary>Lấy thông tin giới thiệu hệ thống và số liệu runtime (About.cshtml).</summary>
    Task<PlatformAboutDto> GetAboutAsync();

    /// <summary>Lấy danh bạ liên hệ, hỗ trợ kỹ thuật và chi nhánh (Contact.cshtml).</summary>
    PlatformContactDto GetContact();

    /// <summary>Lấy danh mục Web API nghiệp vụ cho cổng ProductCenter.Biz.Web (Biz.Web/Views/Home/Index.cshtml).</summary>
    BizPortalIndexDto GetBizPortalIndex();
}
