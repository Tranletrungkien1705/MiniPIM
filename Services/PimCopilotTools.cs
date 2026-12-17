using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using VinaCore.Core;
using VinaCore.Core.Copilot;

namespace MiniPIM.Services;

public static class PimPlatformRegistration
{
    public static IServiceCollection AddMiniPimVinaPlatform(this IServiceCollection services, string connectionString)
    {
        services.AddDataProtection();
        services.AddSingleton<IVinaCopilotTool, PimCheckSkuSyndicationReadinessTool>();
        services.AddSingleton<IVinaCopilotTool, PimSearchProductsAndBomTool>();
        services.AddSingleton<IVinaCopilotTool, PimCreateProductDraftTool>();
        services.AddSingleton<IVinaCopilotTool, PimGetDamAndCatalogKpiTool>();

        services.AddVinaCorePlatform(opts =>
        {
            opts.ConnectionString = connectionString;
            opts.SystemCode = "MiniPIM";
            opts.Persona = new VinaCopilotPersona(
                BotName: "PimCopilot",
                SystemCode: "MiniPIM",
                RoleTitle: "Trợ lý Product Manager, Merchandising & Catalog",
                WelcomeMessage: "Xin chào! Tôi là PimCopilot — trợ lý quản trị danh mục sản phẩm MiniPIM. Tôi hỗ trợ kiểm tra độ sẵn sàng phân phối đa kênh (Shopee/TikTok/Website), tra cứu SKU & giá vốn BOM đa cấp, thống kê DAM & KPI Catalog, hoặc tạo sản phẩm nháp mới (luôn có Thẻ Xác Nhận trước khi ghi DB).",
                SuggestedPrompts:
                [
                    "Thống kê DAM và KPI độ phủ Catalog hiện tại",
                    "Kiểm tra độ sẵn sàng phân phối đa kênh Shopee và Website",
                    "Tra cứu SKU và định mức BOM cuộn giá vốn",
                    "Tạo sản phẩm nháp mới Bộ lọc gió cabin mã PT-LOC-TEST giá bán 350000"
                ],
                SystemInstruction: "Luôn gọi tool nghiệp vụ MiniPIM để kiểm tra syndication readiness, tra cứu SKU/BOM roll-up, thống kê DAM/Catalog KPI hoặc chuẩn bị sản phẩm nháp (yêu cầu Confirm Card).");
            opts.ResolveActor = PimActorAuth.ResolveActor;
        });

        return services;
    }
}

public static partial class PimActorAuth
{
    public const string SessionCookieName = "vc_pim_session";
    private const string SessionPurpose = "MiniPIM.WorkspaceSession.v1";

    private sealed record PimWorkspaceSession(string UserId, string? Email, string FullName, string Role, long Exp);

    public static CopilotActorContext ResolveActor(HttpContext http)
    {
        var tenantId = http.RequestServices.GetService<ITenantContext>()?.OrgId.ToString()
            ?? TenantContext.DefaultOrgId.ToString();

        var user = http.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var uid = user.FindFirstValue("sub")
                ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("email")
                ?? user.Identity.Name
                ?? "authenticated-user";
            var email = user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email);
            var fullName = user.FindFirstValue("name") ?? user.FindFirstValue(ClaimTypes.Name) ?? email ?? uid;
            var rawRoles = user.FindAll(ClaimTypes.Role)
                .Concat(user.FindAll("role"))
                .Concat(user.FindAll("roles"))
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var mappedRoles = rawRoles.Count > 0
                ? rawRoles.SelectMany(MapRole).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : ["Merchandising"];

