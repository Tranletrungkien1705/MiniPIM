using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniPIM.Data;
using MiniPIM.Endpoints;
using MiniPIM.Models;
using MiniPIM.Services;
using Serilog;
using VinaCore.Core.Auth;
using VinaCore.Core.Consent;
using VinaCore.Core.Copilot;

PimUnicodeFontResolver.EnsureRegistered();
JwtSecurityTokenHandler.DefaultMapInboundClaims = false;   // giữ claim gốc (role/name/tenant) từ MiniSSO
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
FleetObs.ConfigureLogger("minipim");

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("PORT") ?? "8080"}");

var conn = Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=minipim.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (DbUtil.IsPostgres(conn)) o.UseNpgsql(DbUtil.ToNpgsql(conn));
    else o.UseSqlite(conn);
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IAuditTrailService, AuditTrailService>();
builder.Services.AddScoped<IMediaConnectorService, MediaConnectorService>();
builder.Services.AddScoped<IPlatformPortalService, PlatformPortalService>();
builder.Services.AddScoped<IPimExportService, PimExportService>();
builder.Services.AddMiniPimVinaPlatform(conn);
builder.Services.AddHttpClient();
// SSO chung: tin token do MiniSSO cấp (OIDC RS256). Authority tự nạp discovery + JWKS.
var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY");
if (string.IsNullOrWhiteSpace(ssoAuthority))
{
    if (builder.Environment.IsDevelopment()) ssoAuthority = "http://localhost:5099";
    else throw new InvalidOperationException("Thiếu biến môi trường SSO_AUTHORITY (bắt buộc ở Production).");
}
ssoAuthority = ssoAuthority.TrimEnd('/');
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? string.Empty;   // bắt buộc cấu hình qua biến môi trường SSO_CLIENT_SECRET
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.Authority = ssoAuthority;
    o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = ssoAuthority,
        ValidateAudience = false, ValidateLifetime = true, NameClaimType = "name", RoleClaimType = "role"
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                ctx.Token = cookieToken;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(o =>
{
    // Mặc định khóa toàn bộ endpoint; chỉ route gắn .AllowAnonymous() mới mở.
    o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build();
});
builder.Services.AddFleetObs();
builder.Services.AddControllers(o =>
{
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(
        new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
});

var app = builder.Build();
var forwardedOpts = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedOpts.KnownNetworks.Clear();
forwardedOpts.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOpts);

// Seed DB bất đồng bộ ở nền để /healthz phản hồi 200 OK tức thì khi cold-start Render
var seedTask = Task.Run(async () =>
{
    try
    {
        await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(conn, "minipim");
        using var scope = app.Services.CreateScope();
        await Seeder.SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
    catch (Exception ex)
    {
        Log.Error(ex, "Background database seed failed");
    }
});

app.UseFleetObs();
FleetObs.ReportLicense(ssoAuthority, "minipim");
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseVinaSsoSilentRefresh();
app.UseAuthentication();
app.UseAuthorization();
app.Use(MiniPIM.Services.AccessRules.Run);

// Đang nạp dữ liệu lần đầu thì API chờ, không trả danh sách rỗng khiến màn hình hiện "0 sản phẩm".
app.Use(async (ctx, next) =>
{
    if (!seedTask.IsCompleted && ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/auth"))
        try { await seedTask.WaitAsync(TimeSpan.FromSeconds(25), ctx.RequestAborted); }
        catch (TimeoutException) { Log.Warning("Nạp dữ liệu lần đầu quá 25 giây, vẫn phục vụ yêu cầu."); }
    await next();
});

// Tạo tổ chức chỉ dành cho quản trị viên.
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Path.StartsWithSegments("/api/orgs")
        && !ctx.User.FindAll("role").Any(c => c.Value.ToUpperInvariant() is "ADMIN" or "SUPERADMIN" or "SYSTEMTENANTADMIN"))
    {
        ctx.Response.StatusCode = ctx.User.Identity?.IsAuthenticated == true ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(new { error = "Chỉ quản trị viên được tạo tổ chức." });
        return;
    }
    await next();
});

// SSO chung: endpoint xác thực bằng token MiniSSO (đăng nhập 1 lần dùng chung fleet).
app.MapGet("/api/whoami", (ClaimsPrincipal u) => Results.Ok(new
{
    app = "minipim",
    sub = u.FindFirst("sub")?.Value, name = u.Identity?.Name ?? u.FindFirst("name")?.Value,
    email = u.FindFirst("email")?.Value, tenant = u.FindFirst("tenant")?.Value,
    roles = u.FindAll("role").Select(c => c.Value)
})).RequireAuthorization();

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    o.LegacyPasswordClientSecret = ssoClientSecret;
});

app.Use(async (ctx, next) =>
{
    var key = ctx.Request.Headers["X-Api-Key"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(key)) ctx.Request.Cookies.TryGetValue(TenantContext.CookieName, out key);
    if (!string.IsNullOrWhiteSpace(key))
    {
        using var lookup = app.Services.CreateScope();
        var ldb = lookup.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await ldb.Orgs.FirstOrDefaultAsync(o => o.ApiKey == key);
        if (org != null) ctx.RequestServices.GetRequiredService<ITenantContext>().OrgId = org.Id;
    }
    await next();
});
app.Use(MiniPIM.Services.SessionTenant.InvokeAsync);

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.Equals("/index.html", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Response.Redirect("/" + ctx.Request.QueryString.Value, permanent: true);
        return;
    }
    await next();
});
app.MapGet("/healthz", () => "ok").AllowAnonymous();
app.MapGet("/health", () => "ok").AllowAnonymous();

