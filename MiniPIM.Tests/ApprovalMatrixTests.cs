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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniPIM.Endpoints;
using Xunit;

namespace MiniPIM.Tests;

public sealed class ApprovalMatrixTests
{
    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim("sub", "pim-admin"),
                new Claim("name", "Nguyễn Thu Hà"),
                new Claim("role", "Admin")
            }, "TestScheme", "name", "role");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "TestScheme")));
        }
    }

    private sealed class MatrixTestHost : IAsyncDisposable
    {
        private readonly string _dbPath;
        public WebApplication App { get; }
        public HttpClient Client { get; }

        private MatrixTestHost(string dbPath, WebApplication app, HttpClient client)
        {
            _dbPath = dbPath;
            App = app;
            Client = client;
        }

        public static async Task<MatrixTestHost> CreateAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"mpim_matrix_{Guid.NewGuid():N}.db");
            var connStr = $"Data Source={dbPath}";

            var builder = WebApplication.CreateBuilder();
            builder.Services.AddScoped<MiniPIM.Data.ITenantContext, MiniPIM.Data.TenantContext>();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddAuthentication("TestScheme")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("TestScheme", _ => { });
            builder.Services.AddAuthorization();

            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapApprovalMatrixEndpoints(connStr);
            await app.StartAsync();

            var addr = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var client = new HttpClient { BaseAddress = new Uri(addr) };
            return new MatrixTestHost(dbPath, app, client);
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

    [Fact]
    public async Task ApprovalMatrix_EndToEnd_Rules_Escalation_BatchApprove_And_AuditDiff()
    {
        await using var host = await MatrixTestHost.CreateAsync();

        var rulesRes = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/approval-matrix/rules");
        Assert.True(rulesRes.GetProperty("total").GetInt32() >= 5);

        // Create & Update rule
        var createRuleRes = await host.Client.PostAsJsonAsync("/api/v1/approval-matrix/rules", new
        {
            ruleCode = "PIM-TEST-BOM",
            docType = "BOM_MULTI",
            name = "Quy tắc BOM đa dòng kiểm thử",
            minAmount = 10_000_000m,
            maxAmount = 200_000_000m,
            slaHours = 8,
            escalateToRole = "Giám đốc Sản phẩm",
            delegateFrom = "Đỗ Khánh Linh",
            delegateTo = "Vũ Minh Khôi",
            delegateUntilUtc = DateTime.UtcNow.AddDays(3).ToString("O"),
            delegateReason = "Nghỉ phép",
            isActive = true,
            steps = new[]
            {
                new { level = 1, role = "Kỹ sư Sản phẩm", approverName = "Vũ Minh Khôi", slaHours = 4 },
                new { level = 2, role = "Trưởng phòng R&D", approverName = "Đỗ Khánh Linh", slaHours = 8 }
            }
        });
        Assert.Equal(HttpStatusCode.OK, createRuleRes.StatusCode);
        var ruleId = (await createRuleRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("item").GetProperty("id").GetInt64();

        var putRes = await host.Client.PutAsJsonAsync($"/api/v1/approval-matrix/rules/{ruleId}", new
        {
            ruleCode = "PIM-TEST-BOM",
            docType = "BOM_MULTI",
            name = "Quy tắc BOM đa dòng đã sửa",
            minAmount = 10_000_000m,
            maxAmount = 250_000_000m,
            slaHours = 6,
            escalateToRole = "Tổng Giám đốc",
            isActive = true,
            steps = new[]
            {
                new { level = 1, role = "Kỹ sư Sản phẩm", approverName = "Vũ Minh Khôi", slaHours = 6 }
            }
        });
        Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);

        // Filter overdue requests
        var overdueRes = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/approval-matrix/requests?overdueOnly=true");
        Assert.True(overdueRes.GetProperty("total").GetInt32() >= 1);

        // Escalate and verify audit diff
        var firstReqId = overdueRes.GetProperty("items")[0].GetProperty("id").GetInt64();
        var escRes = await host.Client.PostAsJsonAsync($"/api/v1/approval-matrix/requests/{firstReqId}/decide", new
        {
            action = "escalate",
            comment = "Leo thang do quá hạn SLA kiểm duyệt"
        });
        Assert.Equal(HttpStatusCode.OK, escRes.StatusCode);
        Assert.Equal("Escalated", (await escRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("item").GetProperty("status").GetString());

        var audit = await host.Client.GetFromJsonAsync<JsonElement>($"/api/v1/approval-matrix/requests/{firstReqId}/audit");
        Assert.True(audit.GetProperty("entries").GetArrayLength() >= 2);
        Assert.Equal("Escalated", audit.GetProperty("entries")[0].GetProperty("after").GetProperty("status").GetString());

        // Atomic batch approve
        var pending = await host.Client.GetFromJsonAsync<JsonElement>("/api/v1/approval-matrix/requests?status=Pending");
        var ids = pending.GetProperty("items").EnumerateArray().Take(2).Select(x => x.GetProperty("id").GetInt64()).ToList();
        var batchRes = await host.Client.PostAsJsonAsync("/api/v1/approval-matrix/requests/batch-approve", new
        {
            ids,
            comment = "Phê duyệt hàng loạt PIM"
        });
        Assert.Equal(HttpStatusCode.OK, batchRes.StatusCode);
        Assert.Equal(ids.Count, (await batchRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("approvedCount").GetInt32());
    }
}
