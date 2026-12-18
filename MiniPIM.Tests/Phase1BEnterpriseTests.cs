using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public class Phase1BEnterpriseTests
{
    private static async Task<(
        AppDbContext db,
        ApiV1Controller api1,
        ApiV1Wave3Controller api3,
        ApiV1Wave6Controller api6,
        ApiV1EnterpriseController apiEnt,
        ExportController expCtrl,
        SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);

        var prodSvc = new ProductService(db);
        var cache = new NullCache();
        var httpCtx = new DefaultHttpContext();

        var api1 = new ApiV1Controller(prodSvc, db, cache, tenant) { ControllerContext = new ControllerContext { HttpContext = httpCtx } };
        var api3 = new ApiV1Wave3Controller(db) { ControllerContext = new ControllerContext { HttpContext = httpCtx } };
        var api6 = new ApiV1Wave6Controller(db) { ControllerContext = new ControllerContext { HttpContext = httpCtx } };
        var apiEnt = new ApiV1EnterpriseController(db) { ControllerContext = new ControllerContext { HttpContext = httpCtx } };
        var expCtrl = new ExportController(new PimExportService(db, tenant)) { ControllerContext = new ControllerContext { HttpContext = httpCtx } };
        return (db, api1, api3, api6, apiEnt, expCtrl, conn);
    }

    private static string? ReadProp(object? val, string prop)
    {
        if (val == null) return null;
        var json = JsonSerializer.Serialize(val);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(prop, out var el) ? el.ToString() : null;
    }

    [Fact]
    public async Task ProductApprovalWorkflow_EnforcesTransitions_And_MakerChecker()
    {
        var (db, api1, _, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var grp = await db.Groups.FirstAsync();
            var saveOk = Assert.IsType<OkObjectResult>(await api1.Save(new ProductReq
            {
                Code = "WF-SKU-01",
                ProductCodeUser = "WF-SKU-01",
                Name = "Sản phẩm Workflow Test",
                GroupId = grp.Id,
                Uom = "cái",
                CostPrice = 100_000,
                SalePrice = 160_000
            }));
            var prodId = int.Parse(ReadProp(saveOk.Value, "id")!);

            // Không thể nhảy cóc Draft -> Published
            var skipErr = Assert.IsType<BadRequestObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Published",
                Actor = "checker.mgr"
            }));
            Assert.Equal("Mst_Product_InvalidWorkflowTransition", ReadProp(skipErr.Value, "errorCode"));

            // Draft -> Review bởi maker1
            var reviewOk = Assert.IsType<OkObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Review",
                Actor = "maker1",
                Note = "Đủ thông tin trình duyệt"
            }));
            Assert.Equal("Review", ReadProp(reviewOk.Value, "approvalStatus"));

            // Maker-Checker guard: maker1 không thể tự duyệt bài của mình
            var mcErr = Assert.IsType<BadRequestObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Published",
                Actor = "maker1"
            }));
            Assert.Equal("Mst_Product_MakerCheckerViolation", ReadProp(mcErr.Value, "errorCode"));

            // Review -> Published bởi checker2
            var pubOk = Assert.IsType<OkObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Published",
                Actor = "checker2"
            }));
            Assert.Equal("Published", ReadProp(pubOk.Value, "approvalStatus"));

            // Published -> Archived -> Draft
            var archOk = Assert.IsType<OkObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Archived",
                Actor = "checker2"
            }));
            Assert.Equal("Archived", ReadProp(archOk.Value, "approvalStatus"));

            var reopenOk = Assert.IsType<OkObjectResult>(await api1.TransitionProductWorkflow(prodId, new ProductWorkflowReq
            {
                TargetStatus = "Draft",
                Actor = "maker1"
            }));
            Assert.Equal("Draft", ReadProp(reopenOk.Value, "approvalStatus"));
        }
    }

    [Fact]
    public async Task VariantMatrix_GeneratesCartesianSkus_And_SupportsCrud()
    {
        var (db, api1, _, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var prod = await db.Products.FirstAsync(p => p.Code == "PT-LOC-DAU");
            var genOk = Assert.IsType<OkObjectResult>(await api1.GenerateVariantMatrix(prod.Id, new GenerateVariantMatrixReq
            {
                Colors = ["Đen", "Bạc"],
                Sizes = ["S", "L"],
                DefaultStockQty = 30
            }));
            Assert.Equal("4", ReadProp(genOk.Value, "added"));

            var listOk = Assert.IsType<OkObjectResult>(await api1.ListVariants(prod.Id));
            var json = JsonSerializer.Serialize(listOk.Value);
            Assert.Contains("PT-LOC-DAU-DEN-S", json);
            Assert.Contains("PT-LOC-DAU-BAC-L", json);
        }
    }

    [Fact]
    public async Task MultiLevelBom_DetectsCycle_And_ComputesRollupAndMarginAlert()
    {
        var (db, _, api3, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Kiểm tra BOM đa cấp seeded KIT-BD-PRO -> SUB-BO-LOC -> PT-LOC-DAU + PT-LOC-GIO
            var kit = await db.Products.FirstAsync(p => p.Code == "KIT-BD-PRO");
            var rollupOk = Assert.IsType<OkObjectResult>(await api3.GetProductBomRollup(kit.Id));
            var rollupJson = JsonSerializer.Serialize(rollupOk.Value);
            using (var doc = JsonDocument.Parse(rollupJson))
            {
                Assert.True(doc.RootElement.GetProperty("maxDepth").GetInt32() >= 2);
                Assert.True(doc.RootElement.GetProperty("rolledUpCost").GetDecimal() > 700_000m);
            }

            // Chặn chu trình đa cấp: SUB-BO-LOC hiện chứa PT-LOC-DAU; nếu PT-LOC-DAU trỏ về KIT-BD-PRO hoặc SUB-BO-LOC -> phải bị chặn
            var sub = await db.Products.FirstAsync(p => p.Code == "SUB-BO-LOC");
            var oil = await db.Products.FirstAsync(p => p.Code == "PT-LOC-DAU");
            var cycleRes = await api3.SaveProductBom(oil.Id, new SaveBomReq
            {
                Items = [new BomItemReq { ComponentCode = sub.Code, ComponentName = sub.Name, Quantity = 1, Uom = "bộ" }]
            });
            var cycleErr = Assert.IsType<BadRequestObjectResult>(cycleRes);
            Assert.Equal("Mst_Product_BomCycleDetected", ReadProp(cycleErr.Value, "errorCode"));

            // Test cảnh báo xói mòn biên lợi nhuận khi chi phí BOM > giá bán hoặc biên < 10%
            var lowMarginRes = Assert.IsType<OkObjectResult>(await api3.SaveProductBom(kit.Id, new SaveBomReq
            {
                Items =
                [
                    new BomItemReq { ComponentCode = "PT-CAN-TRUOC-SF", ComponentName = "Cản trước khí động học OEM", Quantity = 1, Uom = "cái", UpBuy = 3_400_000, UpSell = 4_950_000 }
                ]
            }));
            Assert.Equal("True", ReadProp(lowMarginRes.Value, "marginErosionAlert"));
        }
    }

    [Fact]
    public async Task SpecPrice_EnforcesEffectDates_OverlapGuard_And_BelowCostGuard()
    {
        var (_, _, _, api6, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // 1. Chặn bán dưới giá vốn nếu chưa có override
            var belowCostErr = Assert.IsType<BadRequestObjectResult>(await api6.SaveSpecPrice(new SpecPriceReq
            {
                SpecCode = "PT-LOC-DAU",
                UnitCode = "cái",
                AreaCode = "MT",
                CustomerGrpCode = "LE",
                BuyPrice = 85_000,
                SellPrice = 80_000,
                DiscountVnd = 0,
                EffectDTimeStart = "2026-01-01",
                EffectDTimeEnd = "2026-12-31",
                AllowBelowCostOverride = false
            }));
            Assert.Equal("Mst_SpecPrice_BelowCostNotAllowed", ReadProp(belowCostErr.Value, "errorCode"));

            // 2. Tạo bảng giá tương lai (chỉ hiệu lực trong 2027) -> Resolve ở ngày 2026-06-01 không được trả bảng giá 2027
            Assert.IsType<OkObjectResult>(await api6.SaveSpecPrice(new SpecPriceReq
            {
                SpecCode = "PT-LOC-DAU",
                UnitCode = "cái",
                AreaCode = "MN-CT",
                CustomerGrpCode = "VIP",
                BuyPrice = 85_000,
                SellPrice = 199_000,
                DiscountVnd = 0,
                EffectDTimeStart = "2027-01-01",
                EffectDTimeEnd = "2027-12-31",
                FlagActive = "1"
            }));

            var res2026 = Assert.IsType<OkObjectResult>(await api6.ResolveSpecPrice("PT-LOC-DAU", "cái", "MN-CT", "VIP", "2026-06-01"));
            Assert.NotEqual(199_000m, decimal.Parse(ReadProp(res2026.Value, "sellPrice")!, System.Globalization.CultureInfo.InvariantCulture));

            var res2027 = Assert.IsType<OkObjectResult>(await api6.ResolveSpecPrice("PT-LOC-DAU", "cái", "MN-CT", "VIP", "2027-06-01"));
            Assert.Equal(199_000m, decimal.Parse(ReadProp(res2027.Value, "sellPrice")!, System.Globalization.CultureInfo.InvariantCulture));

            // 3. Chặn trùng khoảng ngày trên cùng khóa
            var overlapErr = Assert.IsType<BadRequestObjectResult>(await api6.SaveSpecPrice(new SpecPriceReq
            {
                SpecCode = "PT-LOC-DAU",
                UnitCode = "cái",
                AreaCode = "MN-CT",
                CustomerGrpCode = "VIP",
                BuyPrice = 85_000,
                SellPrice = 188_000,
                DiscountVnd = 0,
                EffectDTimeStart = "2027-06-01",
                EffectDTimeEnd = "2027-12-31",
                FlagActive = "1"
            }));
            Assert.Equal("Mst_SpecPrice_OverlappingDateRange", ReadProp(overlapErr.Value, "errorCode"));
        }
    }

    [Fact]
    public async Task SyndicationReadiness_OutboxSync_BiReport_And_PdfSharpExports_Work()
    {
        var (_, _, _, _, apiEnt, expCtrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var rdRes = Assert.IsType<OkObjectResult>(await apiEnt.GetChannelReadiness(null, null));
            Assert.Contains("completenessScore", JsonSerializer.Serialize(rdRes.Value));

            var syncRes = Assert.IsType<OkObjectResult>(await apiEnt.PushToChannelOutbox(new SyndicationSyncReq
            {
                Channels = ["Shopee", "QinvoiceLite"],
                Actor = "ops.tester"
            }));
            Assert.True(int.Parse(ReadProp(syncRes.Value, "totalJobs")!) >= 2);

            var biRes = Assert.IsType<OkObjectResult>(await apiEnt.GetCatalogAndPricingBiReport());
            var biJson = JsonSerializer.Serialize(biRes.Value);
            Assert.Contains("avgCompleteness", biJson);
            Assert.Contains("priceGovernance", biJson);

            // Kiểm tra PdfSharpCore & ClosedXML export binary
            var pdfFile = Assert.IsType<FileContentResult>(await expCtrl.ExportPimPdf());
            Assert.True(pdfFile.FileContents.Length > 500);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdfFile.FileContents, 0, 5));

            var xlsxFile = Assert.IsType<FileContentResult>(await expCtrl.ExportPimExcel());
            Assert.True(xlsxFile.FileContents.Length > 500);
            Assert.Equal((byte)'P', xlsxFile.FileContents[0]);
            Assert.Equal((byte)'K', xlsxFile.FileContents[1]);
        }
    }
}