// Catalog API — cấp danh mục sản phẩm chuẩn cho MiniDMS/MiniWMS/MiniStamp.
app.MapGet("/api/products", async (string? q, IProductService svc) =>
{
    var list = await svc.ProductsAsync(q, null);
    return Results.Ok(list.Where(p => p.Status == ProductStatus.Active).Select(p => new
    {
        p.Code, p.Name, group = p.Group?.Name, p.Uom, p.Barcode, p.CostPrice, p.SalePrice
    }));
});
app.MapGet("/api/products/{code}", async (string code, IProductService svc) =>
{
    var p = await svc.GetByCodeAsync(code);
    return p is null ? Results.NotFound() : Results.Ok(new
    {
        p.Code, p.Name, group = p.Group?.Name, p.Uom, p.Barcode, p.CostPrice, p.SalePrice, p.Description,
        attributes = p.Attributes.Select(a => new { a.Name, a.Value }),
        bom = p.Bom.Select(x => new { x.ComponentCode, x.ComponentName, x.Quantity, x.Uom })
    });
});

app.MapPost("/api/orgs/register", async (RegisterOrgDto dto, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Name)) return Results.BadRequest(new { error = "Cần Name." });
    var org = new Org { Name = dto.Name.Trim(), ApiKey = "pim_" + Guid.NewGuid().ToString("N") };
    db.Orgs.Add(org);
    await db.SaveChangesAsync();
    return Results.Ok(new { orgId = org.Id, apiKey = org.ApiKey });
}).RequireAuthorization(p => p.RequireRole("Admin", "SuperAdmin"));

// Import nhóm sản phẩm thật (dedupe theo Code)
app.MapPost("/api/import/groups", async (List<ImportGroupDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Groups.Where(g => g.OrgId == orgId).Select(g => g.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        if (existCodes.Contains(row.Code.Trim())) { skipped++; continue; }
        db.Groups.Add(new ProductGroup { OrgId = orgId, Code = row.Code.Trim(), Name = row.Name?.Trim() ?? row.Code.Trim() });
        existCodes.Add(row.Code.Trim()); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
}).RequireAuthorization();

// Import sản phẩm thật từ DB nguồn (dedupe theo Code)
app.MapPost("/api/import/products", async (List<ImportProdDto> rows, AppDbContext db, ITenantContext tc) =>
{
    if (rows == null || rows.Count == 0) return Results.BadRequest(new { error = "Không có dữ liệu." });
    int added = 0, skipped = 0;
    var orgId = tc.OrgId;
    var existCodes = db.Products.Where(p => p.OrgId == orgId).Select(p => p.Code).ToHashSet();
    foreach (var row in rows)
    {
        if (string.IsNullOrWhiteSpace(row.Code)) { skipped++; continue; }
        var code = row.Code.Trim();
        if (existCodes.Contains(code) || row.CostPrice < 0 || row.SalePrice < 0) { skipped++; continue; }
        int? groupId = null;
        if (!string.IsNullOrWhiteSpace(row.GroupCode))
        {
            var grp = db.Groups.FirstOrDefault(g => g.OrgId == orgId && g.Code == row.GroupCode.Trim());
            groupId = grp?.Id;
        }
        db.Products.Add(new Product
        {
            OrgId = orgId, Code = code, Name = row.Name?.Trim() ?? code,
            GroupId = groupId, Uom = row.Uom?.Trim() ?? "cái",
            CostPrice = row.CostPrice, SalePrice = row.SalePrice,
            Status = ProductStatus.Active, UpdatedAt = DateTime.Now
        });
        existCodes.Add(code); added++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { added, skipped, total = added + skipped });
}).RequireAuthorization();

app.MapPost("/api/v1/auth/workspace-session", (
    PimWorkspaceReq req,
    HttpContext http,
    IDataProtectionProvider dp) =>
{
    // Ngoài Development không cho tự khai vai trò: chỉ trả vai trò thật của phiên SSO.
    if (!app.Environment.IsDevelopment())
    {
        var actor = PimActorAuth.ResolveActor(http);
        return Results.Ok(new { ok = true, userId = actor.UserId, fullName = actor.FullName, roles = actor.Roles });
    }
    var role = string.IsNullOrWhiteSpace(req.Role) ? "Product Manager" : req.Role.Trim();
    var userId = string.IsNullOrWhiteSpace(req.UserId) ? $"pim-{role.ToLowerInvariant().Replace(" ", "-")}" : req.UserId.Trim();
    var fullName = string.IsNullOrWhiteSpace(req.FullName) ? $"Chuyên viên {role}" : req.FullName.Trim();
    var token = PimActorAuth.ProtectSessionCookie(dp, userId, req.Email, fullName, role);
    http.Response.Cookies.Append(PimActorAuth.SessionCookieName, token, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = http.Request.IsHttps,
        Path = "/",
        Expires = DateTimeOffset.UtcNow.AddHours(12)
    });
    return Results.Ok(new { ok = true, userId, fullName, role, roles = PimActorAuth.MapRole(role) });
}).AllowAnonymous();

app.MapControllers();
app.MapApprovalMatrixEndpoints(conn);
app.MapVinaConsentEndpoints();
app.MapVinaCopilotEndpoints("/api/v1/copilot", PimActorAuth.ResolveActor);
app.MapFallbackToFile("index.html").AllowAnonymous();
app.Run();

record RegisterOrgDto(string Name);
record ImportGroupDto(string? Code, string? Name);
record ImportProdDto(string? Code, string? Name, string? GroupCode, string? Uom, decimal CostPrice, decimal SalePrice);
record PimWorkspaceReq(string? UserId, string? Email, string? FullName, string? Role);
