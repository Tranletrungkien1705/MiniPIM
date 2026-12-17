using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Fonts;
using PdfSharpCore.Pdf;

namespace MiniPIM.Services;

public sealed record TableExportRequest(
    string? Title,
    string? Subtitle,
    string? FileName,
    List<string>? Headers,
    List<List<object?>>? Rows,
    List<double>? ColumnWidths);

public interface IPimExportService
{
    Task<byte[]> ExportPimExcelAsync();
    Task<byte[]> ExportPimPdfAsync();
    Task<byte[]?> ExportProductSpecPdfAsync(int productId);
    Task<(byte[] Bytes, string FileName)?> ExportMasterExcelAsync(string entity);
    Task<(byte[] Bytes, string FileName)?> ExportMasterPdfAsync(string entity);
    byte[] ExportTableExcel(TableExportRequest req);
    byte[] ExportTablePdf(TableExportRequest req);
}

internal sealed class PimUnicodeFontResolver : IFontResolver
{
    private static readonly object SyncLock = new();
    private static bool _initialized;
    private static byte[]? _regular;
    private static byte[]? _bold;
    private static byte[]? _italic;
    private static byte[]? _boldItalic;

    public string DefaultFontName => "DejaVu Sans";

    public static void EnsureRegistered()
    {
        if (_initialized) return;
        lock (SyncLock)
        {
            if (_initialized) return;
            try
            {
                GlobalFontSettings.FontResolver = new PimUnicodeFontResolver();
            }
            catch (InvalidOperationException ex)
            {
                // FontResolver already settled in process
                Console.Error.WriteLine($"[MiniPIM] FontResolver already initialized ({ex.GetType().Name})");
            }
            _initialized = true;
        }
    }

    private static byte[] LoadFontBytes(params string[] candidatePaths)
    {
        foreach (var path in candidatePaths)
        {
            if (File.Exists(path)) return File.ReadAllBytes(path);
        }
        return [];
    }

    private static void EnsureFontsLoaded()
    {
        if (_regular != null && _regular.Length > 0) return;
        lock (SyncLock)
        {
            if (_regular != null && _regular.Length > 0) return;
            _regular = LoadFontBytes(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "tahoma.ttf"));
            _bold = LoadFontBytes(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans-Bold.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeuib.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "tahomabd.ttf"));
            _italic = LoadFontBytes(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Oblique.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans-Oblique.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "ariali.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeuii.ttf"));
            _boldItalic = LoadFontBytes(
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-BoldOblique.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans-BoldOblique.ttf",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbi.ttf"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeuiz.ttf"));

            if (_bold.Length == 0) _bold = _regular;
            if (_italic.Length == 0) _italic = _regular;
            if (_boldItalic.Length == 0) _boldItalic = _bold;
        }
    }

    public byte[] GetFont(string faceName)
    {
        EnsureFontsLoaded();
        return faceName switch
        {
            "PimSans#B" => _bold!,
            "PimSans#I" => _italic!,
            "PimSans#BI" => _boldItalic!,
            _ => _regular!
        };
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var key = (isBold, isItalic) switch
        {
            (true, true) => "PimSans#BI",
            (true, false) => "PimSans#B",
            (false, true) => "PimSans#I",
            _ => "PimSans#R"
        };
        return new FontResolverInfo(key);
    }
}

public sealed class PimExportService(AppDbContext db, ITenantContext tenant) : IPimExportService
{
    private const string FontFamilyName = "DejaVu Sans";
    private static readonly XColor BrandColor = XColor.FromArgb(15, 118, 110);   // #0F766E
    private static readonly XColor DarkText = XColor.FromArgb(30, 41, 59);       // #1E293B
    private static readonly XColor MutedText = XColor.FromArgb(100, 116, 139);   // #64748B
    private static readonly XColor ZebraBg = XColor.FromArgb(248, 250, 252);     // #F8FAFC
    private static readonly XColor HeaderSoftBg = XColor.FromArgb(241, 245, 249);// #F1F5F9
    private static readonly XColor BorderLight = XColor.FromArgb(226, 232, 240); // #E2E8F0

    static PimExportService()
    {
        PimUnicodeFontResolver.EnsureRegistered();
    }

