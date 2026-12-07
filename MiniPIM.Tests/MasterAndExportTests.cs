using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public class MasterAndExportTests
{
    private static async Task<(AppDbContext db, MastersController masters, ExportController exportCtrl, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        var prodSvc = new ProductService(db);
        var masters = new MastersController(db, prodSvc, new NullCache(), tenant)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var exportSvc = new PimExportService(db, tenant);
        var exportCtrl = new ExportController(exportSvc);
        return (db, masters, exportCtrl, conn);
    }

    private static readonly JsonSerializerOptions RelaxedJsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static JsonElement ToJson(object? val)
    {
        var json = JsonSerializer.Serialize(val, RelaxedJsonOpts);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static JsonElement Body(object obj)
    {
        var json = JsonSerializer.Serialize(obj);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    [Fact]
    public async Task Seeder_Populates_All_Master_And_Ops_Tables()
    {
        var (db, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            Assert.True(await db.Customers.CountAsync() >= 12);
            Assert.True(await db.Products.CountAsync() >= 24);
            Assert.True(await db.MstAreas.CountAsync() >= 8);
            Assert.True(await db.CustomerGroups.CountAsync() >= 6);
            Assert.True(await db.CustomerSources.CountAsync() >= 5);
            Assert.True(await db.MstProvinces.CountAsync() >= 5);
            Assert.True(await db.MstDistricts.CountAsync() >= 8);
            Assert.True(await db.MstWards.CountAsync() >= 8);
            Assert.True(await db.MstGovIdTypes.CountAsync() >= 4);
            Assert.True(await db.OrderPos.CountAsync() >= 10);
        }
    }

    [Fact]
    public async Task Masters_List_Supports_Search_And_Pagination_For_All_Entities()
    {
        var (_, masters, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var entities = new[]
            {
                "mst_customer", "mst_product", "mst_area", "mst_customergroup",
                "mst_customersource", "mst_province", "mst_district", "mst_ward", "mst_govidtype"
            };
            foreach (var ent in entities)
            {
                var res = Assert.IsType<OkObjectResult>(await masters.List(ent, null, null, null, null, null, null, null, null, page: 1, pageSize: 3));
                var el = ToJson(res.Value);
                Assert.True(el.GetProperty("total").GetInt32() >= 4, $"Expected >= 4 rows for {ent}");
                Assert.True(el.GetProperty("items").GetArrayLength() <= 3);
            }

            // Search test on mst_customer
            var custSearch = Assert.IsType<OkObjectResult>(await masters.List("mst_customer", "Thăng Long", null, null, null, null, null, null, null, 1, 10));
            var custJson = ToJson(custSearch.Value);
            Assert.True(custJson.GetProperty("total").GetInt32() >= 1);
            Assert.Contains("KH-DL-001", custJson.ToString());
        }
    }

    [Fact]
    public async Task Masters_Customer_Crud_With_Canonical_Aliases_Works()
    {
        var (_, masters, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var createRes = Assert.IsType<OkObjectResult>(await masters.Create("mst_customer", Body(new
            {
                CustomerCode = "KH-MASTER-01",
                CustomerName = "Công ty Master Test",
                CustomerType = "TOCHUC",
                Phone = "0901234567",
                Email = "master@test.vn",
                Address = "123 Cầu Giấy, Hà Nội",
                TaxCode = "0109998887",
                GovIDType = "DKKD",
                GovIDNo = "0109998887",
                CustomerGroupCode = "VIP",
                CustomerSourceCode = "TRUCTIEP",
                AreaCode = "MB-HN",
                ProvinceCode = "HN",
                DistrictCode = "HN-CG",
                WardCode = "HN-CG-DV",
                FlagActive = "1"
            })));
            var created = ToJson(createRes.Value);
            var id = created.GetProperty("id").GetInt32();
            var cust = created.GetProperty("customer");
            Assert.Equal("0901234567", cust.GetProperty("CustomerMobilePhone").GetString());
            Assert.Equal("master@test.vn", cust.GetProperty("CustomerEmail").GetString());
            Assert.Equal("0109998887", cust.GetProperty("GovIdCardNo").GetString());
            Assert.Equal("VIP", cust.GetProperty("CustomerGrpCode").GetString());

            // Update by CustomerCode
            var updRes = Assert.IsType<OkObjectResult>(await masters.Update("mst_customer", "KH-MASTER-01", Body(new
            {
                CustomerName = "Công ty Master Test Updated",
                Phone = "0907654321"
            })));
            var updCustomer = ToJson(updRes.Value).GetProperty("customer");
            Assert.Equal("Công ty Master Test Updated", updCustomer.GetProperty("CustomerName").GetString());

            // GetOne by code
            var getRes = Assert.IsType<OkObjectResult>(await masters.GetOne("mst_customer", "KH-MASTER-01"));
            Assert.Equal("0907654321", ToJson(getRes.Value).GetProperty("CustomerMobilePhone").GetString());

            // Delete by id
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_customer", id.ToString()));
        }
    }

    [Fact]
    public async Task Masters_Lookup_Crud_Works_EndToEnd()
    {
        var (_, masters, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Area
            Assert.IsType<OkObjectResult>(await masters.Create("mst_area", Body(new { areaCode = "TST-AR", areaName = "Vùng Thử Nghiệm" })));
            Assert.IsType<OkObjectResult>(await masters.Update("mst_area", "TST-AR", Body(new { areaName = "Vùng Thử Nghiệm 2" })));
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_area", "TST-AR"));

            // Province -> District -> Ward
            Assert.IsType<OkObjectResult>(await masters.Create("mst_province", Body(new { provinceCode = "TST-P", provinceName = "Tỉnh Test" })));
            Assert.IsType<OkObjectResult>(await masters.Create("mst_district", Body(new { districtCode = "TST-D", provinceCode = "TST-P", districtName = "Huyện Test" })));
            Assert.IsType<OkObjectResult>(await masters.Create("mst_ward", Body(new { wardCode = "TST-W", provinceCode = "TST-P", districtCode = "TST-D", wardName = "Xã Test" })));
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_ward", "TST-W"));
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_district", "TST-D"));
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_province", "TST-P"));

            // GovIDType
            Assert.IsType<OkObjectResult>(await masters.Create("mst_govidtype", Body(new { govIdType = "PASSPORT", govIdTypeName = "Hộ chiếu mới" })));
            Assert.IsType<OkObjectResult>(await masters.Delete("mst_govidtype", "PASSPORT"));
        }
    }

    [Fact]
    public async Task ExportController_Exports_All_Master_Tables_Excel_And_Pdf()
    {
        var (_, _, exportCtrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var entities = new[]
            {
                "mst_customer", "mst_product", "mst_area", "mst_customergroup",
                "mst_customersource", "mst_province", "mst_district", "mst_ward", "mst_govidtype", "ord_orderpo"
            };
            foreach (var ent in entities)
            {
                var xlsxRes = Assert.IsType<FileContentResult>(await exportCtrl.ExportMasterExcel(ent));
                Assert.True(xlsxRes.FileContents.Length > 100);
                using var wb = new XLWorkbook(new MemoryStream(xlsxRes.FileContents));
                Assert.True(wb.Worksheets.Count >= 1);
                Assert.True(wb.Worksheet(1).RowsUsed().Count() >= 2, $"Expected data rows in Excel for {ent}");

                var pdfRes = Assert.IsType<FileContentResult>(await exportCtrl.ExportMasterPdf(ent));
                Assert.True(pdfRes.FileContents.Length > 200);
                Assert.Equal((byte)'%', pdfRes.FileContents[0]);
                Assert.Equal((byte)'P', pdfRes.FileContents[1]);
                Assert.Equal((byte)'D', pdfRes.FileContents[2]);
                Assert.Equal((byte)'F', pdfRes.FileContents[3]);
            }
        }
    }
}