            return new CopilotActorContext(
                UserId: uid,
                Email: email,
                FullName: fullName,
                Roles: mappedRoles,
                TenantId: tenantId,
                IpAddress: http.Connection.RemoteIpAddress?.ToString());
        }

        if (http.Request.Cookies.TryGetValue(SessionCookieName, out var token) && !string.IsNullOrWhiteSpace(token))
        {
            try
            {
                var dp = http.RequestServices.GetService<IDataProtectionProvider>()
                    ?? DataProtectionProvider.Create("MiniPIM");
                var json = dp.CreateProtector(SessionPurpose).Unprotect(token);
                var payload = JsonSerializer.Deserialize<PimWorkspaceSession>(json);
                if (payload is not null && payload.Exp > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                {
                    return new CopilotActorContext(
                        UserId: payload.UserId,
                        Email: payload.Email,
                        FullName: payload.FullName,
                        Roles: MapRole(payload.Role),
                        TenantId: tenantId,
                        IpAddress: http.Connection.RemoteIpAddress?.ToString());
                }
            }
            catch (Exception ex)
            {
                // Ignore invalid or expired session cookie
                Console.Error.WriteLine($"[MiniPIM] Session cookie parse skipped ({ex.GetType().Name})");
            }
        }

        return new CopilotActorContext(
            UserId: "guest",
            Email: null,
            FullName: "Khách truy cập",
            Roles: ["Guest"],
            TenantId: tenantId,
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    }

    public static string ProtectSessionCookie(IDataProtectionProvider provider, string userId, string? email, string fullName, string role)
    {
        var payload = new PimWorkspaceSession(
            userId,
            email,
            fullName,
            role,
            DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds());
        return provider.CreateProtector(SessionPurpose).Protect(JsonSerializer.Serialize(payload));
    }

    public static IReadOnlyList<string> MapRole(string? role) => (role ?? "").Trim().ToLowerInvariant() switch
    {
        "admin" => ["Admin", "Product Manager", "Merchandising"],
        "product manager" or "productmanager" or "pm" => ["Product Manager", "Merchandising"],
        "merchandising" or "merch" => ["Merchandising"],
        _ => ["Guest"]
    };
}

