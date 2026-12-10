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
            new("Quản trị Sản phẩm & Phân cấp L2PRD", "BindDataMst_Product, ProductInformation, LoadData, ProductIngredient, SearchProduct, GetBOM, ProductOtherInformation", "/products, /hierarchy", "100% React SPA"),
            new("Khách hàng & Trường động (Mst_Customer)", "BindDataMst_Customer, MainInformation, AdditionalInformation, Check trùng MST/SĐT/Email", "/customers, /master-data", "100% React SPA"),
            new("Đơn đặt hàng đại lý (Ord_Ord_OrderPO)", "Đơn PO nhiều dòng SKU, tự tra SpecPrice, VAT, chiết khấu & quy trình duyệt", "/orders", "100% React SPA"),
            new("Danh mục nền & Địa giới hành chính", "Mst_Area, Mst_CustomerGroup, Mst_CustomerSource, Mst_Province, Mst_District, Mst_Ward, Mst_GovIDType", "/master-data", "100% React SPA"),
            new("Kho tài nguyên Media & DAM", "Connector API, thư mục phân cấp, tải tệp, bộ chọn ảnh đơn/đa", "/media", "100% React SPA"),
            new("Phân phối Đa kênh, Phê duyệt & Báo cáo BI", "Product Workflow, Multi-level BOM Rollup, Channel Readiness & Analytics BI", "/reports, /portal", "100% React SPA")
        };

        return new PlatformAboutDto(
            ApplicationName: "MiniPIM Enterprise Suite",
            Version: "v2.5 Enterprise (100% React SPA)",
            Edition: "MiniPIM Commercial Catalog & Syndication Suite",
            SourceOrigin: "MiniPIM Enterprise Platform",
            Description: "Nền tảng Quản trị Dữ liệu Sản phẩm Tập trung (PIM), Phê duyệt Vòng đời SKU, Ma trận Biến thể & BOM đa cấp, Bảng giá quy cách, Khách hàng đa vai trò, Đơn đặt hàng đại lý OrderPO, Kho Media DAM và Phân phối Đa kênh.",
            DatabaseProvider: provider,
            CacheEnabled: cache.Enabled,
            ArchitectureStack:
            [
                "ASP.NET Core 8.0 Minimal & Web API",
                "Entity Framework Core 8 (Neon PostgreSQL & SQLite Auto-Migration)",
                "React 18 + Vite Pure Enterprise SPA (Emerald Catalog Design System)",
                "Đăng nhập một lần qua MiniSSO + X-Api-Key theo Tổ chức / Đơn vị",
                "ClosedXML (.xlsx) + PdfSharpCore (.pdf DejaVu Sans) + Serilog + Redis"
            ],
            Modules: modules,
            Stats: stats
        );
    }

    /// <inheritdoc />
    public PlatformContactDto GetContact() => new(
        CompanyName: "MiniPIM Enterprise — Khối Giải pháp Quản trị Danh mục Sản phẩm",
        SupportEmail: "support@minipim.vn",
        MarketingEmail: "solutions@minipim.vn",
        Hotline: "1900 636 882 (Ext. 102 — PIM / Catalog)",
        SlaSummary: "Hỗ trợ kỹ thuật 24/7 cho đối tác Enterprise · Phản hồi P1 trong 15 phút · Đồng bộ API Master Data 99.95% uptime.",
        Branches:
        [
            new("Miền Bắc (Trụ sở chính)", "MiniPIM Hà Nội HQ", "Tầng 8, Tòa nhà Thành Công, 79 Dịch Vọng Hậu, Cầu Giấy, Hà Nội", "024 7300 6882", "hanoi@minipim.vn"),
            new("Miền Nam", "Văn phòng TP. Hồ Chí Minh", "Tầng 6, Tòa nhà Viettel Complex, 285 Cách Mạng Tháng 8, Quận 10, TP.HCM", "028 7300 6882", "hcm@minipim.vn"),
            new("Miền Trung", "Trung tâm Hỗ trợ Đà Nẵng", "Số 45 Nguyễn Hữu Thọ, Quận Hải Châu, TP. Đà Nẵng", "0236 7300 682", "danang@minipim.vn")
        ]
    );

    /// <inheritdoc />
    public BizPortalIndexDto GetBizPortalIndex() => new(
        ServiceName: "MiniPIM.Biz.Gateway — Enterprise PIM RESTful Gateway",
        BaseUrlHint: "/api/v1 & /api",
        AuthScheme: "Đăng nhập một lần qua MiniSSO (Bearer) hoặc Header X-Api-Key (theo Tổ chức / Đơn vị)",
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
