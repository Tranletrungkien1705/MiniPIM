using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;

namespace MiniPIM.Services;

/// <summary>
/// Dịch vụ cung cấp thông tin cổng hệ thống ProductCenter PIM Pro —
/// port 1:1 từ Views/Home/About.cshtml, Views/Home/Contact.cshtml và ProductCenter.Biz.Web/Views/Home/Index.cshtml.
/// </summary>
public sealed class PlatformPortalService(AppDbContext db, ICache cache) : IPlatformPortalService
{
    /// <inheritdoc />
    public async Task<PlatformAboutDto> GetAboutAsync()
    {
        var provider = db.Database.IsNpgsql() ? "PostgreSQL (Neon Cloud)" : "SQLite";
        var stats = new PlatformRuntimeStatsDto(
            Products: await db.Products.CountAsync(),
            ProductGroups: await db.Groups.CountAsync(),
            Customers: await db.Customers.CountAsync(),
            OrderPos: await db.OrderPos.CountAsync(),
            MediaAssets: await db.MediaAssets.CountAsync(),
            Areas: await db.MstAreas.CountAsync()
        );

        var modules = new List<PlatformModuleCoverageDto>
        {
            new("Mst_Product & Phân cấp L2PRD", "BindDataMst_Product, ProductInformation, ProductInformation_Update, LoadData, ProductIngredient, SearchProduct, GetBOM, ProductOtherInformation", "/products, /hierarchy", "100% 1:1"),
            new("Mst_Customer & Thông tin bổ sung", "BindDataMst_Customer, Create, Update, MainInformation, AdditionalInformation, Modals", "/customers, /master-data", "100% 1:1"),
            new("Ord_Ord_OrderPO", "BindDataOrd_Ord_OrderPO (công thức sau CK, còn lại, quy trình duyệt)", "/orders", "100% 1:1"),
            new("Danh mục nền & Địa giới", "LoadMst_Area, LoadMst_CustomerGroup, LoadMst_CustomerSource, LoadMst_Province, LoadMst_District, LoadMst_Ward, LoadMst_GovIDType", "/master-data", "100% 1:1"),
            new("Kho tài nguyên & CKFinder", "connector.aspx, standalone.aspx, popup.aspx, popups.aspx", "/media", "100% 1:1"),
            new("Cổng hệ thống & Biz Web API", "Home/About.cshtml, Home/Contact.cshtml, ProductCenter.Biz.Web/Home/Index.cshtml", "/portal", "100% 1:1")
        };

        return new PlatformAboutDto(
            ApplicationName: "ProductCenter PIM Pro",
            Version: "v2.0 Enterprise (100% 1:1)",
            Edition: "idocNet Commercial Catalog Suite",
            SourceOrigin: "2019.4.ProductCenter (Dev/V20)",
            Description: "Nền tảng Quản trị Dữ liệu Sản phẩm Tập trung (PIM), Khách hàng đa vai trò, Định mức BOM/L2PRD, Đơn đặt hàng đại lý OrderPO và Kho tài nguyên Media CKFinder cấp chuẩn dữ liệu cho toàn hệ sinh thái DMS / WMS / Stamp.",
            DatabaseProvider: provider,
            CacheEnabled: cache.Enabled,
            ArchitectureStack:
            [
                "ASP.NET Core 8.0 Web API + MVC Razor",
                "Entity Framework Core 8 (Neon PostgreSQL & SQLite Auto-Migration)",
                "React 18 + Vite Enterprise SPA (Emerald Catalog Design System)",
                "MiniSSO OIDC RS256 + Multi-Tenant X-Api-Key",
                "Serilog + OpenSearch + Redis Distributed Cache + Swagger OpenAPI"
            ],
            Modules: modules,
            Stats: stats
        );
    }