    public async Task<byte[]> ExportPimExcelAsync()
    {
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .AsNoTracking().ToListAsync();

        var groups = await db.Groups.OrderBy(g => g.Code).ToListAsync();
        var orders = await db.OrderPos.OrderByDescending(o => o.OrderDate).ThenBy(o => o.OrderPoNo).ToListAsync();

        using var wb = new XLWorkbook();

        // Sheet 1: Sản phẩm (SKU)
        var wsProd = wb.Worksheets.Add("SanPham_SKU");
        string[] prodHeaders =
        {
            "Mã SKU", "Mã hiển thị", "Tên hàng hóa", "Loại", "Nhóm hàng",
            "Nhãn hiệu", "ĐVT", "Giá nhập (VNĐ)", "Giá bán (VNĐ)", "VAT",
            "Phê duyệt", "Theo dõi Serial", "Theo dõi Lô", "Trạng thái", "Barcode", "Cập nhật"
        };
        double[] prodWidths = { 16, 16, 34, 12, 22, 18, 10, 16, 16, 10, 14, 14, 12, 16, 18, 18 };
        WriteHeader(wsProd, prodHeaders, prodWidths);
        for (int i = 0; i < products.Count; i++)
        {
            var p = products[i];
            int r = i + 2;
            wsProd.Cell(r, 1).Value = p.Code;
            wsProd.Cell(r, 2).Value = p.ProductCodeUser ?? p.Code;
            wsProd.Cell(r, 3).Value = p.Name;
            wsProd.Cell(r, 4).Value = p.ProductType;
            wsProd.Cell(r, 5).Value = p.Group?.Name ?? "—";
            wsProd.Cell(r, 6).Value = p.BrandName ?? p.BrandCode ?? "—";
            wsProd.Cell(r, 7).Value = p.Uom;
            wsProd.Cell(r, 8).Value = p.CostPrice;
            wsProd.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            wsProd.Cell(r, 9).Value = p.SalePrice;
            wsProd.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            wsProd.Cell(r, 10).Value = p.VatRateCode ?? "VAT10";
            wsProd.Cell(r, 11).Value = p.ApprovalStatus;
            wsProd.Cell(r, 12).Value = p.FlagSerial == "1" ? "Có" : "Không";
            wsProd.Cell(r, 13).Value = p.FlagLot == "1" ? "Có" : "Không";
            wsProd.Cell(r, 14).Value = p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng kinh doanh";
            wsProd.Cell(r, 15).Value = p.Barcode ?? "";
            wsProd.Cell(r, 16).Value = p.UpdatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            StyleDataRow(wsProd, r, prodHeaders.Length, i % 2 == 1);
        }

        // Sheet 2: Nhóm & Nhãn hiệu
        var wsCat = wb.Worksheets.Add("Nhom_NhanHieu");
        string[] catHeaders = { "Phân loại", "Mã", "Tên hiển thị", "Số SKU liên kết" };
        double[] catWidths = { 18, 20, 36, 18 };
        WriteHeader(wsCat, catHeaders, catWidths);
        int catRow = 2;
        foreach (var g in groups)
        {
            int cnt = products.Count(p => p.GroupId == g.Id);
            wsCat.Cell(catRow, 1).Value = "Nhóm hàng";
            wsCat.Cell(catRow, 2).Value = g.Code;
            wsCat.Cell(catRow, 3).Value = g.Name;
            wsCat.Cell(catRow, 4).Value = cnt;
            StyleDataRow(wsCat, catRow, catHeaders.Length, catRow % 2 == 1);
            catRow++;
        }
        var brandGroups = products
            .Where(p => !string.IsNullOrWhiteSpace(p.BrandCode) || !string.IsNullOrWhiteSpace(p.BrandName))
            .GroupBy(p => (Code: p.BrandCode ?? "", Name: p.BrandName ?? p.BrandCode ?? ""))
            .OrderBy(g => g.Key.Code);
        foreach (var bg in brandGroups)
        {
            wsCat.Cell(catRow, 1).Value = "Nhãn hiệu";
            wsCat.Cell(catRow, 2).Value = bg.Key.Code;
            wsCat.Cell(catRow, 3).Value = bg.Key.Name;
            wsCat.Cell(catRow, 4).Value = bg.Count();
            StyleDataRow(wsCat, catRow, catHeaders.Length, catRow % 2 == 1);
            catRow++;
        }

        // Sheet 3: BOM & Thông số kỹ thuật
        var wsBom = wb.Worksheets.Add("BOM_ThongSo");
        string[] bomHeaders = { "Mã SP cha", "Tên SP cha", "Loại mục", "Mã thành phần / Thuộc tính", "Tên / Giá trị", "Số lượng", "Hao hụt (%)", "ĐVT", "Đơn giá nhập", "Đơn giá bán" };
        double[] bomWidths = { 16, 30, 14, 24, 34, 12, 12, 10, 16, 16 };
        WriteHeader(wsBom, bomHeaders, bomWidths);
        int bomRow = 2;
        foreach (var p in products)
        {
            foreach (var attr in p.Attributes)
            {
                wsBom.Cell(bomRow, 1).Value = p.Code;
                wsBom.Cell(bomRow, 2).Value = p.Name;
                wsBom.Cell(bomRow, 3).Value = "Thông số";
                wsBom.Cell(bomRow, 4).Value = attr.Name;
                wsBom.Cell(bomRow, 5).Value = attr.Value ?? "";
                wsBom.Cell(bomRow, 6).Value = "";
                wsBom.Cell(bomRow, 7).Value = "";
                wsBom.Cell(bomRow, 8).Value = "";
                wsBom.Cell(bomRow, 9).Value = "";
                wsBom.Cell(bomRow, 10).Value = "";
                StyleDataRow(wsBom, bomRow, bomHeaders.Length, bomRow % 2 == 1);
                bomRow++;
            }
            foreach (var b in p.Bom)
            {
                wsBom.Cell(bomRow, 1).Value = p.Code;
                wsBom.Cell(bomRow, 2).Value = p.Name;
                wsBom.Cell(bomRow, 3).Value = "Định mức BOM";
                wsBom.Cell(bomRow, 4).Value = b.ComponentCode;
                wsBom.Cell(bomRow, 5).Value = b.ComponentName;
                wsBom.Cell(bomRow, 6).Value = b.Quantity;
                wsBom.Cell(bomRow, 7).Value = b.ScrapPct;
                wsBom.Cell(bomRow, 8).Value = b.Uom;
                wsBom.Cell(bomRow, 9).Value = b.UpBuy;
                wsBom.Cell(bomRow, 9).Style.NumberFormat.Format = "#,##0";
                wsBom.Cell(bomRow, 10).Value = b.UpSell;
                wsBom.Cell(bomRow, 10).Style.NumberFormat.Format = "#,##0";
                StyleDataRow(wsBom, bomRow, bomHeaders.Length, bomRow % 2 == 1);
                bomRow++;
            }
        }

        // Sheet 4: Đơn đặt hàng đại lý (PO)
        var wsPo = wb.Worksheets.Add("DonHang_PO");
        string[] poHeaders = { "Số PO", "Ngày lập", "Khu vực", "Mã đại lý", "Tên đại lý", "Trạng thái", "Tiền hàng", "Chiết khấu", "Thuế VAT", "Sau CK", "Đã thanh toán", "Còn lại" };
        double[] poWidths = { 18, 13, 18, 16, 28, 14, 16, 14, 14, 16, 16, 16 };
        WriteHeader(wsPo, poHeaders, poWidths);
        for (int i = 0; i < orders.Count; i++)
        {
            var o = orders[i];
            int r = i + 2;
            wsPo.Cell(r, 1).Value = o.OrderPoNo;
            wsPo.Cell(r, 2).Value = o.OrderDate ?? "";
            wsPo.Cell(r, 3).Value = o.AreaName ?? o.AreaCode ?? "—";
            wsPo.Cell(r, 4).Value = o.DealerCode ?? "—";
            wsPo.Cell(r, 5).Value = o.DealerSubName ?? "—";
            wsPo.Cell(r, 6).Value = o.OrdStatus;
            wsPo.Cell(r, 7).Value = o.TotalValOrdActual;
            wsPo.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            wsPo.Cell(r, 8).Value = o.TotalValDiscountActual;
            wsPo.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            wsPo.Cell(r, 9).Value = o.TotalVatAmount;
            wsPo.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            wsPo.Cell(r, 10).Value = o.TotalPriceAfterDiscount;
            wsPo.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
            wsPo.Cell(r, 11).Value = o.TotalValPaid;
            wsPo.Cell(r, 11).Style.NumberFormat.Format = "#,##0";
            wsPo.Cell(r, 12).Value = o.TotalValRemain;
            wsPo.Cell(r, 12).Style.NumberFormat.Format = "#,##0";
            StyleDataRow(wsPo, r, poHeaders.Length, i % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportPimPdfAsync()
    {
        PimUnicodeFontResolver.EnsureRegistered();
        var orgName = await ResolveOrgNameAsync();
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .AsNoTracking().ToListAsync();
        var groupCount = await db.Groups.CountAsync();
        var orderCount = await db.OrderPos.CountAsync();
        var bomRows = products
            .SelectMany(p => p.Attributes.Select(a => new { p.Code, p.Name, Kind = "Thông số", Key = a.Name, Val = a.Value ?? "—" })
                .Concat(p.Bom.Select(b => new { p.Code, p.Name, Kind = "BOM", Key = b.ComponentCode, Val = $"{b.ComponentName} ({b.Quantity:0.###} {b.Uom})" })))
            .ToList();

        using var doc = new PdfDocument();
        var ctx = new PdfLayoutHelper(
            doc,
            PageOrientation.Landscape,
            "DANH MỤC SẢN PHẨM & BẢNG THÔNG SỐ KỸ THUẬT PIM",
            $"Đơn vị: {orgName}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}  |  Tổng SKU: {products.Count}  |  Nhóm: {groupCount}  |  Đơn PO: {orderCount}");

        ctx.DrawSectionTitle("1. Bảng danh mục hàng hóa (SKU)");
        ctx.DrawTable(
            ["Mã SKU", "Tên hàng hóa", "Nhóm hàng", "Nhãn hiệu", "ĐVT", "Giá nhập", "Giá bán", "Phê duyệt", "Trạng thái"],
            [85, 175, 100, 85, 45, 70, 70, 68, 74],
            products.Select(p => new[]
            {
                p.Code,
                p.Name,
                p.Group?.Name ?? "—",
                p.BrandName ?? p.BrandCode ?? "—",
                p.Uom,
                FmtMoney(p.CostPrice),
                FmtMoney(p.SalePrice),
                p.ApprovalStatus,
                p.Status == ProductStatus.Active ? "Hoạt động" : "Ngừng"
            }).ToList(),
            rightAlignCols: new HashSet<int> { 5, 6 });

        if (bomRows.Count > 0)
        {
            ctx.DrawSectionTitle($"2. Bảng Thông số kỹ thuật & Định mức BOM ({bomRows.Count} dòng)");
            ctx.DrawTable(
                ["Mã SKU", "Sản phẩm", "Loại", "Thuộc tính / Thành phần", "Giá trị / Định mức"],
                [90, 180, 72, 160, 270],
                bomRows.Select(item => new[] { item.Code, item.Name, item.Kind, item.Key, item.Val }).ToList());
        }

        ctx.DrawFooters("Hệ thống Quản trị Danh mục Sản phẩm MiniPIM");
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    public async Task<byte[]?> ExportProductSpecPdfAsync(int productId)
    {
        PimUnicodeFontResolver.EnsureRegistered();
        var p = await db.Products
            .Include(x => x.Group)
            .Include(x => x.Attributes)
            .Include(x => x.Bom)
            .Include(x => x.Units)
            .FirstOrDefaultAsync(x => x.Id == productId);

        if (p == null) return null;

        var orgName = await ResolveOrgNameAsync();
        var specPrices = await db.SpecPrices
            .Where(s => s.SpecCode == p.Code)
            .OrderBy(s => s.UnitCode)
            .AsNoTracking().ToListAsync();

        using var doc = new PdfDocument();
        var ctx = new PdfLayoutHelper(
            doc,
            PageOrientation.Portrait,
            "PHIẾU THÔNG SỐ SẢN PHẨM & ĐỊNH MỨC BOM",
            $"{p.Code} — {p.Name}  |  Đơn vị: {orgName}  |  Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}");

        ctx.DrawSectionTitle("I. Thông tin định danh & Thương mại");
        ctx.DrawKvGrid(new (string K1, string V1, string K2, string V2)[]
        {
            ("Mã SKU hệ thống", p.Code, "Mã người dùng", p.ProductCodeUser ?? p.Code),
            ("Loại / Cấp SP", $"{p.ProductType} / {p.ProductLevelSys}", "Nhóm hàng", p.Group?.Name ?? "—"),
            ("Nhãn hiệu", p.BrandName ?? p.BrandCode ?? "—", "ĐVT cơ bản", p.Uom),
            ("Barcode / GTIN", p.Barcode ?? p.Gtin ?? "—", "Thuế VAT", p.VatRateCode ?? "VAT10"),
            ("Giá nhập / vốn", FmtMoney(p.CostPrice), "Giá bán niêm yết", FmtMoney(p.SalePrice)),
            ("Phê duyệt", p.ApprovalStatus, "Trạng thái", p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng"),
            ("Tồn Min/Eff/Max", $"{p.QtyMinSt:0.##} / {p.QtyEffSt:0.##} / {p.QtyMaxSt:0.##}", "Logistics (g / cm)", $"{p.WeightGram:0.#}g · {p.LengthCm:0.#}×{p.WidthCm:0.#}×{p.HeightCm:0.#}"),
            ("Xuất xứ", p.ProductOrigin ?? "—", "Tiêu chuẩn", p.ProductStd ?? "—"),
            ("Quy cách đóng gói", p.ProductQuyCach ?? "—", "Hạn sử dụng", p.ProductExpiry ?? "—")
        });

        if (!string.IsNullOrWhiteSpace(p.Description) || !string.IsNullOrWhiteSpace(p.ProductIntro))
        {
            ctx.DrawNoteBox("Mô tả & Giới thiệu kỹ thuật", p.ProductIntro ?? p.Description ?? "");
        }

        ctx.DrawSectionTitle($"II. Thuộc tính thông số kỹ thuật ({p.Attributes.Count})");
        if (p.Attributes.Count == 0)
        {
            ctx.DrawMutedLine("Chưa khai báo thuộc tính kỹ thuật.");
        }
        else
        {
            ctx.DrawTable(
                ["#", "Tên thông số", "Giá trị"],
                [35, 180, 315],
                p.Attributes.Select((a, idx) => new[] { (idx + 1).ToString(), a.Name, a.Value ?? "—" }).ToList());
        }

        ctx.DrawSectionTitle($"III. Định mức nguyên vật liệu BOM ({p.Bom.Count})");
        if (p.Bom.Count == 0)
        {
            ctx.DrawMutedLine("Sản phẩm chưa có định mức BOM.");
        }
        else
        {
            decimal totalBomCost = 0;
            var rows = new List<string[]>();
            foreach (var b in p.Bom)
            {
                var effQty = b.Quantity * (1 + b.ScrapPct / 100m);
                var lineCost = effQty * b.UpBuy;
                totalBomCost += lineCost;
                rows.Add([b.ComponentCode, b.ComponentName, b.Quantity.ToString("0.###"), b.Uom, FmtMoney(b.UpBuy), FmtMoney(lineCost)]);
            }
            rows.Add(["", "Tổng giá vốn BOM ước tính", "", "", "", FmtMoney(totalBomCost)]);
            ctx.DrawTable(
                ["Mã TP", "Tên thành phần", "Định mức", "ĐVT", "Đơn giá nhập", "Thành tiền"],
                [85, 175, 55, 45, 85, 85],
                rows,
                rightAlignCols: new HashSet<int> { 2, 4, 5 });
        }

        if (p.Units.Count > 0 || specPrices.Count > 0)
        {
            ctx.DrawSectionTitle("IV. Đơn vị quy đổi & Bảng giá quy cách");
            if (p.Units.Count > 0)
            {
                ctx.DrawTable(
                    ["ĐVT quy đổi", "Hệ số", "Giá mua", "Giá bán"],
                    [200, 90, 120, 120],
                    p.Units.Select(u => new[] { u.UnitCode, u.ValConvert.ToString("0.####"), FmtMoney(u.UpBuy), FmtMoney(u.UpSell) }).ToList(),
                    rightAlignCols: new HashSet<int> { 1, 2, 3 });
            }
            if (specPrices.Count > 0)
            {
                ctx.DrawTable(
                    ["ĐVT", "Khu vực", "Nhóm KH", "Giá vốn", "Giá bán", "Hiệu lực"],
                    [65, 75, 80, 85, 85, 140],
                    specPrices.Select(s => new[] { s.UnitCode, s.AreaCode ?? "ALL", s.CustomerGrpCode ?? "ALL", FmtMoney(s.BuyPrice), FmtMoney(s.SellPrice), $"{s.EffectDTimeStart ?? "—"} → {s.EffectDTimeEnd ?? "—"}" }).ToList(),
                    rightAlignCols: new HashSet<int> { 3, 4 });
            }
        }

        ctx.DrawFooters("Phiếu thông số kỹ thuật chuẩn — MiniPIM");
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    public async Task<(byte[] Bytes, string FileName)?> ExportMasterExcelAsync(string entity)
    {
        var req = await BuildMasterExportRequestAsync(entity);
        if (req == null) return null;
        return (ExportTableExcel(req), $"{req.FileName}.xlsx");
    }

    public async Task<(byte[] Bytes, string FileName)?> ExportMasterPdfAsync(string entity)
    {
        var req = await BuildMasterExportRequestAsync(entity);
        if (req == null) return null;
        return (ExportTablePdf(req), $"{req.FileName}.pdf");
    }

    private async Task<TableExportRequest?> BuildMasterExportRequestAsync(string entity)
    {
        var norm = (entity ?? "").Trim().ToLowerInvariant();
        var stamp = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        switch (norm)
        {
            case "mst_customer":
            case "customers":
            {
                var rows = await db.Customers.AsNoTracking().OrderBy(c => c.CustomerCode).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC KHÁCH HÀNG (Mst_Customer)",
                    $"Tổng số: {rows.Count} khách hàng  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_Customer-{stamp}",
                    ["Mã KH", "Tên khách hàng", "Loại", "SĐT", "Email", "Địa chỉ", "MST", "Loại giấy tờ", "Số giấy tờ", "Nhóm KH", "Nguồn KH", "Khu vực", "Tỉnh/TP", "Quận/Huyện", "Phường/Xã", "Trạng thái"],
                    rows.Select(c => new List<object?>
                    {
                        c.CustomerCode, c.CustomerName, c.CustomerType,
                        c.CustomerMobilePhone ?? c.CustomerPhoneNo ?? "",
                        c.CustomerEmail ?? c.ContactEmail ?? "",
                        c.CustomerAddress ?? "", c.TaxCode ?? c.Mst ?? "",
                        c.GovIdType ?? "", c.GovIdCardNo ?? "",
                        c.CustomerGrpCode ?? "", c.CustomerSourceCode ?? "",
                        c.AreaCode ?? "", c.ProvinceCode ?? "", c.DistrictCode ?? "", c.WardCode ?? "",
                        c.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [14, 28, 10, 14, 22, 26, 14, 10, 14, 14, 14, 12, 10, 12, 14, 12]);
            }
            case "mst_product":
            case "products":
            {
                var rows = await db.Products.AsNoTracking().Include(p => p.Group).OrderBy(p => p.Code).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC HÀNG HÓA & BOM (Mst_Product)",
                    $"Tổng số: {rows.Count} SKU  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_Product-{stamp}",
                    ["Mã SKU", "Mã hiển thị", "Tên hàng hóa", "Loại", "Nhóm hàng", "Nhãn hiệu", "ĐVT", "Giá nhập", "Giá bán", "VAT", "Trạng thái"],
                    rows.Select(p => new List<object?>
                    {
                        p.Code, p.ProductCodeUser ?? p.Code, p.Name, p.ProductType,
                        p.Group?.Name ?? "", p.BrandName ?? p.BrandCode ?? "", p.Uom,
                        p.CostPrice, p.SalePrice, p.VatRateCode ?? "VAT10",
                        p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng"
                    }).ToList(),
                    [16, 16, 30, 11, 18, 16, 10, 14, 14, 10, 15]);
            }
            case "mst_area":
            case "areas":
            {
                var rows = await db.MstAreas.AsNoTracking().OrderBy(a => a.AreaLevel).ThenBy(a => a.AreaCode).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC KHU VỰC / ĐỊA BÀN (Mst_Area)",
                    $"Tổng số: {rows.Count} khu vực  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_Area-{stamp}",
                    ["Mã khu vực", "Tên khu vực", "Khu vực cha", "Cấp", "Mô tả", "Trạng thái"],
                    rows.Select(a => new List<object?>
                    {
                        a.AreaCode, a.AreaName, string.IsNullOrWhiteSpace(a.AreaCodeParent) ? "Cấp gốc" : a.AreaCodeParent,
                        a.AreaLevel, a.AreaDesc ?? "", a.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [16, 28, 16, 8, 30, 14]);
            }
            case "mst_customergroup":
            case "customer-groups":
            {
                var rows = await db.CustomerGroups.AsNoTracking().OrderBy(g => g.CustomerGrpCode).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC NHÓM KHÁCH HÀNG (Mst_CustomerGroup)",
                    $"Tổng số: {rows.Count} nhóm  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_CustomerGroup-{stamp}",
                    ["Mã nhóm KH", "Tên nhóm KH", "Nhóm cha", "Cấp", "Mô tả", "Trạng thái"],
                    rows.Select(g => new List<object?>
                    {
                        g.CustomerGrpCode, g.CustomerGrpName, g.CustomerGrpCodeParent ?? "ALL",
                        g.CustomerGrpLevel, g.CustomerGrpDesc ?? "", g.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [18, 28, 14, 8, 30, 14]);
            }
            case "mst_customersource":
            case "customer-sources":
            {
                var rows = await db.CustomerSources.AsNoTracking().OrderBy(s => s.CustomerSourceCode).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC NGUỒN KHÁCH HÀNG (Mst_CustomerSource)",
                    $"Tổng số: {rows.Count} nguồn  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_CustomerSource-{stamp}",
                    ["Mã nguồn KH", "Tên nguồn KH", "Nguồn cha", "Cấp", "Mô tả", "Trạng thái"],
                    rows.Select(s => new List<object?>
                    {
                        s.CustomerSourceCode, s.CustomerSourceName, s.CustomerSourceCodeParent ?? "ALL",
                        s.CustomerSourceLevel, s.CustomerSourceDesc ?? "", s.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [18, 28, 14, 8, 30, 14]);
            }
            case "mst_province":
            case "provinces":
            {
                var rows = await db.MstProvinces.AsNoTracking().OrderBy(p => p.ProvinceCode).ToListAsync();
                var distCounts = await db.MstDistricts.GroupBy(d => d.ProvinceCode).ToDictionaryAsync(g => g.Key, g => g.Count());
                return new TableExportRequest(
                    "DANH MỤC TỈNH / THÀNH PHỐ (Mst_Province)",
                    $"Tổng số: {rows.Count} tỉnh/thành  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_Province-{stamp}",
                    ["Mã Tỉnh/TP", "Tên Tỉnh/Thành phố", "Số Quận/Huyện", "Trạng thái"],
                    rows.Select(p => new List<object?>
                    {
                        p.ProvinceCode, p.ProvinceName, distCounts.GetValueOrDefault(p.ProvinceCode, 0),
                        p.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [16, 32, 16, 14]);
            }
            case "mst_district":
            case "districts":
            {
                var rows = await db.MstDistricts.AsNoTracking().OrderBy(d => d.ProvinceCode).ThenBy(d => d.DistrictCode).ToListAsync();
                var wardCounts = await db.MstWards.GroupBy(w => w.DistrictCode).ToDictionaryAsync(g => g.Key, g => g.Count());
                return new TableExportRequest(
                    "DANH MỤC QUẬN / HUYỆN (Mst_District)",
                    $"Tổng số: {rows.Count} quận/huyện  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_District-{stamp}",
                    ["Mã Quận/Huyện", "Mã Tỉnh/TP", "Tên Quận/Huyện", "Số Phường/Xã", "Trạng thái"],
                    rows.Select(d => new List<object?>
                    {
                        d.DistrictCode, d.ProvinceCode, d.DistrictName, wardCounts.GetValueOrDefault(d.DistrictCode, 0),
                        d.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [18, 14, 30, 14, 14]);
            }
            case "mst_ward":
            case "wards":
            {
                var rows = await db.MstWards.AsNoTracking().OrderBy(w => w.ProvinceCode).ThenBy(w => w.DistrictCode).ThenBy(w => w.WardCode).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC PHƯỜNG / XÃ (Mst_Ward)",
                    $"Tổng số: {rows.Count} phường/xã  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_Ward-{stamp}",
                    ["Mã Phường/Xã", "Mã Tỉnh/TP", "Mã Quận/Huyện", "Tên Phường/Xã", "Trạng thái"],
                    rows.Select(w => new List<object?>
                    {
                        w.WardCode, w.ProvinceCode, w.DistrictCode, w.WardName,
                        w.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [18, 14, 16, 30, 14]);
            }
            case "mst_govidtype":
            case "gov-id-types":
            {
                var rows = await db.MstGovIdTypes.AsNoTracking().OrderBy(g => g.GovIdType).ToListAsync();
                return new TableExportRequest(
                    "DANH MỤC LOẠI GIẤY TỜ (Mst_GovIDType)",
                    $"Tổng số: {rows.Count} loại giấy tờ  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-Mst_GovIDType-{stamp}",
                    ["Mã loại giấy tờ", "Tên loại giấy tờ", "Ghi chú", "Trạng thái"],
                    rows.Select(g => new List<object?>
                    {
                        g.GovIdType, g.GovIdTypeName, g.Remark ?? "",
                        g.FlagActive == "1" ? "Hoạt động" : "Ngừng"
                    }).ToList(),
                    [18, 28, 34, 14]);
            }
            case "ord_orderpo":
            case "order-pos":
            {
                var rows = await db.OrderPos.AsNoTracking().OrderByDescending(o => o.Id).ToListAsync();
                return new TableExportRequest(
                    "DANH SÁCH ĐƠN ĐẶT HÀNG ĐẠI LÝ (Ord_Ord_OrderPO)",
                    $"Tổng số: {rows.Count} đơn PO  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}",
                    $"MiniPIM-OrderPO-{stamp}",
                    ["Số PO", "Ngày lập", "Khu vực", "Đại lý", "Trạng thái", "Tổng tiền", "Chiết khấu", "Thuế VAT", "Sau CK", "Đã trả", "Còn lại"],
                    rows.Select(o => new List<object?>
                    {
                        o.OrderPoNo, o.OrderDate ?? "", o.AreaName ?? o.AreaCode ?? "", o.DealerSubName ?? o.DealerCode ?? "",
                        o.OrdStatus, o.TotalValOrdActual, o.TotalValDiscountActual, o.TotalVatAmount,
                        o.TotalPriceAfterDiscount, o.TotalValPaid, o.TotalValRemain
                    }).ToList(),
                    [16, 12, 18, 26, 12, 14, 13, 13, 14, 14, 14]);
            }
            default:
                return null;
        }
    }

    public byte[] ExportTableExcel(TableExportRequest req)
    {
        var headers = req.Headers ?? new List<string>();
        var rows = req.Rows ?? new List<List<object?>>();
        var sheetName = SanitizeSheetName(string.IsNullOrWhiteSpace(req.Title) ? "DuLieu" : req.Title);

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName);

        var widths = new double[headers.Count];
        for (int c = 0; c < headers.Count; c++)
        {
            widths[c] = req.ColumnWidths != null && c < req.ColumnWidths.Count && req.ColumnWidths[c] > 0
                ? req.ColumnWidths[c]
                : Math.Clamp((headers[c]?.Length ?? 10) + 8, 14, 40);
        }

        WriteHeader(ws, headers.ToArray(), widths);
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            int excelRow = r + 2;
            for (int c = 0; c < headers.Count; c++)
            {
                var raw = c < row.Count ? row[c] : null;
                SetCellValue(ws.Cell(excelRow, c + 1), raw);
            }
            StyleDataRow(ws, excelRow, headers.Count, r % 2 == 1);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportTablePdf(TableExportRequest req)
    {
        PimUnicodeFontResolver.EnsureRegistered();
        var headers = req.Headers ?? new List<string>();
        var rows = req.Rows ?? new List<List<object?>>();
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIPIM" : req.Title.Trim();
        var subtitle = string.IsNullOrWhiteSpace(req.Subtitle)
            ? $"Tổng số dòng: {rows.Count}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}"
            : req.Subtitle.Trim();

        var landscape = headers.Count > 6;
        using var doc = new PdfDocument();
        var ctx = new PdfLayoutHelper(doc, landscape ? PageOrientation.Landscape : PageOrientation.Portrait, title, subtitle);

        var totalW = ctx.ContentWidth;
        var rawWeights = new double[headers.Count];
        double weightSum = 0;
        for (int i = 0; i < headers.Count; i++)
        {
            var w = req.ColumnWidths != null && i < req.ColumnWidths.Count && req.ColumnWidths[i] > 0
                ? req.ColumnWidths[i]
                : Math.Max(12, (headers[i]?.Length ?? 8) + 4);
            rawWeights[i] = w;
            weightSum += w;
        }
        var colWidths = rawWeights.Select(w => totalW * (w / Math.Max(1, weightSum))).ToArray();
        var strRows = rows.Select(r =>
        {
            var arr = new string[headers.Count];
            for (int c = 0; c < headers.Count; c++)
                arr[c] = Stringify(c < r.Count ? r[c] : null);
            return arr;
        }).ToList();

        ctx.DrawTable(headers.ToArray(), colWidths, strRows);
        ctx.DrawFooters("Hệ thống Quản trị Danh mục Sản phẩm MiniPIM");

        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }

    private sealed class PdfLayoutHelper
    {
        private readonly PdfDocument _doc;
        private readonly PageOrientation _orientation;
        private readonly string _title;
        private readonly string _subtitle;
        private readonly double _margin = 26;
        private readonly double _footerSpace = 24;
        private PdfPage _page = null!;
        private XGraphics _gfx = null!;
        private double _y;

        private readonly XFont _titleFont = new(FontFamilyName, 13, XFontStyle.Bold);
        private readonly XFont _subFont = new(FontFamilyName, 8, XFontStyle.Regular);
        private readonly XFont _secFont = new(FontFamilyName, 10, XFontStyle.Bold);
        private readonly XFont _thFont = new(FontFamilyName, 7.8, XFontStyle.Bold);
        private readonly XFont _cellFont = new(FontFamilyName, 7.6, XFontStyle.Regular);
        private readonly XFont _boldCellFont = new(FontFamilyName, 7.6, XFontStyle.Bold);
        private readonly XFont _footFont = new(FontFamilyName, 7.5, XFontStyle.Regular);

        private readonly XBrush _brandBrush = new XSolidBrush(BrandColor);
        private readonly XBrush _textBrush = new XSolidBrush(DarkText);
        private readonly XBrush _mutedBrush = new XSolidBrush(MutedText);
        private readonly XBrush _zebraBrush = new XSolidBrush(ZebraBg);
        private readonly XBrush _softBrush = new XSolidBrush(HeaderSoftBg);
        private readonly XPen _brandPen = new(BrandColor, 1.2);
        private readonly XPen _borderPen = new(BorderLight, 0.5);

        public double ContentWidth { get; private set; }
        private double MaxY => _page.Height.Point - _margin - _footerSpace;

        public PdfLayoutHelper(PdfDocument doc, PageOrientation orientation, string title, string subtitle)
        {
            _doc = doc;
            _orientation = orientation;
            _title = title;
            _subtitle = subtitle;
            StartNewPage();
        }

        private void StartNewPage()
        {
            _gfx?.Dispose();
            _page = _doc.AddPage();
            _page.Size = PageSize.A4;
            _page.Orientation = _orientation;
            _gfx = XGraphics.FromPdfPage(_page);
            ContentWidth = _page.Width.Point - 2 * _margin;

            _y = _margin;
            _gfx.DrawString(_title, _titleFont, _brandBrush, new XRect(_margin, _y, ContentWidth, 18), XStringFormats.TopLeft);
            _y += 17;
            _gfx.DrawString(TrimToWidth(_subtitle, _subFont, ContentWidth), _subFont, _mutedBrush, new XRect(_margin, _y, ContentWidth, 12), XStringFormats.TopLeft);
            _y += 14;
            _gfx.DrawLine(_brandPen, _margin, _y, _margin + ContentWidth, _y);
            _y += 10;
        }

        private void EnsureSpace(double needed)
        {
            if (_y + needed > MaxY) StartNewPage();
        }

        public void DrawSectionTitle(string text)
        {
            EnsureSpace(24);
            _y += 4;
            _gfx.DrawString(text, _secFont, _brandBrush, new XRect(_margin, _y, ContentWidth, 14), XStringFormats.TopLeft);
            _y += 16;
        }

        public void DrawMutedLine(string text)
        {
            EnsureSpace(16);
            _gfx.DrawString(text, _subFont, _mutedBrush, new XRect(_margin, _y, ContentWidth, 14), XStringFormats.TopLeft);
            _y += 16;
        }

        public void DrawNoteBox(string heading, string body)
        {
            var lines = WrapText(body, _cellFont, ContentWidth - 16).Take(6).ToList();
            var boxH = 18 + lines.Count * 11 + 6;
            EnsureSpace(boxH + 6);
            _gfx.DrawRectangle(_softBrush, _margin, _y, ContentWidth, boxH);
            _gfx.DrawRectangle(_borderPen, _margin, _y, ContentWidth, boxH);
            _gfx.DrawString(heading, _boldCellFont, _brandBrush, new XRect(_margin + 8, _y + 5, ContentWidth - 16, 12), XStringFormats.TopLeft);
            double ly = _y + 19;
            foreach (var ln in lines)
            {
                _gfx.DrawString(ln, _cellFont, _textBrush, new XRect(_margin + 8, ly, ContentWidth - 16, 11), XStringFormats.TopLeft);
                ly += 11;
            }
            _y += boxH + 8;
        }

        public void DrawKvGrid((string K1, string V1, string K2, string V2)[] pairs)
        {
            double kW = 105;
            double vW = (ContentWidth - 2 * kW) / 2.0;
            double rowH = 17;
            foreach (var (k1, v1, k2, v2) in pairs)
            {
                EnsureSpace(rowH);
                double x = _margin;
                DrawKvCell(x, _y, kW, rowH, k1, true); x += kW;
                DrawKvCell(x, _y, vW, rowH, v1, false); x += vW;
                DrawKvCell(x, _y, kW, rowH, k2, true); x += kW;
                DrawKvCell(x, _y, vW, rowH, v2, false);
                _y += rowH;
            }
            _y += 8;
        }

        private void DrawKvCell(double x, double y, double w, double h, string text, bool isKey)
        {
            if (isKey) _gfx.DrawRectangle(_softBrush, x, y, w, h);
            _gfx.DrawRectangle(_borderPen, x, y, w, h);
            var font = isKey ? _boldCellFont : _cellFont;
            var str = TrimToWidth(text, font, w - 8);
            _gfx.DrawString(str, font, _textBrush, new XRect(x + 4, y + 3.5, w - 8, h - 4), XStringFormats.TopLeft);
        }

        public void DrawTable(string[] headers, double[] colWidths, List<string[]> rows, HashSet<int>? rightAlignCols = null)
        {
            if (headers.Length == 0) return;
            double sum = colWidths.Sum();
            var widths = sum > 0
                ? colWidths.Select(w => ContentWidth * (w / sum)).ToArray()
                : Enumerable.Repeat(ContentWidth / headers.Length, headers.Length).ToArray();

            double headerH = 20;
            void DrawTableHeader()
            {
                double x = _margin;
                _gfx.DrawRectangle(_brandBrush, _margin, _y, ContentWidth, headerH);
                for (int c = 0; c < headers.Length; c++)
                {
                    var cw = widths[c];
                    var s = TrimToWidth(headers[c], _thFont, cw - 6);
                    var fmt = rightAlignCols != null && rightAlignCols.Contains(c) ? XStringFormats.TopRight : XStringFormats.TopLeft;
                    _gfx.DrawString(s, _thFont, XBrushes.White, new XRect(x + 3, _y + 5, cw - 6, headerH - 6), fmt);
                    x += cw;
                }
                _y += headerH;
            }

            EnsureSpace(headerH + 18);
            DrawTableHeader();

            for (int r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var wrappedCols = new List<string>[headers.Length];
                int maxLines = 1;
                for (int c = 0; c < headers.Length; c++)
                {
                    var txt = c < row.Length ? (row[c] ?? "") : "";
                    var lines = WrapText(txt, _cellFont, Math.Max(14, widths[c] - 6)).Take(3).ToList();
                    if (lines.Count == 0) lines.Add("");
                    wrappedCols[c] = lines;
                    if (lines.Count > maxLines) maxLines = lines.Count;
                }
                double rowH = Math.Max(16, maxLines * 10.5 + 6);
                if (_y + rowH > MaxY)
                {
                    StartNewPage();
                    DrawTableHeader();
                }

                if (r % 2 == 1)
                    _gfx.DrawRectangle(_zebraBrush, _margin, _y, ContentWidth, rowH);

                double x = _margin;
                for (int c = 0; c < headers.Length; c++)
                {
                    var cw = widths[c];
                    var fmt = rightAlignCols != null && rightAlignCols.Contains(c) ? XStringFormats.TopRight : XStringFormats.TopLeft;
                    double ly = _y + 3.5;
                    foreach (var line in wrappedCols[c])
                    {
                        _gfx.DrawString(line, _cellFont, _textBrush, new XRect(x + 3, ly, cw - 6, 11), fmt);
                        ly += 10.5;
                    }
                    x += cw;
                }
                _gfx.DrawLine(_borderPen, _margin, _y + rowH, _margin + ContentWidth, _y + rowH);
                _y += rowH;
            }
            _y += 10;
        }

        public void DrawFooters(string footerLeft)
        {
            _gfx?.Dispose();
            int total = _doc.PageCount;
            for (int i = 0; i < total; i++)
            {
                var pg = _doc.Pages[i];
                using var g = XGraphics.FromPdfPage(pg, XGraphicsPdfPageOptions.Append);
                double fy = pg.Height.Point - _margin + 2;
                double w = pg.Width.Point - 2 * _margin;
                g.DrawString(footerLeft, _footFont, _mutedBrush, new XRect(_margin, fy, w * 0.7, 12), XStringFormats.TopLeft);
                g.DrawString($"Trang {i + 1} / {total}", _footFont, _mutedBrush, new XRect(_margin, fy, w, 12), XStringFormats.TopRight);
            }
        }

        private string TrimToWidth(string text, XFont font, double maxW)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (_gfx.MeasureString(text, font).Width <= maxW) return text;
            var s = text;
            while (s.Length > 1 && _gfx.MeasureString(s + "…", font).Width > maxW)
                s = s[..^1];
            return s + "…";
        }

        private List<string> WrapText(string text, XFont font, double maxW)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) { result.Add(""); return result; }
            foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (_gfx.MeasureString(rawLine, font).Width <= maxW)
                {
                    result.Add(rawLine);
                    continue;
                }
                var words = rawLine.Split(' ');
                var cur = "";
                foreach (var word in words)
                {
                    var cand = string.IsNullOrEmpty(cur) ? word : cur + " " + word;
                    if (_gfx.MeasureString(cand, font).Width <= maxW)
                    {
                        cur = cand;
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(cur)) result.Add(cur);
                        cur = _gfx.MeasureString(word, font).Width <= maxW ? word : TrimToWidth(word, font, maxW);
                    }
                }
                if (!string.IsNullOrEmpty(cur)) result.Add(cur);
            }
            return result;
        }
    }

    private async Task<string> ResolveOrgNameAsync()
    {
        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        return org?.Name ?? "Hệ thống Quản trị Sản phẩm VinaCore";
    }

    private static void WriteHeader(IXLWorksheet ws, string[] headers, double[] widths)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Column(i + 1).Width = i < widths.Length ? widths[i] : 18;
        }
        var range = ws.Range(1, 1, 1, headers.Length);
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F766E");
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        ws.Row(1).Height = 24;
        ws.SheetView.FreezeRows(1);
    }

    private static void StyleDataRow(IXLWorksheet ws, int rowIdx, int colCount, bool striped)
    {
        var r = ws.Range(rowIdx, 1, rowIdx, colCount);
        if (striped) r.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        r.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        r.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");
        r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static string FmtMoney(decimal v) => string.Format(CultureInfo.InvariantCulture, "{0:N0} ₫", v);

    private static string SanitizeSheetName(string name)
    {
        foreach (var ch in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(ch, '_');
        return name.Length > 31 ? name[..31] : name;
    }

    private static void SetCellValue(IXLCell cell, object? raw)
    {
        if (raw is null) { cell.Value = ""; return; }
        if (raw is JsonElement je)
        {
            switch (je.ValueKind)
            {
                case JsonValueKind.Number when je.TryGetDecimal(out var dec):
                    cell.Value = dec;
                    return;
                case JsonValueKind.True:
                    cell.Value = true;
                    return;
                case JsonValueKind.False:
                    cell.Value = false;
                    return;
                case JsonValueKind.Null:
                case JsonValueKind.Undefined:
                    cell.Value = "";
                    return;
                default:
                    cell.Value = je.ToString();
                    return;
            }
        }
        switch (raw)
        {
            case decimal d: cell.Value = d; break;
            case double dbl: cell.Value = dbl; break;
            case int i: cell.Value = i; break;
            case long l: cell.Value = l; break;
            case bool b: cell.Value = b; break;
            default: cell.Value = raw.ToString() ?? ""; break;
        }
    }

    private static string Stringify(object? raw)
    {
        if (raw is null) return "";
        if (raw is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                JsonValueKind.True => "Có",
                JsonValueKind.False => "Không",
                _ => je.ToString()
            };
        }
        return raw.ToString() ?? "";
    }
}
