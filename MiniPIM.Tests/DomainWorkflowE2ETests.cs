using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

public sealed class DomainWorkflowE2ETests
{
    private sealed class HeaderAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var uid) || string.IsNullOrWhiteSpace(uid))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var rolesRaw = Request.Headers.TryGetValue("X-Test-Roles", out var r) ? r.ToString() : "Product Manager";
            var claims = new List<Claim>
            {
                new("sub", uid.ToString()),
                new("name", uid.ToString()),
                new("email", $"{uid}@minipim.vn")
            };
            foreach (var role in rolesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim("role", role));
            }

            var identity = new ClaimsIdentity(claims, "TestScheme", "name", "role");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "TestScheme")));
        }
    }

    private sealed class PimE2EHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient Client { get; }

        private PimE2EHost(string dbPath, WebApplication app, HttpClient client)
        {
            _dbPath = dbPath;
            App = app;
            Client = client;
        }

        public static async Task<PimE2EHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"mpim_domain_e2e_{Guid.NewGuid():N}.db");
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
            builder.Services.AddAuthentication("TestScheme")
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>("TestScheme", _ => { });
            builder.Services.AddAuthorization(o =>
            {
                o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            });
            builder.Services.AddControllers(o =>
            {
                o.Filters.Add(new AuthorizeFilter(
                    new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
            }).AddApplicationPart(typeof(ApiV1Controller).Assembly);

            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var client = new HttpClient { BaseAddress = new Uri(addr) };
            return new PimE2EHost(dbPath, app, client);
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

    private static HttpRequestMessage AuthReq(HttpMethod method, string url, string user, string roles = "Product Manager", object? body = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-Test-User", user);
        req.Headers.Add("X-Test-Roles", roles);
        if (body != null) req.Content = JsonContent.Create(body);
        return req;
    }

    [Fact]
    public async Task EndToEnd_ProductMaster_Media_ChannelPublish_Versioning_And_Export_WithGuest401()
    {
        await using var host = await PimE2EHost.CreateAsync();

        // 0. Guest 401 enforcement on protected endpoints
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/v1/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync("/api/v1/products", new { name = "Blocked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.PostAsJsonAsync("/api/v1/syndication/sync", new { channels = new[] { "Shopee" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/v1/export/pim.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/v1/export/pim.xlsx")).StatusCode);

        // 1. Resolve a seeded ProductGroup
        var grpRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, "/api/v1/groups", "maker.pim"));
        grpRes.EnsureSuccessStatusCode();
        var groups = await grpRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(groups.GetArrayLength() > 0);
        var groupId = groups[0].GetProperty("id").GetInt32();

        // 2. Create Product Master with Attributes, Dimensions, VAT & Pricing
        var createRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, "/api/v1/products", "maker.pim", "Product Manager", new
        {
            code = "PIM-E2E-001",
            productCodeUser = "PIM-E2E-001",
            productType = "PRODUCT",
            name = "Cảm biến oxy OEM E2E",
            productNameEn = "OEM Oxygen Sensor E2E",
            groupId,
            uom = "cái",
            vatRateCode = "VAT10",
            costPrice = 450000m,
            salePrice = 850000m,
            weightGram = 350m,
            lengthCm = 15m,
            widthCm = 10m,
            heightCm = 8m,
            productOrigin = "Nhật Bản",
            productStd = "ISO 9001",
            description = "Cảm biến oxy chuẩn OEM cho luồng E2E",
            attributes = new[]
            {
                new { name = "Xuất xứ", value = "Nhật Bản" },
                new { name = "Bảo hành", value = "24 tháng" }
            }
        }));
        createRes.EnsureSuccessStatusCode();
        var createdJson = await createRes.Content.ReadFromJsonAsync<JsonElement>();
        var productId = createdJson.GetProperty("id").GetInt32();
        Assert.True(productId > 0);

        // 3. Upload & bind Media asset (1000x1000 SVG) to productCode, verify anonymous image delivery
        var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="1000"><rect width="1000" height="1000" fill="#0f766e"/></svg>""";
        var mediaRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, "/api/v1/media/upload", "maker.pim", "Product Manager", new
        {
            resourceType = "Images",
            folderPath = "/E2E/",
            fileName = "pim-e2e-001-hero.svg",
            textContent = svg,
            tags = "hero,shopee,website",
            assetCategory = "ProductHero",
            productCode = "PIM-E2E-001",
            description = "Ảnh đại diện chuẩn 1000x1000"
        }));
        mediaRes.EnsureSuccessStatusCode();
        var mediaJson = await mediaRes.Content.ReadFromJsonAsync<JsonElement>();
        var mediaId = mediaJson.GetProperty("id").GetInt32();
        var anonImgRes = await host.Client.GetAsync($"/api/v1/media/{mediaId}");
        Assert.Equal(HttpStatusCode.OK, anonImgRes.StatusCode);
        Assert.Equal("nosniff", anonImgRes.Headers.GetValues("X-Content-Type-Options").First());

        // 4. Workflow Draft -> Review (maker) -> Published (checker), verifying Maker-Checker guard
        var toReview = await host.Client.SendAsync(AuthReq(HttpMethod.Post, $"/api/v1/products/{productId}/workflow", "maker.pim", "Product Manager", new
        {
            targetStatus = "Review",
            note = "Trình duyệt sản phẩm E2E"
        }));
        toReview.EnsureSuccessStatusCode();

        var selfPublish = await host.Client.SendAsync(AuthReq(HttpMethod.Post, $"/api/v1/products/{productId}/workflow", "maker.pim", "Product Manager", new
        {
            targetStatus = "Published",
            note = "Tự duyệt"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, selfPublish.StatusCode);

        var publishRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, $"/api/v1/products/{productId}/workflow", "checker.pim", "Admin", new
        {
            targetStatus = "Published",
            note = "Phê duyệt ban hành v1"
        }));
        publishRes.EnsureSuccessStatusCode();
        var publishJson = await publishRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Published", publishJson.GetProperty("approvalStatus").GetString());

        // Lưu hồ sơ không được tự phát hành
        var bypass = await host.Client.SendAsync(AuthReq(HttpMethod.Post, "/api/v1/products", "maker.pim", "Product Manager", new
        {
            code = "PIM-E2E-BYPASS", name = "Tự phát hành", productGrpCode = "PHANH", approvalStatus = "Published"
        }));
        bypass.EnsureSuccessStatusCode();
        Assert.Equal("Draft", (await bypass.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("product").GetProperty("approvalStatus").GetString());

        // 5. Channel Readiness & Syndication Outbox Publish
        var readinessRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, "/api/v1/syndication/readiness?q=PIM-E2E-001", "checker.pim", "Admin"));
        readinessRes.EnsureSuccessStatusCode();
        var readinessJson = await readinessRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(readinessJson.GetProperty("items")[0].GetProperty("completenessScore").GetInt32() >= 80);

        var syncRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, "/api/v1/syndication/sync", "checker.pim", "Admin", new
        {
            productIds = new[] { productId },
            channels = new[] { "Website", "Shopee", "TikTokShop" }
        }));
        syncRes.EnsureSuccessStatusCode();
        var syncJson = await syncRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(syncJson.GetProperty("syncedCount").GetInt32() >= 1);

        var outboxRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, "/api/v1/syndication/outbox?limit=20", "checker.pim", "Admin"));
        outboxRes.EnsureSuccessStatusCode();
        var outboxStr = await outboxRes.Content.ReadAsStringAsync();
        Assert.Contains("PIM-E2E-001", outboxStr);

        // 6. Versioning: Update product -> Snapshot v2 -> Rollback to v1
        var updateRes = await host.Client.SendAsync(AuthReq(HttpMethod.Put, $"/api/v1/products/{productId}", "checker.pim", "Admin", new
        {
            code = "PIM-E2E-001",
            productCodeUser = "PIM-E2E-001",
            productType = "PRODUCT",
            name = "Cảm biến oxy OEM E2E v2",
            groupId,
            uom = "cái",
            vatRateCode = "VAT10",
            costPrice = 450000m,
            salePrice = 920000m,
            weightGram = 350m,
            attributes = new[] { new { name = "Xuất xứ", value = "Nhật Bản" } }
        }));
        updateRes.EnsureSuccessStatusCode();

        var snapRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, $"/api/v1/products/{productId}/snapshot", "checker.pim", "Admin", new
        {
            summary = "Bản cập nhật giá v2"
        }));
        snapRes.EnsureSuccessStatusCode();

        var versRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, $"/api/v1/products/{productId}/versions", "checker.pim", "Admin"));
        versRes.EnsureSuccessStatusCode();
        var versJson = await versRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(versJson.GetProperty("count").GetInt32() >= 2);

        var rollbackRes = await host.Client.SendAsync(AuthReq(HttpMethod.Post, $"/api/v1/products/{productId}/rollback/1", "checker.pim", "Admin"));
        rollbackRes.EnsureSuccessStatusCode();

        var reloaded = await (await host.Client.SendAsync(AuthReq(HttpMethod.Get, $"/api/v1/products/{productId}", "checker.pim", "Admin")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Cảm biến oxy OEM E2E", reloaded.GetProperty("name").GetString());
        Assert.Equal(850000m, reloaded.GetProperty("salePrice").GetDecimal());

        // 7. Real Binary Exports (Excel PK & PDF %PDF-)
        var xlsxRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, "/api/v1/export/pim.xlsx", "checker.pim", "Admin"));
        xlsxRes.EnsureSuccessStatusCode();
        var xlsxBytes = await xlsxRes.Content.ReadAsByteArrayAsync();
        Assert.True(xlsxBytes.Length > 500);
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]);

        var pdfRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, "/api/v1/export/pim.pdf", "checker.pim", "Admin"));
        pdfRes.EnsureSuccessStatusCode();
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 5));

        var specPdfRes = await host.Client.SendAsync(AuthReq(HttpMethod.Get, $"/api/v1/export/products/{productId}/spec.pdf", "checker.pim", "Admin"));
        specPdfRes.EnsureSuccessStatusCode();
        var specPdfBytes = await specPdfRes.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(specPdfBytes, 0, 5));
    }
}
