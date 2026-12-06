using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public class Wave6Tests
{
    private static async Task<(AppDbContext db, ApiV1Wave2Controller api2, ApiV1Wave6Controller api6, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        var api2 = new ApiV1Wave2Controller(db) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var api6 = new ApiV1Wave6Controller(db) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        return (db, api2, api6, conn);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [Fact]
    public async Task MultiLineOrderPo_Computes_Lines_Vat_And_RoundTrips()
    {
        var (db, api2, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var res = Assert.IsType<OkObjectResult>(await api2.SaveOrderPo(new OrderPoReq
            {
                OrderPoNo = "PO-MULTI-2026-01",
                AreaCode = "MB-HN",
                DealerCode = "KH-DL-001",
                DealerSubName = "Garage Thăng Long",
                TotalValPaid = 1_000_000m,
                Items =
                [
                    new OrderPoDtlReq { ProductCode = "PT-LOC-DAU", ProductName = "Lọc dầu động cơ", UnitCode = "cái", Qty = 10, UnitPrice = 150_000m, DiscountAmount = 100_000m, VatRate = 10m },
                    new OrderPoDtlReq { ProductCode = "PT-DAU-NHOT", ProductName = "Dầu nhớt 5W-30 (1L)", UnitCode = "can 4L", Qty = 5, UnitPrice = 780_000m, DiscountAmount = 0m, VatRate = 10m }
                ]
            }));

            var json = JsonSerializer.Serialize(res.Value);
            using var doc = JsonDocument.Parse(json);
            var id = doc.RootElement.GetProperty("id").GetInt32();
            var ord = doc.RootElement.GetProperty("order");

            // Line 1: gross 1,500,000, disc 100,000 -> sub 1,400,000 -> VAT 140,000
            // Line 2: gross 3,900,000, disc 0 -> sub 3,900,000 -> VAT 390,000
            // TotalVat = 530,000; TotalOrdActual = 5,400,000 + 530,000 = 5,930,000; TotalDiscount = 100,000; AfterDiscount = 5,830,000; Remain = 4,830,000
            Assert.Equal(530_000m, ord.GetProperty("TotalVatAmount").GetDecimal());
            Assert.Equal(5_930_000m, ord.GetProperty("TotalValOrdActual").GetDecimal());
            Assert.Equal(100_000m, ord.GetProperty("TotalValDiscountActual").GetDecimal());
            Assert.Equal(5_830_000m, ord.GetProperty("TotalPriceAfterDiscount").GetDecimal());
            Assert.Equal(4_830_000m, ord.GetProperty("TotalValRemain").GetDecimal());
            Assert.Equal(2, ord.GetProperty("itemCount").GetInt32());

            var getRes = Assert.IsType<OkObjectResult>(await api2.GetOrderPo(id));
            var getJson = JsonSerializer.Serialize(getRes.Value);
            Assert.Contains("PT-LOC-DAU", getJson);
            Assert.Contains("PT-DAU-NHOT", getJson);
            Assert.Equal(2, await db.OrderPoDtls.CountAsync(d => d.OrderPoId == id));
        }
    }

    [Fact]
    public async Task SpecPrice_Crud_And_Tier_Resolve_Works()
    {
        var (_, _, api6, conn) = await NewEnvAsync();
        using (conn)
        {
            var saveRes = Assert.IsType<OkObjectResult>(await api6.SaveSpecPrice(new SpecPriceReq
            {
                SpecCode = "PT-BUGI",
                UnitCode = "hộp 4 cái",
                AreaCode = "MT-DN",
                CustomerGrpCode = "DAILY",
                BuyPrice = 340_000m,
                SellPrice = 590_000m,
                DiscountVnd = 20_000m,
                VatRateCode = "VAT8",
                EffectDTimeStart = "2026-01-01",
                EffectDTimeEnd = "2026-12-31",
                FlagActive = "1"
            }));

            var id = JsonDocument.Parse(JsonSerializer.Serialize(saveRes.Value)).RootElement.GetProperty("id").GetInt32();

            var resolveRes = Assert.IsType<OkObjectResult>(await api6.ResolveSpecPrice("PT-BUGI", "hộp 4 cái", "MT-DN", "DAILY"));
            using var rDoc = JsonDocument.Parse(JsonSerializer.Serialize(resolveRes.Value));
            Assert.Equal("SpecPrice", rDoc.RootElement.GetProperty("source").GetString());
            Assert.Equal(590_000m, rDoc.RootElement.GetProperty("sellPrice").GetDecimal());
            Assert.Equal(8m, rDoc.RootElement.GetProperty("vatRate").GetDecimal());

            Assert.IsType<OkObjectResult>(await api6.DeleteSpecPrice(id));
        }
    }

    [Fact]
    public async Task ProductCustomFields_Seeded_And_Updatable()
    {
        var (_, _, api6, conn) = await NewEnvAsync();
        using (conn)
        {
            var listRes = Assert.IsType<OkObjectResult>(await api6.ListProductCustomFields());
            var json = JsonSerializer.Serialize(listRes.Value);
            Assert.Contains("CustomField1", json);
            Assert.Contains("OEM", json);

            var updRes = Assert.IsType<OkObjectResult>(await api6.UpdateProductCustomField("CustomField5", new ProductCustomFieldReq
            {
                ProductCustomFieldName = "Quy cách thùng carton",
                FlagActive = "1"
            }));
            var updJson = JsonSerializer.Serialize(updRes.Value, JsonOpts);
            Assert.Contains("Quy cách thùng carton", updJson);
        }
    }
}
