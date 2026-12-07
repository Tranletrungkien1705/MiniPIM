using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public class ExportTests
{
    private static (AppDbContext db, PimExportService svc, ExportController ctrl, SqliteConnection conn) CreateHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        db.Database.EnsureCreated();

        db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Test PIM Org", ApiKey = "test-pim" });
        var grp = new ProductGroup { OrgId = TenantContext.DefaultOrgId, Code = "OIL", Name = "Dầu nhớt" };
        db.Groups.Add(grp);
        db.SaveChanges();

        var prod = new Product
        {
            OrgId = TenantContext.DefaultOrgId,
            Code = "SKU-001",
            ProductCodeUser = "SKU-001",
            Name = "Dầu động cơ tổng hợp 5W-30",
            GroupId = grp.Id,
            BrandCode = "CASTROL",
            BrandName = "Castrol",
            Uom = "can 4L",
            CostPrice = 450000,
            SalePrice = 620000,
            Status = ProductStatus.Active,
            Attributes = new List<ProductAttribute>
            {
                new() { OrgId = TenantContext.DefaultOrgId, Name = "Độ nhớt", Value = "5W-30" },
                new() { OrgId = TenantContext.DefaultOrgId, Name = "Chuẩn API", Value = "SP/GF-6" }
            },
            Bom = new List<BomLine>
            {
                new() { OrgId = TenantContext.DefaultOrgId, ComponentCode = "BASE-OIL", ComponentName = "Dầu gốc tổng hợp", Quantity = 3.8m, Uom = "lít", UpBuy = 95000, UpSell = 120000 }
            }
        };
        db.Products.Add(prod);
        db.OrderPos.Add(new OrderPo
        {
            OrgId = TenantContext.DefaultOrgId,
            OrderPoNo = "PO-2026-001",
            OrderDate = "2026-12-01",
            DealerCode = "DL01",
            DealerSubName = "Đại lý Hà Nội",
            TotalValOrdActual = 6200000,
            TotalPriceAfterDiscount = 6000000,
            TotalValPaid = 3000000,
            TotalValRemain = 3000000,
            OrdStatus = "APPROVE"
        });
        db.SaveChanges();

        var svc = new PimExportService(db, tenant);
        var ctrl = new ExportController(svc);
        return (db, svc, ctrl, conn);
    }

    private static void AssertValidPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100);
        Assert.Equal((byte)'%', bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'D', bytes[2]);
        Assert.Equal((byte)'F', bytes[3]);
        Assert.Equal((byte)'-', bytes[4]);
    }

    private static XLWorkbook AssertValidXlsx(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 100);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
        Assert.Equal(0x03, bytes[2]);
        Assert.Equal(0x04, bytes[3]);
        return new XLWorkbook(new MemoryStream(bytes));
    }

    [Fact]
    public async Task ExportPimExcel_ReturnsValidWorkbookWithAllSheets()
    {
        var (_, svc, _, conn) = CreateHarness();
        using (conn)
        {
            var bytes = await svc.ExportPimExcelAsync();
            using var wb = AssertValidXlsx(bytes);
            Assert.Equal(4, wb.Worksheets.Count);
            Assert.Equal("SKU-001", wb.Worksheet(1).Cell(2, 1).GetString());
        }
    }

    [Fact]
    public async Task ExportPimPdf_ReturnsValidPdf()
    {
        var (_, svc, _, conn) = CreateHarness();
        using (conn)
        {
            var bytes = await svc.ExportPimPdfAsync();
            AssertValidPdf(bytes);
        }
    }

    [Fact]
    public async Task ExportProductSpecPdf_ReturnsValidPdf_And404WhenMissing()
    {
        var (db, _, ctrl, conn) = CreateHarness();
        using (conn)
        {
            var id = db.Products.First().Id;
            var okRes = await ctrl.ExportProductSpecPdf(id);
            var file = Assert.IsType<FileContentResult>(okRes);
            AssertValidPdf(file.FileContents);

            var nfRes = await ctrl.ExportProductSpecPdf(999999);
            Assert.IsType<NotFoundObjectResult>(nfRes);
        }
    }

    [Fact]
    public void ExportUniversalTable_ReturnsValidXlsxAndPdf()
    {
        var (_, _, ctrl, conn) = CreateHarness();
        using (conn)
        {
            var req = new TableExportRequest(
                "Bảng test",
                "Mô tả",
                "test-export",
                new List<string> { "Mã", "Tên", "Số lượng" },
                new List<List<object?>> { new() { "A1", "Sản phẩm A", 5 } },
                null);

            var xlsxRes = Assert.IsType<FileContentResult>(ctrl.ExportTableExcel(req));
            using var wb = AssertValidXlsx(xlsxRes.FileContents);
            Assert.Equal("A1", wb.Worksheet(1).Cell(2, 1).GetString());

            var pdfRes = Assert.IsType<FileContentResult>(ctrl.ExportTablePdf(req));
            AssertValidPdf(pdfRes.FileContents);
        }
    }
}
