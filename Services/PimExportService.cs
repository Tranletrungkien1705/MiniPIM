using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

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

public sealed class PimExportService(AppDbContext db, ITenantContext tenant) : IPimExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";

    static PimExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public async Task<byte[]> ExportPimExcelAsync()
    {
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .ToListAsync();

        var groups = await db.Groups.OrderBy(g => g.Code).ToListAsync();
        var orders = await db.OrderPos.OrderByDescending(o => o.OrderDate).ThenBy(o => o.OrderPoNo).ToListAsync();

        using var wb = new XLWorkbook();

        // Sheet 1: Sản phẩm (SKU)
        var wsProd = wb.Worksheets.Add("SanPham_SKU");
        string[] prodHeaders =
        {
            "Mã SKU", "Mã hiển thị", "Tên hàng hóa", "Loại", "Nhóm hàng",
            "Nhãn hiệu", "ĐVT", "Giá nhập (VNĐ)", "Giá bán (VNĐ)", "VAT",
            "Theo dõi Serial", "Theo dõi Lô", "Trạng thái", "Barcode", "Cập nhật"
        };
        double[] prodWidths = { 16, 16, 34, 12, 22, 18, 10, 16, 16, 10, 14, 12, 16, 18, 18 };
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
            wsProd.Cell(r, 11).Value = p.FlagSerial == "1" ? "Có" : "Không";
            wsProd.Cell(r, 12).Value = p.FlagLot == "1" ? "Có" : "Không";
            wsProd.Cell(r, 13).Value = p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng kinh doanh";
            wsProd.Cell(r, 14).Value = p.Barcode ?? "";
            wsProd.Cell(r, 15).Value = p.UpdatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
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
        string[] bomHeaders = { "Mã SP cha", "Tên SP cha", "Loại mục", "Mã thành phần / Thuộc tính", "Tên / Giá trị", "Số lượng", "ĐVT", "Đơn giá nhập", "Đơn giá bán" };
        double[] bomWidths = { 16, 30, 14, 24, 34, 12, 10, 16, 16 };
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
                wsBom.Cell(bomRow, 7).Value = b.Uom;
                wsBom.Cell(bomRow, 8).Value = b.UpBuy;
                wsBom.Cell(bomRow, 8).Style.NumberFormat.Format = "#,##0";
                wsBom.Cell(bomRow, 9).Value = b.UpSell;
                wsBom.Cell(bomRow, 9).Style.NumberFormat.Format = "#,##0";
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
        var orgName = await ResolveOrgNameAsync();
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .ToListAsync();
        var groupCount = await db.Groups.CountAsync();
        var orderCount = await db.OrderPos.CountAsync();
        var bomRows = products
            .SelectMany(p => p.Attributes.Select(a => new { p.Code, p.Name, Kind = "Thông số", Key = a.Name, Val = a.Value ?? "—" })
                .Concat(p.Bom.Select(b => new { p.Code, p.Name, Kind = "BOM", Key = b.ComponentCode, Val = $"{b.ComponentName} ({b.Quantity:0.###} {b.Uom})" })))
            .ToList();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("DANH MỤC SẢN PHẨM & BẢNG THÔNG SỐ KỸ THUẬT PIM").FontSize(14).Bold().FontColor("#0F766E");
                            c.Item().Text($"Đơn vị: {orgName}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8.5f).FontColor("#475569");
                        });
                        row.ConstantItem(220).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text("MiniPIM Catalog Report").FontSize(9).Bold().FontColor("#0F766E");
                            c.Item().AlignRight().Text($"Tổng SKU: {products.Count}  |  Nhóm: {groupCount}  |  Đơn PO: {orderCount}").FontSize(8).FontColor("#64748B");
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("1. Bảng danh mục hàng hóa (SKU)").FontSize(10).Bold().FontColor("#0F766E");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(78);
                            cols.RelativeColumn(2.4f);
                            cols.RelativeColumn(1.4f);
                            cols.RelativeColumn(1.2f);
                            cols.ConstantColumn(45);
                            cols.ConstantColumn(72);
                            cols.ConstantColumn(72);
                            cols.ConstantColumn(74);
                        });
                        table.Header(h =>
                        {
                            string[] hs = { "Mã SKU", "Tên hàng hóa", "Nhóm hàng", "Nhãn hiệu", "ĐVT", "Giá nhập", "Giá bán", "Trạng thái" };
                            foreach (var t in hs)
                            {
                                h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                            }
                        });
                        for (int i = 0; i < products.Count; i++)
                        {
                            var p = products[i];
                            var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Code).Bold();
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Name);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Group?.Name ?? "—");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.BrandName ?? p.BrandCode ?? "—");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Uom);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(p.CostPrice));
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(p.SalePrice));
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(p.Status == ProductStatus.Active ? "Hoạt động" : "Ngừng");
                        }
                    });

                    if (bomRows.Count > 0)
                    {
                        col.Item().PaddingTop(6).Text($"2. Bảng Thông số kỹ thuật & Định mức BOM ({bomRows.Count} dòng)").FontSize(10).Bold().FontColor("#0F766E");
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(80);
                                cols.RelativeColumn(1.8f);
                                cols.ConstantColumn(65);
                                cols.RelativeColumn(1.4f);
                                cols.RelativeColumn(2.4f);
                            });
                            table.Header(h =>
                            {
                                string[] hs = { "Mã SKU", "Sản phẩm", "Loại", "Thuộc tính / Thành phần", "Giá trị / Định mức" };
                                foreach (var t in hs)
                                {
                                    h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                                }
                            });
                            for (int i = 0; i < bomRows.Count; i++)
                            {
                                var item = bomRows[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(item.Code);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(item.Name);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(item.Kind);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(item.Key);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(item.Val);
                            }
                        });
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Hệ thống Quản trị Danh mục Sản phẩm MiniPIM").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]?> ExportProductSpecPdfAsync(int productId)
    {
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
            .ToListAsync();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("PHIẾU THÔNG SỐ SẢN PHẨM & ĐỊNH MỨC BOM").FontSize(14).Bold().FontColor("#0F766E");
                            c.Item().Text($"{p.Code} — {p.Name}").FontSize(10.5f).Bold().FontColor("#0F172A");
                            c.Item().Text($"Đơn vị: {orgName}  |  Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor("#64748B");
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text("I. Thông tin định danh & Thương mại").FontSize(10).Bold().FontColor("#0F766E");
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(115);
                            cols.RelativeColumn();
                            cols.ConstantColumn(115);
                            cols.RelativeColumn();
                        });
                        AddKvPair(table, "Mã SKU hệ thống", p.Code, "Mã người dùng", p.ProductCodeUser ?? p.Code);
                        AddKvPair(table, "Loại / Cấp SP", $"{p.ProductType} / {p.ProductLevelSys}", "Nhóm hàng", p.Group?.Name ?? "—");
                        AddKvPair(table, "Nhãn hiệu", p.BrandName ?? p.BrandCode ?? "—", "ĐVT cơ bản", p.Uom);
                        AddKvPair(table, "Barcode / GTIN", p.Barcode ?? p.Gtin ?? "—", "Thuế VAT", p.VatRateCode ?? "VAT10");
                        AddKvPair(table, "Giá nhập / vốn", FmtMoney(p.CostPrice), "Giá bán niêm yết", FmtMoney(p.SalePrice));
                        AddKvPair(table, "Tồn Min/Eff/Max", $"{p.QtyMinSt:0.##} / {p.QtyEffSt:0.##} / {p.QtyMaxSt:0.##}", "Trạng thái", p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng");
                        AddKvPair(table, "Xuất xứ", p.ProductOrigin ?? "—", "Tiêu chuẩn", p.ProductStd ?? "—");
                        AddKvPair(table, "Quy cách đóng gói", p.ProductQuyCach ?? "—", "Hạn sử dụng", p.ProductExpiry ?? "—");
                    });

                    if (!string.IsNullOrWhiteSpace(p.Description) || !string.IsNullOrWhiteSpace(p.ProductIntro))
                    {
                        col.Item().Background("#F8FAFC").Border(0.6f).BorderColor("#CBD5E1").Padding(8).Column(c =>
                        {
                            c.Item().Text("Mô tả & Giới thiệu kỹ thuật:").Bold().FontColor("#0F766E");
                            c.Item().Text(p.ProductIntro ?? p.Description ?? "").FontSize(8.5f);
                        });
                    }

                    col.Item().Text($"II. Thuộc tính thông số kỹ thuật ({p.Attributes.Count})").FontSize(10).Bold().FontColor("#0F766E");
                    if (p.Attributes.Count == 0)
                    {
                        col.Item().Text("Chưa khai báo thuộc tính kỹ thuật.").Italic().FontColor("#64748B");
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(32);
                                cols.RelativeColumn(1.4f);
                                cols.RelativeColumn(2.4f);
                            });
                            table.Header(h =>
                            {
                                h.Cell().Background("#0F766E").Padding(5).Text("#").FontColor("#FFFFFF").Bold();
                                h.Cell().Background("#0F766E").Padding(5).Text("Tên thông số").FontColor("#FFFFFF").Bold();
                                h.Cell().Background("#0F766E").Padding(5).Text("Giá trị").FontColor("#FFFFFF").Bold();
                            });
                            for (int i = 0; i < p.Attributes.Count; i++)
                            {
                                var a = p.Attributes[i];
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text((i + 1).ToString());
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(a.Name).Bold();
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(a.Value ?? "—");
                            }
                        });
                    }

                    col.Item().Text($"III. Định mức nguyên vật liệu BOM ({p.Bom.Count})").FontSize(10).Bold().FontColor("#0F766E");
                    if (p.Bom.Count == 0)
                    {
                        col.Item().Text("Sản phẩm chưa có định mức BOM.").Italic().FontColor("#64748B");
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(85);
                                cols.RelativeColumn(2.2f);
                                cols.ConstantColumn(55);
                                cols.ConstantColumn(45);
                                cols.ConstantColumn(75);
                                cols.ConstantColumn(75);
                            });
                            table.Header(h =>
                            {
                                string[] hs = { "Mã TP", "Tên thành phần", "Định mức", "ĐVT", "Đơn giá nhập", "Thành tiền" };
                                foreach (var t in hs)
                                    h.Cell().Background("#0F766E").Padding(5).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                            });
                            decimal totalBomCost = 0;
                            for (int i = 0; i < p.Bom.Count; i++)
                            {
                                var b = p.Bom[i];
                                var lineCost = b.Quantity * b.UpBuy;
                                totalBomCost += lineCost;
                                var bg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(b.ComponentCode);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(b.ComponentName);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(b.Quantity.ToString("0.###"));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(b.Uom);
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(b.UpBuy));
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(lineCost));
                            }
                            table.Cell().ColumnSpan(5).Background("#F1F5F9").Padding(5).AlignRight().Text("Tổng giá vốn BOM ước tính:").Bold();
                            table.Cell().Background("#F1F5F9").Padding(5).AlignRight().Text(FmtMoney(totalBomCost)).Bold().FontColor("#0F766E");
                        });
                    }

                    if (p.Units.Count > 0 || specPrices.Count > 0)
                    {
                        col.Item().Text("IV. Đơn vị quy đổi & Bảng giá quy cách").FontSize(10).Bold().FontColor("#0F766E");
                        if (p.Units.Count > 0)
                        {
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.RelativeColumn();
                                    cols.ConstantColumn(70);
                                    cols.ConstantColumn(85);
                                    cols.ConstantColumn(85);
                                });
                                table.Header(h =>
                                {
                                    foreach (var t in new[] { "ĐVT quy đổi", "Hệ số", "Giá mua", "Giá bán" })
                                        h.Cell().Background("#0F766E").Padding(4).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                                });
                                foreach (var u in p.Units)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(u.UnitCode);
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(u.ValConvert.ToString("0.####"));
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(u.UpBuy));
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(u.UpSell));
                                }
                            });
                        }
                        if (specPrices.Count > 0)
                        {
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.ConstantColumn(60);
                                    cols.ConstantColumn(70);
                                    cols.ConstantColumn(75);
                                    cols.ConstantColumn(80);
                                    cols.ConstantColumn(80);
                                    cols.RelativeColumn();
                                });
                                table.Header(h =>
                                {
                                    foreach (var t in new[] { "ĐVT", "Khu vực", "Nhóm KH", "Giá vốn", "Giá bán", "Hiệu lực" })
                                        h.Cell().Background("#0F766E").Padding(4).Text(t).FontColor("#FFFFFF").Bold().FontSize(8);
                                });
                                foreach (var s in specPrices)
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(s.UnitCode);
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(s.AreaCode ?? "ALL");
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(s.CustomerGrpCode ?? "ALL");
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(s.BuyPrice));
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(FmtMoney(s.SellPrice));
                                    table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{s.EffectDTimeStart ?? "—"} → {s.EffectDTimeEnd ?? "—"}");
                                }
                            });
                        }
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Phiếu thông số kỹ thuật chuẩn — MiniPIM").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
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
                var rows = await db.Customers.OrderBy(c => c.CustomerCode).ToListAsync();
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
                var rows = await db.Products.Include(p => p.Group).OrderBy(p => p.Code).ToListAsync();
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
                var rows = await db.MstAreas.OrderBy(a => a.AreaLevel).ThenBy(a => a.AreaCode).ToListAsync();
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
                var rows = await db.CustomerGroups.OrderBy(g => g.CustomerGrpCode).ToListAsync();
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
                var rows = await db.CustomerSources.OrderBy(s => s.CustomerSourceCode).ToListAsync();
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
                var rows = await db.MstProvinces.OrderBy(p => p.ProvinceCode).ToListAsync();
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
                var rows = await db.MstDistricts.OrderBy(d => d.ProvinceCode).ThenBy(d => d.DistrictCode).ToListAsync();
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
                var rows = await db.MstWards.OrderBy(w => w.ProvinceCode).ThenBy(w => w.DistrictCode).ThenBy(w => w.WardCode).ToListAsync();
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
                var rows = await db.MstGovIdTypes.OrderBy(g => g.GovIdType).ToListAsync();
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
                var rows = await db.OrderPos.OrderByDescending(o => o.Id).ToListAsync();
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
        var headers = req.Headers ?? new List<string>();
        var rows = req.Rows ?? new List<List<object?>>();
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO DỮ LIỆU MINIPIM" : req.Title.Trim();
        var subtitle = string.IsNullOrWhiteSpace(req.Subtitle)
            ? $"Tổng số dòng: {rows.Count}  |  Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}"
            : req.Subtitle.Trim();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(headers.Count > 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Text(title).FontSize(13).Bold().FontColor("#0F766E");
                    col.Item().Text(subtitle).FontSize(8).FontColor("#64748B");
                    col.Item().PaddingTop(5).LineHorizontal(1.2f).LineColor("#0F766E");
                });

                page.Content().PaddingTop(8).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        for (int i = 0; i < headers.Count; i++)
                        {
                            if (req.ColumnWidths != null && i < req.ColumnWidths.Count && req.ColumnWidths[i] > 0)
                                cols.RelativeColumn((float)req.ColumnWidths[i]);
                            else
                                cols.RelativeColumn();
                        }
                    });
                    table.Header(h =>
                    {
                        foreach (var hdr in headers)
                            h.Cell().Background("#0F766E").Padding(5).Text(hdr).FontColor("#FFFFFF").Bold().FontSize(8);
                    });
                    for (int r = 0; r < rows.Count; r++)
                    {
                        var row = rows[r];
                        var bg = r % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        for (int c = 0; c < headers.Count; c++)
                        {
                            var text = Stringify(c < row.Count ? row[c] : null);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(text);
                        }
                    }
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Hệ thống Quản trị Danh mục Sản phẩm MiniPIM").FontSize(7.5f).FontColor("#64748B");
                    r.ConstantItem(120).AlignRight().Text(x =>
                    {
                        x.Span("Trang ").FontSize(7.5f).FontColor("#64748B");
                        x.CurrentPageNumber().FontSize(7.5f).FontColor("#64748B");
                        x.Span(" / ").FontSize(7.5f).FontColor("#64748B");
                        x.TotalPages().FontSize(7.5f).FontColor("#64748B");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    private async Task<string> ResolveOrgNameAsync()
    {
        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        return org?.Name ?? "MiniPIM Demo";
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

    private static void AddKvPair(TableDescriptor table, string k1, string v1, string k2, string v2)
    {
        table.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(k1).Bold().FontSize(8);
        table.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(v1).FontSize(8.5f);
        table.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(k2).Bold().FontSize(8);
        table.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(4).Text(v2).FontSize(8.5f);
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
