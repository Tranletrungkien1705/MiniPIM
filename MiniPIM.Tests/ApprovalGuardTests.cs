using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MiniPIM.Endpoints;
using Xunit;

namespace MiniPIM.Tests;

/// <summary>Ba luật tối thiểu khi duyệt hồ sơ: có vai trò nghiệp vụ, không tự duyệt, không duyệt hai cấp liền nhau.</summary>
public sealed class ApprovalGuardTests : IAsyncLifetime
{
    private const string Url = "/api/v1/approval-matrix";
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"duyet_{Guid.NewGuid():N}.db");
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddScoped<MiniPIM.Data.ITenantContext, MiniPIM.Data.TenantContext>();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Test").AddCookie("Test");
        builder.Services.AddAuthorization();
        _app = builder.Build();
        _app.Use((ctx, next) =>
        {
            var who = ctx.Request.Headers["X-Who"].ToString();
            var role = ctx.Request.Headers["X-Role"].ToString();
            var claims = new List<Claim> { new("sub", who), new("name", "Tên trùng nhau"), new("email", who + "@x.vn") };
            if (role != "") claims.Add(new("role", role));
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", "name", "role"));
            return next();
        });
        _app.UseAuthorization();
        _app.MapApprovalMatrixEndpoints($"Data Source={_db}");
        await _app.StartAsync();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<(HttpStatusCode Code, JsonElement Body)> Post(string who, string role, string path, object body)
    {
        using var http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
        http.DefaultRequestHeaders.Add("X-Who", who);
        if (role != "") http.DefaultRequestHeaders.Add("X-Role", role);
        using var res = await http.PostAsJsonAsync(Url + path, body);
        return (res.StatusCode, await res.Content.ReadFromJsonAsync<JsonElement>());
    }

    private async Task<long> NewRequest(string maker)
    {
        var rule = await Post("chu", "Admin", "/rules", new
        {
            ruleCode = "THU-BA-CAP", docType = "THU_DUYET", name = "Ba cấp", minAmount = 0m, slaHours = 8, escalateToRole = "Cấp trên", isActive = true,
            steps = new[] { 1, 2, 3 }.Select(i => new { level = i, role = "Cấp " + i, approverName = "Người " + i, slaHours = 4 })
        });
        Assert.True(rule.Code is HttpStatusCode.OK or HttpStatusCode.Conflict, rule.Code.ToString()); // gọi lần hai: trùng mã, báo 409
        var (code, body) = await Post(maker, "Sales", "/requests", new { docType = "THU_DUYET", title = "Hồ sơ thử", amount = 1000m });
        Assert.Equal(HttpStatusCode.OK, code);
        Assert.Equal(3, body.GetProperty("item").GetProperty("totalLevels").GetInt32());
        return body.GetProperty("item").GetProperty("id").GetInt64();
    }

    private Task<(HttpStatusCode Code, JsonElement Body)> Decide(long id, string who, string role, string action = "approve") =>
        Post(who, role, $"/requests/{id}/decide", new { action, comment = "Thử" });

    [Fact]
    public async Task NguoiLap_KhongTuDuyet_QuanTriDuyetThayThiGhiRo()
    {
        var id = await NewRequest("lan");
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(id, "lan", "Sales")).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("lan", "Sales", "/requests/batch-approve", new { ids = new[] { id } })).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(id, "minh", "Sales")).Code);

        var own = await NewRequest("chu");
        var (code, body) = await Decide(own, "chu", "Admin");
        Assert.Equal(HttpStatusCode.OK, code);
        Assert.Contains("Quản trị viên duyệt thay", body.GetProperty("item").GetProperty("lastDecisionNote").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("User")]
    [InlineData("Viewer")]
    public async Task ChuaCoVaiNghiepVu_KhongDuocDuyetHayTuChoi(string role)
    {
        var id = await NewRequest("lan");
        foreach (var action in new[] { "approve", "reject", "escalate" })
            Assert.Equal(HttpStatusCode.Forbidden, (await Decide(id, "minh", role, action)).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post("minh", role, "/requests/batch-approve", new { ids = new[] { id } })).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(id, "minh", "Sales", "reject")).Code);
    }

    [Fact]
    public async Task MotNguoi_KhongDuyetHaiCapLienTiep_TruQuanTri()
    {
        var id = await NewRequest("lan");
        Assert.Equal(HttpStatusCode.OK, (await Decide(id, "minh", "Sales")).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(id, "minh", "Sales")).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(id, "hoa", "Sales")).Code);
        Assert.Equal("Approved", (await Decide(id, "minh", "Sales")).Body.GetProperty("item").GetProperty("status").GetString());

        id = await NewRequest("lan");
        Assert.Equal(HttpStatusCode.OK, (await Decide(id, "chu", "Admin")).Code);
        Assert.Contains("Quản trị viên duyệt thay", (await Decide(id, "chu", "Admin")).Body.GetProperty("item").GetProperty("lastDecisionNote").GetString());
    }
}
