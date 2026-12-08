using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API Phân phối Đa kênh (Channel Syndication Readiness &amp; Outbox) và Báo cáo Quản trị BI (Catalog Completeness, BOM Cost Roll-up &amp; Pricing Governance).
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1EnterpriseController(AppDbContext db) : ControllerBase
{
    private static readonly string[] TargetChannels = ["Shopee", "TikTokShop", "Lazada", "MiniDMS", "MiniWMS", "QinvoiceLite"];

    [HttpGet("syndication/readiness")]
    public async Task<IActionResult> GetChannelReadiness([FromQuery] string? q, [FromQuery] string? approvalStatus)
    {
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Variants)
            .OrderBy(p => p.Code)
            .ToListAsync();

        var latestLogs = await db.ChannelSyncLogs
            .OrderByDescending(l => l.SyncedAtUtc)
            .ToListAsync();
        var latestByKey = latestLogs
            .GroupBy(l => $"{l.ProductCode}::{l.ChannelCode}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = q.Trim();
            products = products.Where(p =>
                p.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                p.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(approvalStatus))
        {
            var norm = ProductCenterBiz.NormalizeApprovalStatus(approvalStatus);
            if (!string.IsNullOrEmpty(norm))
                products = products.Where(p => p.ApprovalStatus == norm).ToList();
        }

        var rows = products.Select(p =>
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            var channels = TargetChannels.ToDictionary(ch => ch, ch => EvaluateChannelReadiness(p, comp, ch, latestByKey));
            var readyCount = channels.Values.Count(v => v.Ready);
            return new
            {
                p.Id,
                p.Code,
                p.ProductCodeUser,
                p.Name,
                p.ProductType,
                groupName = p.Group?.Name ?? "—",
                p.ApprovalStatus,
                status = p.Status == ProductStatus.Active ? "Active" : "Inactive",
                completenessScore = comp.Score,
                breakdown = comp.Breakdown,
                missingFields = comp.MissingFields,
                readyChannelCount = readyCount,
                totalChannels = TargetChannels.Length,
                channels
            };
        }).ToList();

        var avgScore = rows.Count > 0 ? Math.Round(rows.Average(r => r.completenessScore), 1) : 0;
        var readySkus = rows.Count(r => r.completenessScore >= 80 && r.ApprovalStatus == "Published");
        return Ok(new
        {
            summary = new
            {
                totalSkus = rows.Count,
                avgCompleteness = avgScore,
                readySkus,
                publishedSkus = rows.Count(r => r.ApprovalStatus == "Published"),
                targetChannels = TargetChannels
            },
            items = rows
        });
    }

    [HttpPost("syndication/sync")]
    public async Task<IActionResult> PushToChannelOutbox([FromBody] SyndicationSyncReq req)
    {
        var channels = (req.Channels ?? ["Shopee", "MiniDMS", "QinvoiceLite"])
            .Where(c => TargetChannels.Contains(c, StringComparer.OrdinalIgnoreCase))
            .Select(c => TargetChannels.First(t => t.Equals(c, StringComparison.OrdinalIgnoreCase)))
            .Distinct()
            .ToList();

        if (channels.Count == 0)
            return BadRequest(new { errorCode = "Syndication_InvalidChannels", error = "Cần chọn ít nhất 1 kênh phân phối hợp lệ!" });

        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .AsQueryable();

        if (req.ProductIds != null && req.ProductIds.Count > 0)
            query = query.Where(p => req.ProductIds.Contains(p.Id));
        else
            query = query.Where(p => p.ApprovalStatus == "Published");

        var targets = await query.OrderBy(p => p.Code).ToListAsync();
        if (targets.Count == 0)
            return BadRequest(new { errorCode = "Syndication_NoTargetProducts", error = "Không có sản phẩm nào phù hợp để đồng bộ (cần trạng thái Published)." });

        var actor = string.IsNullOrWhiteSpace(req.Actor) ? (User?.Identity?.Name ?? "channel.ops") : req.Actor.Trim();
        var createdLogs = new List<ChannelSyncLog>();
        int syncedCount = 0, blockedCount = 0;

        foreach (var p in targets)
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            foreach (var ch in channels)
            {
                var eval = EvaluateChannelReadiness(p, comp, ch, null);
                var status = eval.Ready ? "SYNCED" : "BLOCKED";
                if (eval.Ready) syncedCount++; else blockedCount++;

                var log = new ChannelSyncLog
                {
                    ProductId = p.Id,
                    ProductCode = p.Code,
                    ChannelCode = ch,
                    CompletenessScore = comp.Score,
                    ReadinessStatus = status,
                    MissingFieldsJson = JsonSerializer.Serialize(eval.Reasons),
                    PayloadPreviewJson = JsonSerializer.Serialize(new
                    {
                        sku = p.Code,
                        name = p.Name,
                        channel = ch,
                        price = p.SalePrice,
                        vat = p.VatRateCode ?? "VAT10",
                        weightGram = p.WeightGram,
                        approvalStatus = p.ApprovalStatus
                    }),
                    SyncedBy = actor,
                    SyncedAtUtc = DateTime.UtcNow
                };
                createdLogs.Add(log);
                db.ChannelSyncLogs.Add(log);
            }
        }
        await db.SaveChangesAsync();

        return Ok(new
        {
            syncedCount,
            blockedCount,
            totalJobs = createdLogs.Count,
            message = $"Outbox xử lý {createdLogs.Count} tác vụ: {syncedCount} thành công, {blockedCount} bị chặn do thiếu dữ liệu.",
            logs = createdLogs.Select(ToSyncLogDto)
        });
    }

    [HttpGet("syndication/outbox")]
    public async Task<IActionResult> ListOutbox([FromQuery] string? channelCode, [FromQuery] string? status, [FromQuery] int limit = 100)
    {
        var query = db.ChannelSyncLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(channelCode)) query = query.Where(l => l.ChannelCode == channelCode.Trim());
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(l => l.ReadinessStatus == status.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(l => l.SyncedAtUtc).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return Ok(new { count = rows.Count, items = rows.Select(ToSyncLogDto) });
    }

    [HttpGet("reports/pim-bi")]
    public async Task<IActionResult> GetCatalogAndPricingBiReport()
    {
        var products = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Variants)
            .OrderBy(p => p.Code)
            .ToListAsync();

        var prodByCode = products.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var specPrices = await db.SpecPrices.ToListAsync();
        var syncLogs = await db.ChannelSyncLogs.ToListAsync();
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var soon = DateTime.UtcNow.AddDays(14).ToString("yyyy-MM-dd");

        var skuRows = products.Select(p =>
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            var rollup = ProductCenterBiz.ComputeMultiLevelBomRollup(p.Code, prodByCode);
            var effectiveCost = rollup.RolledUpCost > 0 ? rollup.RolledUpCost : p.CostPrice;
            var marginPct = p.SalePrice > 0
                ? Math.Round((p.SalePrice - effectiveCost) / p.SalePrice * 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;
            var marginErosion = p.Bom.Count > 0
                ? rollup.MarginErosionAlert
                : (p.SalePrice > 0 && (effectiveCost > p.SalePrice || marginPct < 10m));

            return new
            {
                p.Id,
                p.Code,
                p.Name,
                p.ProductType,
                groupCode = p.Group?.Code ?? "",
                groupName = p.Group?.Name ?? "Chưa phân nhóm",
                p.ApprovalStatus,
                status = p.Status == ProductStatus.Active ? "Active" : "Inactive",
                p.CostPrice,
                p.SalePrice,
                rolledUpBomCost = rollup.RolledUpCost,
                effectiveCost,
                marginPct,
                costDriftPct = rollup.CostDriftPct,
                marginErosionAlert = marginErosion,
                bomDepth = rollup.MaxDepth,
                bomCount = p.Bom.Count,
                variantsCount = p.Variants.Count,
                completenessScore = comp.Score,
                missingFields = comp.MissingFields
            };
        }).ToList();

        var byGroup = skuRows
            .GroupBy(r => r.groupName)
            .Select(g => new
            {
                groupName = g.Key,
                skuCount = g.Count(),
                avgCompleteness = Math.Round(g.Average(x => x.completenessScore), 1),
                publishedCount = g.Count(x => x.ApprovalStatus == "Published"),
                marginAlertCount = g.Count(x => x.marginErosionAlert)
            })
            .OrderByDescending(g => g.skuCount)
            .ToList();

        var byApproval = ProductCenterBiz.ValidApprovalStatuses
            .Select(st => new
            {
                status = st,
                count = skuRows.Count(r => r.ApprovalStatus == st)
            })
            .ToList();

        var priceGovernance = specPrices.Select(s =>
        {
            var netSell = s.SellPrice - s.DiscountVnd;
            var marginPct = netSell > 0 ? Math.Round((netSell - s.BuyPrice) / netSell * 100m, 2, MidpointRounding.AwayFromZero) : 0m;
            var isEffective = ProductCenterBiz.IsSpecPriceEffectiveOnDate(s, today);
            var end = s.EffectDTimeEnd?.Trim();
            var isExpired = !string.IsNullOrEmpty(end) && string.CompareOrdinal(today, end) > 0;
            var isExpiringSoon = !isExpired && !string.IsNullOrEmpty(end) && string.CompareOrdinal(end, soon) <= 0;
            var belowCost = s.BuyPrice > 0 && netSell < s.BuyPrice;
            return new
            {
                s.Id,
                s.SpecCode,
                s.SpecName,
                s.UnitCode,
                s.AreaCode,
                s.CustomerGrpCode,
                s.BuyPrice,
                s.SellPrice,
                s.DiscountVnd,
                netSell,
                marginPct,
                s.EffectDTimeStart,
                s.EffectDTimeEnd,
                s.FlagActive,
                s.AllowBelowCostOverride,
                isEffective,
                isExpired,
                isExpiringSoon,
                belowCost
            };
        }).ToList();

        var totalSyncs = syncLogs.Count;
        var okSyncs = syncLogs.Count(l => l.ReadinessStatus == "SYNCED");

        return Ok(new
        {
            kpis = new
            {
                totalSkus = skuRows.Count,
                publishedSkus = skuRows.Count(r => r.ApprovalStatus == "Published"),
                reviewSkus = skuRows.Count(r => r.ApprovalStatus == "Review"),
                draftSkus = skuRows.Count(r => r.ApprovalStatus == "Draft"),
                archivedSkus = skuRows.Count(r => r.ApprovalStatus == "Archived"),
                avgCompleteness = skuRows.Count > 0 ? Math.Round(skuRows.Average(r => r.completenessScore), 1) : 0,
                readySkus = skuRows.Count(r => r.completenessScore >= 80 && r.ApprovalStatus == "Published"),
                marginErosionCount = skuRows.Count(r => r.marginErosionAlert),
                belowCostPriceCount = priceGovernance.Count(p => p.belowCost),
                expiringSoonPriceCount = priceGovernance.Count(p => p.isExpiringSoon),
                expiredPriceCount = priceGovernance.Count(p => p.isExpired),
                channelSyncRate = totalSyncs > 0 ? Math.Round(okSyncs * 100.0 / totalSyncs, 1) : 100.0
            },
            byGroup,
            byApproval,
            skuRows,
            priceGovernance
        });
    }

    private sealed record ChannelEval(bool Ready, string Status, List<string> Reasons, DateTime? LastSyncedAtUtc);

    private static ChannelEval EvaluateChannelReadiness(
        Product p,
        ProductCenterBiz.CompletenessResult comp,
        string channel,
        Dictionary<string, ChannelSyncLog>? latestByKey)
    {
        var reasons = new List<string>();
        if (p.Status != ProductStatus.Active) reasons.Add("Sản phẩm đang ngừng kinh doanh");
        if (p.ApprovalStatus != "Published") reasons.Add($"Trạng thái duyệt phải là Published (hiện tại: {p.ApprovalStatus})");

        if (channel is "Shopee" or "TikTokShop" or "Lazada")
        {
            if (comp.Score < 75) reasons.Add($"Completeness {comp.Score}% < 75%");
            if (string.IsNullOrWhiteSpace(p.ImageUrl)) reasons.Add("Thiếu ảnh đại diện DAM");
            if (p.ProductType != "SERVICE" && p.WeightGram <= 0) reasons.Add("Thiếu trọng lượng (gram)");
            if (p.SalePrice <= 0) reasons.Add("Chưa có giá bán");
        }
        else if (channel == "QinvoiceLite")
        {
            if (string.IsNullOrWhiteSpace(p.VatRateCode)) reasons.Add("Thiếu mã thuế suất VAT");
            if (string.IsNullOrWhiteSpace(p.Uom)) reasons.Add("Thiếu ĐVT");
        }
        else if (channel is "MiniDMS" or "MiniWMS")
        {
            if (p.SalePrice <= 0) reasons.Add("Giá bán phải > 0");
            if (string.IsNullOrWhiteSpace(p.Barcode) && string.IsNullOrWhiteSpace(p.Gtin)) reasons.Add("Thiếu Barcode/GTIN");
        }

        ChannelSyncLog? log = null;
        latestByKey?.TryGetValue($"{p.Code}::{channel}", out log);
        var ready = reasons.Count == 0;
        var st = !ready ? "BLOCKED" : (log?.ReadinessStatus == "SYNCED" ? "SYNCED" : "READY");
        return new ChannelEval(ready, st, reasons, log?.SyncedAtUtc);
    }

    private static object ToSyncLogDto(ChannelSyncLog l) => new
    {
        l.Id,
        l.ProductId,
        l.ProductCode,
        l.ChannelCode,
        l.CompletenessScore,
        l.ReadinessStatus,
        missingFields = string.IsNullOrWhiteSpace(l.MissingFieldsJson) ? Array.Empty<string>() : JsonSerializer.Deserialize<string[]>(l.MissingFieldsJson) ?? Array.Empty<string>(),
        l.PayloadPreviewJson,
        l.SyncedBy,
        l.SyncedAtUtc
    };
}

public class SyndicationSyncReq
{
    public List<int>? ProductIds { get; set; }
    public List<string>? Channels { get; set; }
    public string? Actor { get; set; }
}
