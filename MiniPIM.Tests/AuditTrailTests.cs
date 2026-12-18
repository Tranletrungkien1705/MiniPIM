using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public class AuditTrailTests
{
    private static async Task<(AppDbContext db, IProductService prodSvc, IAuditTrailService auditSvc, AuditTrailController ctrl, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);

        var prodSvc = new ProductService(db);
        var auditSvc = new AuditTrailService(db);
        var ctrl = new AuditTrailController(auditSvc)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return (db, prodSvc, auditSvc, ctrl, conn);
    }

    [Fact]
    public async Task Seeder_CreatesAuditHistory_ForSeededSkusBomsAndSpecPrices()
    {
        var (_, _, _, ctrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var res = Assert.IsType<OkObjectResult>(await ctrl.Search(null, null, null, null, null, null, null, 1, 20));
            var payload = Assert.IsType<AuditPagedResult>(res.Value);
            Assert.True(payload.Total >= 5);
            Assert.Contains(payload.Items, x => x.EntityType == "Product" && x.EntityCode == "PT-LOC-DAU");
            Assert.Contains(payload.Items, x => x.EntityType == "BomLine" && x.EntityCode == "COMBO-BD1");
            Assert.Contains(payload.Items, x => x.EntityType == "SpecPrice");
        }
    }

    [Fact]
    public async Task ProductAndPriceMutations_CaptureBeforeAfterJson_AndFieldChanges()
    {
        var (db, prodSvc, _, ctrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var sku = await db.Products.Include(p => p.Attributes).Include(p => p.Bom).FirstAsync(p => p.Code == "PT-LOC-DAU");
            var oldSale = sku.SalePrice;
            var oldCost = sku.CostPrice;

            sku.SalePrice = oldSale + 25_000m;
            sku.CostPrice = oldCost + 10_000m;
            sku.Description = "Cập nhật giá bán kiểm thử Audit";
            await prodSvc.SaveProductAsync(sku, sku.Attributes.ToList(), sku.Bom.ToList());

            var prodAuditRes = Assert.IsType<OkObjectResult>(await ctrl.Search("Product", "PT-LOC-DAU", null, null, null, "Update", null, 1, 10));
            var prodPaged = Assert.IsType<AuditPagedResult>(prodAuditRes.Value);
            var latestProdEntry = prodPaged.Items.First();

            var diffRes = Assert.IsType<OkObjectResult>(await ctrl.GetDiff(latestProdEntry.Id));
            var diff = Assert.IsType<AuditDiff>(diffRes.Value);
            Assert.Contains(diff.Changes, c => c.Field == "SalePrice" && c.ChangeType == "changed" && c.OldValue == oldSale.ToString("0.####") && c.NewValue == (oldSale + 25_000m).ToString("0.####"));
            Assert.Contains(diff.Changes, c => c.Field == "CostPrice" && c.ChangeType == "changed");
            Assert.Contains("\"SalePrice\"", diff.BeforeJson);
            Assert.Contains("\"SalePrice\"", diff.AfterJson);

            // SpecPrice mutation
            var sp = await db.SpecPrices.FirstAsync();
            var oldSpSell = sp.SellPrice;
            sp.SellPrice = oldSpSell + 30_000m;
            sp.Remark = "Audit test price change";
            await db.SaveChangesAsync();

            var spSearch = Assert.IsType<OkObjectResult>(await ctrl.Search("SpecPrice", sp.Id.ToString(), null, null, null, null, null, 1, 10));
            var spPaged = Assert.IsType<AuditPagedResult>(spSearch.Value);
            Assert.NotEmpty(spPaged.Items);
            var spDiff = Assert.IsType<AuditDiff>(Assert.IsType<OkObjectResult>(await ctrl.GetDiff(spPaged.Items.First().Id)).Value);
            Assert.Contains(spDiff.Changes, c => c.Field == "SellPrice" && c.ChangeType == "changed" && c.OldValue == oldSpSell.ToString("0.####"));
        }
    }

    [Fact]
    public async Task BomMutation_CapturesBomUpdateAudit_AndRestorePreviewIsDryRunOnly()
    {
        var (db, _, _, ctrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var combo = await db.Products.Include(p => p.Bom).FirstAsync(p => p.Code == "COMBO-BD1");
            var oldName = combo.Name;
            var oldSale = combo.SalePrice;

            combo.Name = "Gói bảo dưỡng cấp 1 (Đã chỉnh)";
            combo.SalePrice = oldSale + 50_000m;
            await db.SaveChangesAsync();

            // BOM mutation
            var firstLine = combo.Bom.First();
            firstLine.Quantity += 1m;
            await db.SaveChangesAsync();

            var bomSearch = Assert.IsType<OkObjectResult>(await ctrl.Search("BomLine", "COMBO-BD1", null, null, null, null, null, 1, 10));
            var bomPaged = Assert.IsType<AuditPagedResult>(bomSearch.Value);
            Assert.True(bomPaged.Total >= 1);
            Assert.Contains(bomPaged.Items.First().Changes, c => c.Field == "ComponentsSummary");

            // Dry-run restore preview on the Product update
            var prodSearch = Assert.IsType<OkObjectResult>(await ctrl.Search("Product", "COMBO-BD1", null, null, null, "Update", null, 1, 10));
            var prodPaged = Assert.IsType<AuditPagedResult>(prodSearch.Value);
            var updateId = prodPaged.Items.First().Id;

            var previewRes = Assert.IsType<OkObjectResult>(await ctrl.RestorePreview(updateId));
            var preview = Assert.IsType<RestorePreviewResult>(previewRes.Value);
            Assert.True(preview.DryRun);
            Assert.True(preview.CanRestore);
            Assert.False(preview.IsNoOp);
            Assert.Contains(preview.Changes, c => c.Field == "Name" && c.OldValue == "Gói bảo dưỡng cấp 1 (Đã chỉnh)" && c.NewValue == oldName);
            Assert.Contains(preview.Changes, c => c.Field == "SalePrice" && c.NewValue == oldSale.ToString("0.####"));

            // Confirm dry-run did NOT mutate DB
            var liveAfterPreview = await db.Products.AsNoTracking().FirstAsync(p => p.Id == combo.Id);
            Assert.Equal("Gói bảo dưỡng cấp 1 (Đã chỉnh)", liveAfterPreview.Name);
            Assert.Equal(oldSale + 50_000m, liveAfterPreview.SalePrice);
        }
    }

    [Fact]
    public async Task ForensicSearch_SupportsActorAndFromFilters_AndHttpRbacEnforced()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"mpim_audit_{Guid.NewGuid():N}.db");
        var connStr = $"Data Source={dbPath}";
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ITenantContext, TenantContext>();
            builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connStr));
            builder.Services.AddScoped<IAuditTrailService, AuditTrailService>();
            builder.Services.AddControllers().AddApplicationPart(typeof(AuditTrailController).Assembly);
            builder.Services.AddAuthentication("TestScheme")
                .AddScheme<AuthenticationSchemeOptions, DynamicRoleAuthHandler>("TestScheme", _ => { });
            builder.Services.AddAuthorization();

            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            try
            {
                var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                using var client = new HttpClient { BaseAddress = new Uri(addr) };

                // 1. Unauthenticated -> 401
                var unauthResp = await client.GetAsync("/api/v1/audit-trail");
                Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

                // 2. Authenticated Admin -> 200 with actor & from filter
                var req = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/audit-trail?entityType=Product&actor=tran.thi.bich&from={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-10).ToString("O"))}");
                req.Headers.Add("X-Test-Role", "Admin");
                var resp = await client.SendAsync(req);
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var items = doc.RootElement.GetProperty("items");
                Assert.True(items.GetArrayLength() >= 1);
                var firstId = items[0].GetProperty("id").GetInt64();

                // 3. Diff endpoint
                var diffReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/audit-trail/{firstId}/diff");
                diffReq.Headers.Add("X-Test-Role", "Admin");
                var diffResp = await client.SendAsync(diffReq);
                Assert.Equal(HttpStatusCode.OK, diffResp.StatusCode);
                var diffJson = await diffResp.Content.ReadAsStringAsync();
                Assert.Contains("beforeJson", diffJson);
                Assert.Contains("afterJson", diffJson);

                // 4. Restore-preview endpoint
                var prevReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audit-trail/{firstId}/restore-preview") { Content = JsonContent.Create(new { }) };
                prevReq.Headers.Add("X-Test-Role", "Admin");
                var prevResp = await client.SendAsync(prevReq);
                Assert.Equal(HttpStatusCode.OK, prevResp.StatusCode);
                var prevJson = await prevResp.Content.ReadAsStringAsync();
                Assert.Contains("\"dryRun\":true", prevJson);

                // 5. Guest blocked on actual restore commit (403 Forbidden)
                var guestRestoreReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/audit-trail/{firstId}/restore") { Content = JsonContent.Create(new { }) };
                guestRestoreReq.Headers.Add("X-Test-Role", "Guest");
                var guestResp = await client.SendAsync(guestRestoreReq);
                Assert.Equal(HttpStatusCode.Forbidden, guestResp.StatusCode);
            }
            finally
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    private sealed class DynamicRoleAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var roleVals))
                return Task.FromResult(AuthenticateResult.NoResult());

            var role = roleVals.ToString();
            var identity = new ClaimsIdentity(new[]
            {
                new Claim("sub", $"test-{role.ToLowerInvariant()}"),
                new Claim("name", $"Tester ({role})"),
                new Claim("role", role)
            }, "TestScheme", "name", "role");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "TestScheme")));
        }
    }
}
