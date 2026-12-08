using System.Text;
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

public class Wave7EnterpriseTests
{
    private static async Task<(AppDbContext db, MediaConnectorService mediaSvc, ApiV1Wave5Controller wave5, ApiV1EnterpriseController ent, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);

        var mediaSvc = new MediaConnectorService(db);
        var portalSvc = new PlatformPortalService(db, new NullCache());
        var wave5 = new ApiV1Wave5Controller(mediaSvc, portalSvc) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var ent = new ApiV1EnterpriseController(db) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        return (db, mediaSvc, wave5, ent, conn);
    }

    [Fact]
    public async Task DamMediaTagging_Sha256DuplicateDetection_AndStats_Work()
    {
        var (_, _, wave5, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="1000"><rect width="1000" height="1000" fill="#059669"/></svg>""";
            var up1 = Assert.IsType<OkObjectResult>(await wave5.UploadJson(new MediaUploadJsonReq
            {
                ResourceType = "Images",
                FolderPath = "/PhuTung/",
                FileName = "test-hero-1.svg",
                TextContent = svg,
                Tags = "hero,shopee,website",
                AssetCategory = "ProductHero",
                ProductCode = "PT-LOC-DAU",
                Description = "Ảnh test 1000x1000"
            }));
            var json1 = JsonDocument.Parse(JsonSerializer.Serialize(up1.Value));
            var asset1 = json1.RootElement.GetProperty("asset");
            Assert.Equal(1000, asset1.GetProperty("WidthPx").GetInt32());
            Assert.Equal("ProductHero", asset1.GetProperty("AssetCategory").GetString());
            Assert.False(asset1.GetProperty("IsDuplicate").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(asset1.GetProperty("Sha256Hash").GetString()));

            // Upload duplicate content -> IsDuplicate = true
            var up2 = Assert.IsType<OkObjectResult>(await wave5.UploadJson(new MediaUploadJsonReq
            {
                ResourceType = "Images",
                FolderPath = "/PhuTung/",
                FileName = "test-hero-dup.svg",
                TextContent = svg,
                Tags = "gallery"
            }));
            var asset2 = JsonDocument.Parse(JsonSerializer.Serialize(up2.Value)).RootElement.GetProperty("asset");
            Assert.True(asset2.GetProperty("IsDuplicate").GetBoolean());

            // Tag filter
            var filtered = Assert.IsType<OkObjectResult>(await wave5.ListMedia("Images", null, null, false, "shopee", null, null));
            var listJson = JsonSerializer.Serialize(filtered.Value);
            Assert.Contains("test-hero-1.svg", listJson);

            // DAM stats
            var statsRes = Assert.IsType<OkObjectResult>(await wave5.GetDamStats());
            var statsDoc = JsonDocument.Parse(JsonSerializer.Serialize(statsRes.Value));
            Assert.True(statsDoc.RootElement.GetProperty("duplicateHashGroups").GetInt32() >= 1);
            Assert.True(statsDoc.RootElement.GetProperty("channelReadyImages").GetInt32() >= 1);
        }
    }

    [Fact]
    public async Task ChannelReadinessMatrix_IncludesWebsite_Checks_AndOutboxRetry()
    {
        var (db, _, _, ent, conn) = await NewEnvAsync();
        using (conn)
        {
            var chRes = Assert.IsType<OkObjectResult>(await ent.ListChannels());
            var chJson = JsonSerializer.Serialize(chRes.Value);
            Assert.Contains("Website", chJson);
            Assert.Contains("Shopee", chJson);

            var rdRes = Assert.IsType<OkObjectResult>(await ent.GetChannelReadiness("PT-LOC-DAU", null));
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(rdRes.Value));
            var item = doc.RootElement.GetProperty("items")[0];
            var website = item.GetProperty("channels").GetProperty("Website");
            Assert.True(website.GetProperty("Score").GetInt32() >= 50);
            Assert.True(website.GetProperty("Checks").GetArrayLength() >= 4);

            // Retry existing or new sync log
            var syncRes = Assert.IsType<OkObjectResult>(await ent.PushToChannelOutbox(new SyndicationSyncReq
            {
                Channels = ["Website", "Shopee"]
            }));
            Assert.NotNull(syncRes.Value);
            var firstLog = await db.ChannelSyncLogs.OrderByDescending(l => l.Id).FirstAsync();
            var retryRes = Assert.IsType<OkObjectResult>(await ent.RetryOutboxJob(firstLog.Id));
            Assert.NotNull(retryRes.Value);
        }
    }

    [Fact]
    public async Task BulkAttributePricePreview_ComputesDiff_AndCommitUpdatesDb()
    {
        var (db, _, _, ent, conn) = await NewEnvAsync();
        using (conn)
        {
            var req = new BulkImportReq
            {
                Rows =
                [
                    new BulkImportRowDto
                    {
                        Code = "PT-LOC-DAU",
                        SalePrice = 165_000m,
                        Attributes = new Dictionary<string, string?> { ["Bảo hành"] = "12 tháng" }
                    },
                    new BulkImportRowDto
                    {
                        Code = "PT-BULK-NEW-99",
                        Name = "Cảm biến áp suất lốp TPMS",
                        GroupCode = "DIEN",
                        Uom = "bộ",
                        CostPrice = 650_000m,
                        SalePrice = 980_000m,
                        WeightGram = 320m
                    }
                ]
            };

            var prevRes = Assert.IsType<OkObjectResult>(await ent.BulkImportPreview(req));
            using var prevDoc = JsonDocument.Parse(JsonSerializer.Serialize(prevRes.Value));
            var summary = prevDoc.RootElement.GetProperty("summary");
            Assert.Equal(1, summary.GetProperty("createCount").GetInt32());
            Assert.Equal(1, summary.GetProperty("updateCount").GetInt32());

            var commitRes = Assert.IsType<OkObjectResult>(await ent.BulkImportCommit(req));
            using var cDoc = JsonDocument.Parse(JsonSerializer.Serialize(commitRes.Value));
            Assert.Equal(1, cDoc.RootElement.GetProperty("created").GetInt32());
            Assert.Equal(1, cDoc.RootElement.GetProperty("updated").GetInt32());

            var updated = await db.Products.Include(p => p.Attributes).FirstAsync(p => p.Code == "PT-LOC-DAU");
            Assert.Equal(165_000m, updated.SalePrice);
            Assert.Contains(updated.Attributes, a => a.Name == "Bảo hành" && a.Value == "12 tháng");
        }
    }

    [Fact]
    public async Task ProductVersioningRollback_ApprovalCenter_AndBiDamCompliance_Work()
    {
        var (db, _, _, ent, conn) = await NewEnvAsync();
        using (conn)
        {
            var prod = await db.Products.FirstAsync(p => p.Code == "PT-LOC-DAU");
            var originalPrice = prod.SalePrice;

            // Create manual snapshot then mutate price, then rollback
            await ent.CreateProductSnapshot(prod.Id, new SnapshotReq { Summary = "Trước tăng giá", Actor = "qa" });
            var versRes = Assert.IsType<OkObjectResult>(await ent.ListProductVersions(prod.Id));
            using var vDoc = JsonDocument.Parse(JsonSerializer.Serialize(versRes.Value));
            var latestVerNo = vDoc.RootElement.GetProperty("items")[0].GetProperty("VersionNo").GetInt32();

            prod.SalePrice = 999_000m;
            await db.SaveChangesAsync();

            var rbRes = Assert.IsType<OkObjectResult>(await ent.RollbackProductVersion(prod.Id, latestVerNo));
            Assert.NotNull(rbRes.Value);
            var reloaded = await db.Products.FirstAsync(p => p.Id == prod.Id);
            Assert.Equal(originalPrice, reloaded.SalePrice);

            var appRes = Assert.IsType<OkObjectResult>(await ent.GetApprovalCenter());
            using var aDoc = JsonDocument.Parse(JsonSerializer.Serialize(appRes.Value));
            Assert.True(aDoc.RootElement.GetProperty("summary").GetProperty("reviewProducts").GetInt32() >= 1);

            var biRes = Assert.IsType<OkObjectResult>(await ent.GetCatalogAndPricingBiReport());
            var biJson = JsonSerializer.Serialize(biRes.Value);
            Assert.Contains("damCoverage", biJson);
            Assert.Contains("compliance2026", biJson);
        }
    }
}
