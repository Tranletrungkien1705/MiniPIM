using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Services;
using VinaCore.Core.Consent;
using VinaCore.Core.Copilot;
using Xunit;

namespace MiniPIM.Tests;

public sealed class CopilotAndConsentTests
{
    private sealed class PlatformTestHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient Client { get; }

        private PlatformTestHost(string dbPath, WebApplication app, HttpClient client)
        {
            _dbPath = dbPath;
            App = app;
            Client = client;
        }

        public static async Task<PlatformTestHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"mpim_copilot_{Guid.NewGuid():N}.db");
            var connStr = $"Data Source={dbPath}";

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connStr));
            builder.Services.AddScoped<ITenantContext, TenantContext>();
            builder.Services.AddScoped<IProductService, ProductService>();
            builder.Services.AddScoped<IMediaConnectorService, MediaConnectorService>();
            builder.Services.AddScoped<IPlatformPortalService, PlatformPortalService>();
            builder.Services.AddScoped<IPimExportService, PimExportService>();
            builder.Services.AddSingleton<ICache, NullCache>();
            builder.Services.AddMiniPimVinaPlatform(connStr);
            builder.Services.AddControllers().AddApplicationPart(typeof(ApiV1Controller).Assembly);

            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            }

            // Đăng nhập giả cho test: header X-Test-User là mã người dùng.
            app.Use((http, next) =>
            {
                if (http.Request.Headers.TryGetValue("X-Test-User", out var sub))
                    http.User = new(new System.Security.Claims.ClaimsIdentity([new("sub", sub.ToString()), new("email", $"{sub}@minipim.vn")], "Test"));
                return next(http);
            });
            app.MapPost("/api/v1/auth/workspace-session", (WorkspaceReq req, HttpContext http, IDataProtectionProvider dp) =>
            {
                var token = PimActorAuth.ProtectSessionCookie(dp, req.UserId, null, req.UserId, req.Role);
                http.Response.Cookies.Append(PimActorAuth.SessionCookieName, token, new CookieOptions { Path = "/" });
                return Results.Ok(new { ok = true });
            });
            app.MapControllers();
            app.MapVinaConsentEndpoints();
            app.MapVinaCopilotEndpoints("/api/v1/copilot", PimActorAuth.ResolveActor);
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
            var client = new HttpClient(handler) { BaseAddress = new Uri(addr) };
            return new PlatformTestHost(dbPath, app, client);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
    }

    private sealed record WorkspaceReq(string UserId, string Role);

    [Fact]
    public async Task ConsentEndpoints_EnforceTier1_PersistExportAndRevoke()
    {
        await using var host = await PlatformTestHost.CreateAsync();

        var policy = await host.Client.GetAsync("/api/v1/consent/policy");
        Assert.Equal(HttpStatusCode.OK, policy.StatusCode);

        var bad = await host.Client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "pm-01",
            email = "pm@minipim.vn",
            fullName = "Nguyễn Thu Hà",
            consentProfileAndLogin = false,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        // Khách không tải được dữ liệu của người khác chỉ bằng mã tài khoản.
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/v1/consent/export?userId=pm-01")).StatusCode);

        host.Client.DefaultRequestHeaders.Add("X-Test-User", "pm-01");
        var ok = await host.Client.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "pm-01",
            email = "pm-01@minipim.vn",
            fullName = "Nguyễn Thu Hà",
            role = "Product Manager",
            consentProfileAndLogin = true,
            consentPreferencesAndAiHistory = true
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("MiniPIM", await ok.Content.ReadAsStringAsync());

        var exportResp = await host.Client.GetAsync("/api/v1/consent/export?userId=pm-01");
        Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
        Assert.Contains("2026.1", await exportResp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PimCopilot_Meta_ReadTools_Rbac_And_CreateProductDraftConfirm_WorkAgainstRealDb()
    {
        await using var host = await PlatformTestHost.CreateAsync();

        // 1. Unauthenticated Guest receives 0 tools in meta and 401 Unauthorized on chat
        var meta = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
        Assert.Equal("PimCopilot", meta.GetProperty("persona").GetProperty("botName").GetString());
        Assert.Equal(0, meta.GetProperty("allowedTools").GetArrayLength());

        var guestKpiBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Thống kê DAM và KPI Catalog hiện tại" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestKpiBlocked.StatusCode);

        var guestSyndBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra độ sẵn sàng phân phối đa kênh Shopee" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestSyndBlocked.StatusCode);

        // 2. Merchandising can run get_dam_and_catalog_kpi, check_sku_syndication_readiness & search_products_and_bom, but blocked on create_product_draft!
        await host.Client.PostAsJsonAsync("/api/v1/auth/workspace-session", new WorkspaceReq("merch-01", "Merchandising"));
        var kpi = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Thống kê DAM và KPI Catalog hiện tại" });
        Assert.Equal(HttpStatusCode.OK, kpi.StatusCode);
        var kpiJson = await kpi.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("get_dam_and_catalog_kpi", kpiJson.GetProperty("toolExecuted").GetString());
        Assert.True(kpiJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 4);

        var synd = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Kiểm tra độ sẵn sàng phân phối đa kênh Shopee" });
        Assert.Equal(HttpStatusCode.OK, synd.StatusCode);
        Assert.Equal("check_sku_syndication_readiness", (await synd.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("toolExecuted").GetString());

        var bomSearch = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tra cứu SKU PT-LOC-DAU và định mức BOM" });
        Assert.Equal(HttpStatusCode.OK, bomSearch.StatusCode);
        var bomJson = await bomSearch.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("search_products_and_bom", bomJson.GetProperty("toolExecuted").GetString());
        Assert.Contains("PT-LOC-DAU", bomJson.GetProperty("table").GetProperty("rows")[0][0].GetString());

        var merchCreateBlocked = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo sản phẩm nháp mới Cảm biến oxy mã PT-O2-DRAFT giá bán 450000" });
        Assert.Equal(HttpStatusCode.Forbidden, merchCreateBlocked.StatusCode);

        // 3. Product Manager stages create_product_draft (Confirm Card) -> confirms -> inserts real Product in DB!
        await host.Client.PostAsJsonAsync("/api/v1/auth/workspace-session", new WorkspaceReq("pm-01", "Product Manager"));
        int prodBefore;
        using (var s1 = host.App.Services.CreateScope())
        {
            prodBefore = await s1.ServiceProvider.GetRequiredService<AppDbContext>().Products.CountAsync();
        }

        var draft = await host.Client.PostAsJsonAsync("/api/v1/copilot/chat", new { message = "Tạo sản phẩm nháp mới Cảm biến oxy mã PT-O2-DRAFT giá bán 450000" });
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftJson = await draft.Content.ReadFromJsonAsync<JsonElement>();
        var actionId = draftJson.GetProperty("pendingAction").GetProperty("actionId").GetString()!;

        using (var s2 = host.App.Services.CreateScope())
        {
            Assert.Equal(prodBefore, await s2.ServiceProvider.GetRequiredService<AppDbContext>().Products.CountAsync());
        }

        var confirm = await host.Client.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var confirmJson = await confirm.Content.ReadFromJsonAsync<JsonElement>();
        var entityCode = confirmJson.GetProperty("entityCode").GetString()!;
        Assert.Equal("PT-O2-DRAFT", entityCode);

        using (var s3 = host.App.Services.CreateScope())
        {
            var db = s3.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(prodBefore + 1, await db.Products.CountAsync());
            var created = await db.Products.FirstOrDefaultAsync(p => p.Code == entityCode);
            Assert.NotNull(created);
            Assert.Equal("Draft", created!.ApprovalStatus);
            Assert.Equal(450_000m, created.SalePrice);
        }
    }
}