internal static partial class PimToolHelpers
{
    public static void ApplyTenant(IServiceScope scope, CopilotActorContext actor)
    {
        if (Guid.TryParse(actor.TenantId, out var orgId))
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId = orgId;
        }
    }

    public static string Arg(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null)
            {
                var s = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        return string.Empty;
    }

    public static decimal? ArgDecimal(IReadOnlyDictionary<string, object?> args, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (args.TryGetValue(k, out var val) && val is not null &&
                decimal.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var num) && num >= 0)
            {
                return num;
            }
        }
        return null;
    }

    public static string? ExtractSkuCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = SkuCodeRegex().Match(raw);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    public static string ResolveSkuCode(IReadOnlyDictionary<string, object?> args, string query)
    {
        var code = Arg(args, "code", "sku");
        var fromQuery = ExtractSkuCode(query);
        if (!string.IsNullOrWhiteSpace(fromQuery) &&
            (string.IsNullOrWhiteSpace(code) || fromQuery.StartsWith(code + "-", StringComparison.OrdinalIgnoreCase) || fromQuery.StartsWith(code + "_", StringComparison.OrdinalIgnoreCase)))
        {
            return fromQuery;
        }
        return code;
    }

    public static string? StripGenericSearchNoise(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var sku = ExtractSkuCode(query);
        if (!string.IsNullOrWhiteSpace(sku)) return sku;

        var norm = VinaVietnameseIntentRouter.Normalize(query);
        string[] genericPhrases =
        [
            "syndication", "san sang", "kenh ban", "da kenh", "shopee", "tiktok", "lazada",
            "tra cuu sku", "tra cuu san pham", "tim san pham", "dinh muc bom", "gia von", "roll-up", "rollup"
        ];
        if (genericPhrases.Any(p => norm.Contains(p, StringComparison.Ordinal)) && !norm.Any(char.IsDigit))
        {
            return null;
        }
        return query.Trim();
    }

    public static decimal? ExtractPriceAfterKeyword(string prompt, string keywordRegex)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return null;
        var rx = new Regex($@"(?:{keywordRegex})\s*[:=]?\s*(\d[\d\.,_]*)\s*(k|tr|trieu|d|đ|vnd)?", RegexOptions.IgnoreCase);
        var m = rx.Match(prompt);
        if (!m.Success) return null;
        var digits = m.Groups[1].Value.Replace(".", "").Replace(",", "").Replace("_", "");
        if (!decimal.TryParse(digits, NumberStyles.Number, CultureInfo.InvariantCulture, out var val)) return null;
        var suffix = m.Groups[2].Value.ToLowerInvariant();
        if (suffix == "k") val *= 1_000m;
        else if (suffix is "tr" or "trieu") val *= 1_000_000m;
        return val;
    }

    public static string ExtractProductName(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return "Sản phẩm nháp PIM";
        var cleaned = CleanPromptPrefixRegex().Replace(prompt.Trim(), "").Trim();
        cleaned = TrailingPriceOrCodeRegex().Replace(cleaned, "").Trim(' ', ',', '.', '-', ':');
        return string.IsNullOrWhiteSpace(cleaned) ? "Sản phẩm nháp PIM" : cleaned;
    }

    [GeneratedRegex(@"\b(?:PT|SP|DV|CB)[-_][A-Z0-9_-]{2,20}\b", RegexOptions.IgnoreCase)]
    private static partial Regex SkuCodeRegex();

    [GeneratedRegex(@"^(?:tạo|tao|thêm|them|lên|len)\s+(?:sản phẩm|san pham|sku)\s*(?:nháp|nhap|mới|moi)?\s*", RegexOptions.IgnoreCase)]
    private static partial Regex CleanPromptPrefixRegex();

    [GeneratedRegex(@"\s*(?:mã|ma|sku|giá bán|gia ban|giá vốn|gia von|giá mua|gia mua)\s*[:=]?\s*[\w\-\.,]+.*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingPriceOrCodeRegex();
}

public sealed class PimCheckSkuSyndicationReadinessTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "check_sku_syndication_readiness";
    public string DisplayName => "Kiểm tra sẵn sàng phân phối đa kênh (Syndication)";
    public string Description => "Đánh giá điểm hoàn thiện dữ liệu và các trường còn thiếu của SKU cho Shopee, TikTokShop, Lazada, Website, MiniDMS, MiniWMS và QinvoiceLite.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Product Manager", "Merchandising", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("code", "string", "Mã SKU cần kiểm tra (tùy chọn)", false),
        new("query", "string", "Tên sản phẩm hoặc kênh bán cần kiểm tra", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["syndication", "san sang", "kenh ban", "do san sang", "phan phoi da kenh", "shopee", "tiktok", "lazada", "readiness", "thieu truong"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        PimToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = PimToolHelpers.Arg(arguments, "query", "keyword");
        var code = PimToolHelpers.ResolveSkuCode(arguments, query);
        var filter = !string.IsNullOrWhiteSpace(code) ? code : PimToolHelpers.StripGenericSearchNoise(query);

        var productsQuery = db.Products.AsNoTracking()
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Variants)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter))
        {
            var kw = filter.Trim();
            productsQuery = productsQuery.Where(p =>
                EF.Functions.Like(p.Code, $"%{kw}%") ||
                EF.Functions.Like(p.Name, $"%{kw}%"));
        }

        var products = await productsQuery.OrderBy(p => p.Code).Take(12).AsNoTracking().ToListAsync(ct);
        var channelConfigs = (await db.MstChannels.AsNoTracking().ToListAsync(ct))
            .ToDictionary(c => c.ChannelCode, c => c, StringComparer.OrdinalIgnoreCase);
        var mediaByProduct = (await db.MediaAssets.AsNoTracking().Where(m => !m.IsFolder && m.ProductCode != null).ToListAsync(ct))
            .GroupBy(m => m.ProductCode!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var latestLogs = await db.ChannelSyncLogs.AsNoTracking()
            .OrderByDescending(l => l.SyncedAtUtc)
            .ToListAsync(ct);
        var latestByKey = latestLogs
            .GroupBy(l => $"{l.ProductCode}::{l.ChannelCode}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var rows = new List<IReadOnlyList<string>>();
        int readyAllCount = 0;

        foreach (var p in products)
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            mediaByProduct.TryGetValue(p.Code, out var skuMedia);
            var evals = ProductCenterBiz.TargetSyndicationChannels.ToDictionary(
                ch => ch,
                ch => ProductCenterBiz.EvaluateChannelReadiness(p, comp, ch, latestByKey, channelConfigs.GetValueOrDefault(ch), skuMedia));

            var readyCount = evals.Values.Count(e => e.Ready);
            if (readyCount == ProductCenterBiz.TargetSyndicationChannels.Length) readyAllCount++;

            var missingSummary = comp.MissingFields.Count > 0
                ? string.Join(", ", comp.MissingFields.Take(3))
                : "Đủ dữ liệu chuẩn";

            rows.Add([
                p.Code,
                p.Name,
                $"{comp.Score}%",
                p.ApprovalStatus,
                $"{readyCount}/{ProductCenterBiz.TargetSyndicationChannels.Length} kênh",
                missingSummary
            ]);
        }

        return new CopilotToolResult(
            Summary: products.Count > 0
                ? $"Đã đánh giá {products.Count} SKU qua {ProductCenterBiz.TargetSyndicationChannels.Length} kênh phân phối ({readyAllCount} SKU đạt chuẩn toàn kênh)."
                : $"Không tìm thấy SKU khớp từ khóa '{filter}'.",
            Table: rows.Count > 0
                ? new CopilotTableData("Ma trận sẵn sàng phân phối đa kênh", ["SKU", "Tên sản phẩm", "Hoàn thiện", "Duyệt", "Kênh đạt", "Trường thiếu"], rows)
                : null,
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel PIM", "xlsx", "/api/v1/export/pim.xlsx"),
                new CopilotExportLink("In PDF Catalog", "pdf", "/api/v1/export/pim.pdf")
            ],
            EntityCode: products.FirstOrDefault()?.Code);
    }
}

public sealed class PimSearchProductsAndBomTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "search_products_and_bom";
    public string DisplayName => "Tra cứu sản phẩm & Giá vốn BOM đa cấp";
    public string Description => "Tìm kiếm SKU theo mã/tên/nhóm hàng và tính cuộn giá vốn định mức BOM đa cấp kèm biên lợi nhuận.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Product Manager", "Merchandising", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("code", "string", "Mã SKU cần tra cứu (tùy chọn)", false),
        new("query", "string", "Từ khóa tên sản phẩm hoặc thành phần BOM", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["tra cuu sku", "tra cuu san pham", "tim san pham", "tim sku", "bom", "dinh muc", "roll-up", "rollup", "gia von", "bien loi nhuan"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        PimToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = PimToolHelpers.Arg(arguments, "query", "keyword");
        var code = PimToolHelpers.ResolveSkuCode(arguments, query);
        var filter = !string.IsNullOrWhiteSpace(code) ? code : PimToolHelpers.StripGenericSearchNoise(query);

        var allProducts = await db.Products.AsNoTracking()
            .Include(p => p.Group)
            .Include(p => p.Bom)
            .Include(p => p.Units)
            .OrderBy(p => p.Code)
            .ToListAsync(ct);

        var prodByCode = allProducts.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);

        IEnumerable<Product> matched = allProducts;
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var kw = filter.Trim();
            matched = allProducts
                .Where(p =>
                    p.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                    (p.Group?.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    p.Bom.Any(b => b.ComponentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) || b.ComponentName.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(p => p.Code.Equals(kw, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(p => p.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(kw, StringComparison.OrdinalIgnoreCase))
                .ThenBy(p => p.Code);
        }
        else
        {
            matched = allProducts.OrderByDescending(p => p.Bom.Count).ThenBy(p => p.Code);
        }

        var selected = matched.Take(10).ToList();
        var rows = new List<IReadOnlyList<string>>();

        foreach (var p in selected)
        {
            var rollup = ProductCenterBiz.ComputeMultiLevelBomRollup(p.Code, prodByCode);
            var effectiveCost = rollup.RolledUpCost > 0 ? rollup.RolledUpCost : p.CostPrice;
            var costLabel = rollup.RolledUpCost > 0
                ? $"{rollup.RolledUpCost:N0}đ (BOM {rollup.MaxDepth} tầng)"
                : $"{p.CostPrice:N0}đ";

            rows.Add([
                p.Code,
                p.Name,
                p.ProductType,
                costLabel,
                $"{p.SalePrice:N0}đ",
                $"{rollup.MarginPct:N1}%{(rollup.MarginErosionAlert ? " ⚠" : "")}",
                $"{p.Bom.Count} dòng"
            ]);
        }

        return new CopilotToolResult(
            Summary: selected.Count > 0
                ? $"Tìm thấy {selected.Count} SKU phù hợp (trên tổng {allProducts.Count} SKU). Đã tính cuộn giá vốn BOM đa cấp và biên lợi nhuận."
                : $"Không tìm thấy SKU hoặc định mức BOM khớp '{filter}'.",
            Table: rows.Count > 0
                ? new CopilotTableData("Tra cứu SKU & Cuộn giá vốn BOM", ["SKU", "Tên hàng hóa", "Loại", "Giá vốn / BOM", "Giá bán", "Biên LN", "BOM"], rows)
                : null,
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel PIM", "xlsx", "/api/v1/export/pim.xlsx"),
                new CopilotExportLink("In PDF Catalog", "pdf", "/api/v1/export/pim.pdf")
            ],
            EntityCode: selected.FirstOrDefault()?.Code);
    }
}

public sealed class PimCreateProductDraftTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "create_product_draft";
    public string DisplayName => "Tạo sản phẩm nháp mới (Draft SKU)";
    public string Description => "Tạo mới hồ sơ sản phẩm SKU ở trạng thái Draft trong cơ sở dữ liệu MiniPIM (luôn yêu cầu Thẻ Xác Nhận).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Product Manager", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("code", "string", "Mã SKU sản phẩm (tùy chọn, tự sinh nếu bỏ trống)", false),
        new("name", "string", "Tên sản phẩm mới", true),
        new("groupCode", "string", "Mã nhóm hàng (VD: BDG, PHANH, DIEN, DONGCO)", false),
        new("uom", "string", "Đơn vị tính (VD: cái, bộ, lít)", false),
        new("costPrice", "number", "Giá mua / giá vốn (VNĐ)", false),
        new("salePrice", "number", "Giá bán niêm yết (VNĐ)", false),
        new("query", "string", "Mô tả yêu cầu tạo sản phẩm", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["tao san pham", "tao sku", "them san pham", "san pham nhap", "tao nhap", "product draft", "create product"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        PimToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var prodSvc = scope.ServiceProvider.GetRequiredService<IProductService>();

        var query = PimToolHelpers.Arg(arguments, "query");
        var code = PimToolHelpers.ResolveSkuCode(arguments, query);
        if (string.IsNullOrWhiteSpace(code))
        {
            code = $"SP-COP-{DateTime.UtcNow:HHmmss}";
        }
        code = code.ToUpperInvariant();

        if (await db.Products.AnyAsync(p => p.Code == code, ct))
        {
            code = $"{code}-{Guid.NewGuid().ToString("N")[..3].ToUpperInvariant()}";
        }

        var name = PimToolHelpers.Arg(arguments, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            name = PimToolHelpers.ExtractProductName(query);
        }

        var groupCode = PimToolHelpers.Arg(arguments, "groupCode");
        var group = !string.IsNullOrWhiteSpace(groupCode)
            ? await db.Groups.FirstOrDefaultAsync(g => g.Code == groupCode.ToUpperInvariant(), ct)
            : null;
        group ??= await db.Groups.OrderBy(g => g.Id).FirstOrDefaultAsync(ct);

        var uom = PimToolHelpers.Arg(arguments, "uom");
        if (string.IsNullOrWhiteSpace(uom)) uom = "cái";

        var costPrice = PimToolHelpers.ArgDecimal(arguments, "costPrice")
            ?? PimToolHelpers.ExtractPriceAfterKeyword(query, @"giá vốn|gia von|giá mua|gia mua")
            ?? 120_000m;
        var salePrice = PimToolHelpers.ArgDecimal(arguments, "salePrice")
            ?? PimToolHelpers.ExtractPriceAfterKeyword(query, @"giá bán|gia ban|giá|gia")
            ?? Math.Max(costPrice * 1.45m, 180_000m);

        var entity = new Product
        {
            OrgId = scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId,
            Code = code,
            ProductCodeUser = code,
            ProductType = "PRODUCT",
            ProductLevelSys = "ROOTPRD",
            Name = name,
            GroupId = group?.Id,
            Uom = uom,
            VatRateCode = "VAT10",
            CostPrice = costPrice,
            SalePrice = salePrice,
            Status = ProductStatus.Active,
            ApprovalStatus = "Draft",
            Description = $"Khởi tạo qua PimCopilot bởi {actor.UserId}",
            CreateBy = actor.UserId,
            LuBy = actor.UserId
        };

        var id = await prodSvc.SaveProductAsync(entity, [], []);
        var saved = await prodSvc.GetAsync(id);

        return new CopilotToolResult(
            Summary: $"Đã tạo sản phẩm nháp **{entity.Code} — {entity.Name}** (Nhóm: {saved?.Group?.Name ?? "Mặc định"}, Giá vốn: {entity.CostPrice:N0}đ, Giá bán: {entity.SalePrice:N0}đ, Trạng thái: Draft).",
            Table: new CopilotTableData(
                "Hồ sơ SKU Draft vừa khởi tạo",
                ["ID", "Mã SKU", "Tên sản phẩm", "Nhóm", "ĐVT", "Giá vốn", "Giá bán", "Trạng thái"],
                [[id.ToString(CultureInfo.InvariantCulture), entity.Code, entity.Name, saved?.Group?.Name ?? "—", entity.Uom, $"{entity.CostPrice:N0}đ", $"{entity.SalePrice:N0}đ", entity.ApprovalStatus]]),
            ExportLinks:
            [
                new CopilotExportLink("In Phiếu Đặc tả PDF", "pdf", $"/api/v1/export/products/{id}/spec.pdf"),
                new CopilotExportLink("Xuất Excel PIM", "xlsx", "/api/v1/export/pim.xlsx")
            ],
            EntityCode: entity.Code);
    }
}

public sealed class PimGetDamAndCatalogKpiTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "get_dam_and_catalog_kpi";
    public string DisplayName => "Thống kê DAM & KPI Danh mục Catalog";
    public string Description => "Tổng hợp chỉ số kho tài nguyên DAM (ảnh chuẩn >=800px, hash trùng lặp) và KPI chất lượng danh mục sản phẩm.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Product Manager", "Merchandising", "Admin", "Guest"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Phạm vi thống kê (tùy chọn)", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
        ["kpi", "dam", "kho media", "thong ke", "catalog", "completeness", "do phu", "anh dat chuan", "tong quan"];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        PimToolHelpers.ApplyTenant(scope, actor);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mediaSvc = scope.ServiceProvider.GetRequiredService<IMediaConnectorService>();

        var products = await db.Products.AsNoTracking()
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .ToListAsync(ct);

        var prodByCode = products.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var avgComp = products.Count > 0
            ? Math.Round(products.Average(p => ProductCenterBiz.ComputeProductCompleteness(p).Score), 1)
            : 0.0;
        var marginAlerts = products.Count(p =>
            ProductCenterBiz.ComputeMultiLevelBomRollup(p.Code, prodByCode).MarginErosionAlert);
        var published = products.Count(p => p.ApprovalStatus == "Published");
        var review = products.Count(p => p.ApprovalStatus == "Review");
        var draft = products.Count(p => p.ApprovalStatus == "Draft");
        var groupsCount = await db.Groups.CountAsync(ct);
        var specPricesCount = await db.SpecPrices.CountAsync(x => x.FlagActive == "1", ct);

        var damObj = await mediaSvc.GetDamStatsAsync();
        using var damDoc = JsonDocument.Parse(JsonSerializer.Serialize(damObj));
        var root = damDoc.RootElement;
        var totalAssets = root.GetProperty("totalAssets").GetInt32();
        var totalImages = root.GetProperty("totalImages").GetInt32();
        var channelReadyImages = root.GetProperty("channelReadyImages").GetInt32();
        var dupGroups = root.GetProperty("duplicateHashGroups").GetInt32();
        var coveragePct = root.GetProperty("productImageCoveragePct").GetDouble();

        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "Tổng SKU & Nhóm hàng", $"{products.Count} SKU / {groupsCount} nhóm", $"Published: {published} · Review: {review} · Draft: {draft}" },
            new[] { "Độ hoàn thiện Catalog TB", $"{avgComp}%", $"Cảnh báo biên LN/BOM: {marginAlerts} SKU" },
            new[] { "Kho DAM & Ảnh chuẩn sàn", $"{totalAssets} tệp ({totalImages} ảnh)", $"Ảnh >=800px: {channelReadyImages} · Phủ ảnh SKU: {coveragePct}%" },
            new[] { "Kiểm soát trùng SHA-256 & Giá", $"{dupGroups} nhóm hash trùng", $"{specPricesCount} bảng giá quy cách hiệu lực" }
        };

        return new CopilotToolResult(
            Summary: $"KPI MiniPIM: {products.Count} SKU ({published} Published, độ hoàn thiện TB {avgComp}%), kho DAM có {totalAssets} tài nguyên ({channelReadyImages} ảnh >=800px, độ phủ {coveragePct}%), {marginAlerts} cảnh báo biên lợi nhuận BOM.",
            Table: new CopilotTableData("Báo cáo KPI Danh mục & Kho DAM", ["Chỉ số", "Giá trị", "Chi tiết"], rows),
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel PIM", "xlsx", "/api/v1/export/pim.xlsx"),
                new CopilotExportLink("In PDF Catalog", "pdf", "/api/v1/export/pim.pdf")
            ]);
    }
}