    /// <inheritdoc />
    public PlatformContactDto GetContact() => new(
        CompanyName: "Công ty Cổ phần Công nghệ idocNet — Khối Giải pháp Doanh nghiệp",
        SupportEmail: "support@idocnet.com",
        MarketingEmail: "solutions@idocnet.com",
        Hotline: "1900 636 882 (Ext. 102 — PIM / Catalog)",
        SlaSummary: "Hỗ trợ kỹ thuật 24/7 cho đối tác Enterprise · Phản hồi P1 trong 15 phút · Đồng bộ API Master Data 99.95% uptime.",
        Branches:
        [
            new("Miền Bắc (Trụ sở chính)", "idocNet Hà Nội HQ", "Tầng 8, Tòa nhà Thành Công, 79 Dịch Vọng Hậu, Cầu Giấy, Hà Nội", "024 7300 6882", "hanoi@idocnet.com"),
            new("Miền Nam", "Văn phòng TP. Hồ Chí Minh", "Tầng 6, Tòa nhà Viettel Complex, 285 Cách Mạng Tháng 8, Quận 10, TP.HCM", "028 7300 6882", "hcm@idocnet.com"),
            new("Miền Trung", "Trung tâm Hỗ trợ Đà Nẵng", "Số 45 Nguyễn Hữu Thọ, Quận Hải Châu, TP. Đà Nẵng", "0236 7300 682", "danang@idocnet.com")
        ]
    );

    /// <inheritdoc />
    public BizPortalIndexDto GetBizPortalIndex() => new(
        ServiceName: "ProductCenter.Biz.Web — Enterprise PIM RESTful Gateway",
        BaseUrlHint: "/api/v1 & /api",
        AuthScheme: "MiniSSO OIDC Bearer JWT hoặc Header X-Api-Key (Multi-Tenant)",
        SwaggerUrl: "/swagger",
        EndpointGroups:
        [
            new("Public Catalog & Integration API", "Cấp danh mục sản phẩm Active chuẩn hóa cho MiniDMS, MiniWMS và MiniStamp.",
            [
                new("GET", "/api/products", "Danh sách hàng hóa đang kinh doanh", "/api/products"),
                new("GET", "/api/products/{code}", "Chi tiết SKU kèm Attributes & BOM", "/api/products/PT-LOC-DAU"),
                new("GET", "/api/v1/catalog/{code}", "Catalog công khai theo mã hàng", "/api/v1/catalog/COMBO-BD1")
            ]),
            new("Mst_Product, L2PRD & BOM API", "Quản trị danh mục sản phẩm gốc, đơn vị quy đổi L2PRD và công thức định mức BOM.",
            [
                new("GET", "/api/v1/products", "Tra cứu hàng hóa đa tiêu chí", "/api/v1/products"),
                new("GET", "/api/v1/products/load-data", "Cây phân cấp ROOTBASEPRD / BASEPRD / L2PRD", "/api/v1/products/load-data"),
                new("GET", "/api/v1/products/bom-lookup", "Tra cứu thành phần & thành tiền BOM (GetBOM)", "/api/v1/products/bom-lookup?prdid=COMBO-BD1")
            ]),
            new("Mst_Customer & Master Data API", "Quản trị khách hàng đa vai trò, cây địa bàn, địa giới hành chính và loại giấy tờ.",
            [
                new("GET", "/api/v1/customers", "Danh sách khách hàng / đại lý / NCC", "/api/v1/customers"),
                new("GET", "/api/v1/areas", "Cây phân cấp địa bàn Mst_AreaExt", "/api/v1/areas"),
                new("GET", "/api/v1/gov-id-types", "Danh mục loại giấy tờ pháp lý", "/api/v1/gov-id-types")
            ]),
            new("Ord_Ord_OrderPO & Media Connector", "Quản lý đơn đặt hàng đại lý PO và CKFinder Media Connector.",
            [
                new("GET", "/api/v1/order-pos", "Danh sách & tổng hợp công nợ OrderPO", "/api/v1/order-pos"),
                new("GET", "/api/v1/media/connector", "CKFinder Connector Init / GetFolders / GetFiles", "/api/v1/media/connector?command=Init&type=Images"),
                new("GET", "/api/v1/media", "Danh sách tệp & hình ảnh trong kho Media", "/api/v1/media")
            ])
        ]
    );
}
