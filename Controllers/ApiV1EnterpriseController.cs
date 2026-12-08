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
    private static readonly string[] TargetChannels = ["Shopee", "TikTokShop", "Lazada", "Website", "MiniDMS", "MiniWMS", "QinvoiceLite"];

    [HttpGet("syndication/channels")]
    public async Task<IActionResult> ListChannels()
    {
        var items = await db.MstChannels.OrderBy(c => c.Id).ToListAsync();
        return Ok(new { items, count = items.Count });
    }

    [HttpPut("syndication/channels/{code}")]
    public async Task<IActionResult> UpdateChannel(string code, [FromBody] MstChannelUpdateReq req)
    {
        var ch = await db.MstChannels.FirstOrDefaultAsync(c => c.ChannelCode == code.Trim());
        if (ch == null) return NotFound(new { error = $"Không tìm thấy kênh \"{code}\"." });
        if (!string.IsNullOrWhiteSpace(req.ChannelName)) ch.ChannelName = req.ChannelName.Trim();
        if (req.MinImagePx.HasValue) ch.MinImagePx = Math.Max(0, req.MinImagePx.Value);
        if (req.RequireDims.HasValue) ch.RequireDims = req.RequireDims.Value;
        if (req.RequireVat.HasValue) ch.RequireVat = req.RequireVat.Value;
        if (req.MinCompleteness.HasValue) ch.MinCompleteness = Math.Clamp(req.MinCompleteness.Value, 0, 100);
        if (req.AutoSyncOnPublish.HasValue) ch.AutoSyncOnPublish = req.AutoSyncOnPublish.Value;
        if (req.FlagActive is "1" or "0") ch.FlagActive = req.FlagActive;
        ch.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { channel = ch, message = $"Đã cập nhật cấu hình kênh {ch.ChannelCode}." });
    }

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

        var channelConfigs = (await db.MstChannels.ToListAsync())
            .ToDictionary(c => c.ChannelCode, c => c, StringComparer.OrdinalIgnoreCase);
        var mediaByProduct = (await db.MediaAssets.Where(m => !m.IsFolder && m.ProductCode != null).ToListAsync())
            .GroupBy(m => m.ProductCode!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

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
            mediaByProduct.TryGetValue(p.Code, out var skuMedia);
            var channels = TargetChannels.ToDictionary(ch => ch, ch =>
                EvaluateChannelReadiness(p, comp, ch, latestByKey, channelConfigs.GetValueOrDefault(ch), skuMedia));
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
        var channels = (req.Channels ?? ["Shopee", "TikTokShop", "Website", "MiniDMS", "QinvoiceLite"])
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

        var channelConfigs = (await db.MstChannels.ToListAsync())
            .ToDictionary(c => c.ChannelCode, c => c, StringComparer.OrdinalIgnoreCase);
        var mediaByProduct = (await db.MediaAssets.Where(m => !m.IsFolder && m.ProductCode != null).ToListAsync())
            .GroupBy(m => m.ProductCode!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var actor = string.IsNullOrWhiteSpace(req.Actor) ? (User?.Identity?.Name ?? "channel.ops") : req.Actor.Trim();
        var createdLogs = new List<ChannelSyncLog>();
        int syncedCount = 0, blockedCount = 0;

        foreach (var p in targets)
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            mediaByProduct.TryGetValue(p.Code, out var skuMedia);
            foreach (var ch in channels)
            {
                var eval = EvaluateChannelReadiness(p, comp, ch, null, channelConfigs.GetValueOrDefault(ch), skuMedia);
                var status = eval.Ready ? "SYNCED" : "BLOCKED";
                if (eval.Ready) syncedCount++; else blockedCount++;

                var log = new ChannelSyncLog
                {
                    ProductId = p.Id,
                    ProductCode = p.Code,
                    ChannelCode = ch,
                    CompletenessScore = eval.Score,
                    ReadinessStatus = status,
                    MissingFieldsJson = JsonSerializer.Serialize(eval.Reasons),
                    PayloadPreviewJson = JsonSerializer.Serialize(new
                    {
                        sku = p.Code,
                        name = p.Name,
                        channel = ch,
                        score = eval.Score,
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

    [HttpPost("syndication/outbox/{id:int}/retry")]
    public async Task<IActionResult> RetryOutboxJob(int id)
    {
        var oldLog = await db.ChannelSyncLogs.FirstOrDefaultAsync(l => l.Id == id);
        if (oldLog == null) return NotFound(new { error = "Không tìm thấy tác vụ Outbox." });

        var p = await db.Products.Include(x => x.Group).Include(x => x.Attributes).Include(x => x.Bom)
            .FirstOrDefaultAsync(x => x.Id == oldLog.ProductId);
        if (p == null) return NotFound(new { error = "Không tìm thấy sản phẩm liên kết." });

        var cfg = await db.MstChannels.FirstOrDefaultAsync(c => c.ChannelCode == oldLog.ChannelCode);
        var skuMedia = await db.MediaAssets.Where(m => !m.IsFolder && m.ProductCode == p.Code).ToListAsync();
        var comp = ProductCenterBiz.ComputeProductCompleteness(p);
        var eval = EvaluateChannelReadiness(p, comp, oldLog.ChannelCode, null, cfg, skuMedia);

        oldLog.CompletenessScore = eval.Score;
        oldLog.ReadinessStatus = eval.Ready ? "SYNCED" : "BLOCKED";
        oldLog.MissingFieldsJson = JsonSerializer.Serialize(eval.Reasons);
        oldLog.SyncedAtUtc = DateTime.UtcNow;
        oldLog.SyncedBy = User?.Identity?.Name ?? "channel.retry";
        await db.SaveChangesAsync();

        return Ok(new
        {
            ok = eval.Ready,
            log = ToSyncLogDto(oldLog),
            message = eval.Ready ? $"Đã đồng bộ lại thành công {p.Code} → {oldLog.ChannelCode}!" : $"Vẫn bị chặn: {string.Join(", ", eval.Reasons)}"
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

        var mediaFiles = await db.MediaAssets.Where(m => m.FlagActive == "1" && !m.IsFolder).ToListAsync();
        var images = mediaFiles.Where(m => m.ResourceType == "Images").ToList();
        var damCoverage = new
        {
            totalAssets = mediaFiles.Count,
            totalImages = images.Count,
            taggedAssets = mediaFiles.Count(m => !string.IsNullOrWhiteSpace(m.Tags)),
            channelReadyImages = images.Count(m => m.WidthPx >= 800 && m.HeightPx >= 800),
            skusWithImagePct = products.Count > 0 ? Math.Round(products.Count(p => !string.IsNullOrWhiteSpace(p.ImageUrl)) * 100.0 / products.Count, 1) : 100.0
        };

        var compliance2026 = new
        {
            withOriginPct = products.Count > 0 ? Math.Round(products.Count(p => !string.IsNullOrWhiteSpace(p.ProductOrigin)) * 100.0 / products.Count, 1) : 100.0,
            withVatPct = products.Count > 0 ? Math.Round(products.Count(p => !string.IsNullOrWhiteSpace(p.VatRateCode)) * 100.0 / products.Count, 1) : 100.0,
            withBarcodeOrGtinPct = products.Count > 0 ? Math.Round(products.Count(p => !string.IsNullOrWhiteSpace(p.Barcode) || !string.IsNullOrWhiteSpace(p.Gtin)) * 100.0 / products.Count, 1) : 100.0,
            withStdOrExpiryPct = products.Count > 0 ? Math.Round(products.Count(p => !string.IsNullOrWhiteSpace(p.ProductStd)) * 100.0 / products.Count, 1) : 100.0
        };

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
            priceGovernance,
            damCoverage,
            compliance2026
        });
    }

    // ==================== Bulk Attribute / Price Import Preview & Diff ====================

    [HttpPost("import/bulk-preview")]
    public async Task<IActionResult> BulkImportPreview([FromBody] BulkImportReq req)
    {
        var rows = req.Rows ?? [];
        if (rows.Count == 0)
            return BadRequest(new { error = "Cần ít nhất 1 dòng dữ liệu để xem trước." });

        var existingProducts = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var groups = await db.Groups.ToDictionaryAsync(g => g.Code, g => g, StringComparer.OrdinalIgnoreCase);

        var items = new List<object>();
        int createCount = 0, updateCount = 0, unchangedCount = 0, errorCount = 0, warningCount = 0;

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var code = (r.Code ?? "").Trim().ToUpperInvariant();
            var errors = new List<string>();
            var warnings = new List<string>();
            var diffs = new List<object>();

            if (string.IsNullOrWhiteSpace(code))
                errors.Add("Thiếu mã SKU (Code).");
            if (r.CostPrice.HasValue && r.CostPrice.Value < 0)
                errors.Add("Giá mua không được âm.");
            if (r.SalePrice.HasValue && r.SalePrice.Value < 0)
                errors.Add("Giá bán không được âm.");
            if (!string.IsNullOrWhiteSpace(r.GroupCode) && !groups.ContainsKey(r.GroupCode.Trim()))
                warnings.Add($"Mã nhóm \"{r.GroupCode}\" chưa có trong danh mục.");

            string action;
            if (errors.Count > 0)
            {
                action = "ERROR";
                errorCount++;
            }
            else if (!existingProducts.TryGetValue(code, out var ex))
            {
                action = "CREATE";
                createCount++;
                if (string.IsNullOrWhiteSpace(r.Name))
                    warnings.Add("Chưa có tên hàng hóa — sẽ dùng tạm mã SKU.");
                if (r.CostPrice > 0 && r.SalePrice > 0 && r.SalePrice < r.CostPrice)
                    warnings.Add("Giá bán mới thấp hơn giá mua.");
                diffs.Add(new { field = "SKU Mới", oldValue = "—", newValue = $"{code} ({r.Name ?? code})" });
                if (r.SalePrice.HasValue) diffs.Add(new { field = "Giá bán", oldValue = "0", newValue = $"{r.SalePrice.Value:N0}" });
                if (r.Attributes != null)
                {
                    foreach (var kv in r.Attributes.Where(kv => !string.IsNullOrWhiteSpace(kv.Key)))
                        diffs.Add(new { field = $"Attr:{kv.Key}", oldValue = "—", newValue = kv.Value ?? "" });
                }
            }
            else
            {
                void AddDiff(string field, string? oldV, string? newV)
                {
                    var o = (oldV ?? "").Trim();
                    var n = (newV ?? "").Trim();
                    if (!string.IsNullOrEmpty(n) && !string.Equals(o, n, StringComparison.Ordinal))
                        diffs.Add(new { field, oldValue = string.IsNullOrEmpty(o) ? "—" : o, newValue = n });
                }

                AddDiff("Tên hàng hóa", ex.Name, r.Name);
                if (!string.IsNullOrWhiteSpace(r.GroupCode))
                    AddDiff("Nhóm hàng", ex.Group?.Code, r.GroupCode.Trim().ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(r.BrandCode))
                    AddDiff("Nhãn hiệu", ex.BrandCode, r.BrandCode.Trim().ToUpperInvariant());
                AddDiff("ĐVT", ex.Uom, r.Uom);
                AddDiff("Thuế VAT", ex.VatRateCode, r.VatRateCode);
                if (r.CostPrice.HasValue && r.CostPrice.Value != ex.CostPrice)
                    diffs.Add(new { field = "Giá mua", oldValue = $"{ex.CostPrice:N0}", newValue = $"{r.CostPrice.Value:N0}" });
                if (r.SalePrice.HasValue && r.SalePrice.Value != ex.SalePrice)
                    diffs.Add(new { field = "Giá bán", oldValue = $"{ex.SalePrice:N0}", newValue = $"{r.SalePrice.Value:N0}" });
                if (r.WeightGram.HasValue && r.WeightGram.Value != ex.WeightGram)
                    diffs.Add(new { field = "Trọng lượng (g)", oldValue = $"{ex.WeightGram:N0}", newValue = $"{r.WeightGram.Value:N0}" });
                if (!string.IsNullOrWhiteSpace(r.ProductOrigin))
                    AddDiff("Xuất xứ", ex.ProductOrigin, r.ProductOrigin);

                var effCost = r.CostPrice ?? ex.CostPrice;
                var effSale = r.SalePrice ?? ex.SalePrice;
                if (effCost > 0 && effSale > 0 && effSale < effCost)
                    warnings.Add($"Giá bán ({effSale:N0}) thấp hơn giá vốn ({effCost:N0})!");

                if (r.Attributes != null)
                {
                    var curAttrs = ex.Attributes.ToDictionary(a => a.Name, a => a.Value ?? "", StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in r.Attributes.Where(kv => !string.IsNullOrWhiteSpace(kv.Key)))
                    {
                        curAttrs.TryGetValue(kv.Key.Trim(), out var curVal);
                        var nextVal = (kv.Value ?? "").Trim();
                        if (!string.Equals(curVal ?? "", nextVal, StringComparison.Ordinal))
                            diffs.Add(new { field = $"Attr:{kv.Key.Trim()}", oldValue = string.IsNullOrEmpty(curVal) ? "—" : curVal, newValue = nextVal });
                    }
                }

                if (diffs.Count > 0) { action = "UPDATE"; updateCount++; }
                else { action = "UNCHANGED"; unchangedCount++; }
            }

            if (warnings.Count > 0) warningCount++;

            items.Add(new
            {
                rowIndex = i + 1,
                code,
                name = r.Name,
                action,
                diffCount = diffs.Count,
                diffs,
                warnings,
                errors
            });
        }

        return Ok(new
        {
            summary = new
            {
                totalRows = rows.Count,
                createCount,
                updateCount,
                unchangedCount,
                errorCount,
                warningCount
            },
            items
        });
    }

    [HttpPost("import/bulk-commit")]
    public async Task<IActionResult> BulkImportCommit([FromBody] BulkImportReq req)
    {
        var rows = req.Rows ?? [];
        if (rows.Count == 0)
            return BadRequest(new { error = "Không có dòng dữ liệu để áp dụng." });

        var existingProducts = await db.Products
            .Include(p => p.Attributes)
            .ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var groups = await db.Groups.ToDictionaryAsync(g => g.Code, g => g, StringComparer.OrdinalIgnoreCase);

        int created = 0, updated = 0, skipped = 0;
        var actor = User?.Identity?.Name ?? "bulk.import";

        foreach (var r in rows)
        {
            var code = (r.Code ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code) || (r.CostPrice < 0) || (r.SalePrice < 0))
            { skipped++; continue; }

            int? grpId = null;
            if (!string.IsNullOrWhiteSpace(r.GroupCode) && groups.TryGetValue(r.GroupCode.Trim(), out var grp))
                grpId = grp.Id;

            if (!existingProducts.TryGetValue(code, out var prod))
            {
                prod = new Product
                {
                    Code = code,
                    ProductCodeUser = code,
                    ProductCodeRoot = code,
                    ProductCodeBase = code,
                    Name = string.IsNullOrWhiteSpace(r.Name) ? code : r.Name.Trim(),
                    GroupId = grpId,
                    BrandCode = r.BrandCode?.Trim().ToUpperInvariant(),
                    Uom = string.IsNullOrWhiteSpace(r.Uom) ? "cái" : r.Uom.Trim(),
                    VatRateCode = string.IsNullOrWhiteSpace(r.VatRateCode) ? "VAT10" : r.VatRateCode.Trim().ToUpperInvariant(),
                    CostPrice = r.CostPrice ?? 0m,
                    SalePrice = r.SalePrice ?? 0m,
                    WeightGram = r.WeightGram ?? 0m,
                    ProductOrigin = r.ProductOrigin?.Trim(),
                    Status = ProductStatus.Active,
                    ApprovalStatus = "Draft",
                    CreateBy = actor,
                    LuBy = actor,
                    UpdatedAt = DateTime.Now
                };
                if (r.Attributes != null)
                {
                    foreach (var kv in r.Attributes.Where(kv => !string.IsNullOrWhiteSpace(kv.Key)))
                        prod.Attributes.Add(new ProductAttribute { Name = kv.Key.Trim(), Value = kv.Value?.Trim() });
                }
                db.Products.Add(prod);
                existingProducts[code] = prod;
                created++;
            }
            else
            {
                bool changed = false;
                if (!string.IsNullOrWhiteSpace(r.Name) && prod.Name != r.Name.Trim()) { prod.Name = r.Name.Trim(); changed = true; }
                if (grpId.HasValue && prod.GroupId != grpId) { prod.GroupId = grpId; changed = true; }
                if (!string.IsNullOrWhiteSpace(r.BrandCode) && prod.BrandCode != r.BrandCode.Trim().ToUpperInvariant()) { prod.BrandCode = r.BrandCode.Trim().ToUpperInvariant(); changed = true; }
                if (!string.IsNullOrWhiteSpace(r.Uom) && prod.Uom != r.Uom.Trim()) { prod.Uom = r.Uom.Trim(); changed = true; }
                if (!string.IsNullOrWhiteSpace(r.VatRateCode) && prod.VatRateCode != r.VatRateCode.Trim().ToUpperInvariant()) { prod.VatRateCode = r.VatRateCode.Trim().ToUpperInvariant(); changed = true; }
                if (r.CostPrice.HasValue && prod.CostPrice != r.CostPrice.Value) { prod.CostPrice = r.CostPrice.Value; changed = true; }
                if (r.SalePrice.HasValue && prod.SalePrice != r.SalePrice.Value) { prod.SalePrice = r.SalePrice.Value; changed = true; }
                if (r.WeightGram.HasValue && prod.WeightGram != r.WeightGram.Value) { prod.WeightGram = r.WeightGram.Value; changed = true; }
                if (!string.IsNullOrWhiteSpace(r.ProductOrigin) && prod.ProductOrigin != r.ProductOrigin.Trim()) { prod.ProductOrigin = r.ProductOrigin.Trim(); changed = true; }

                if (r.Attributes != null)
                {
                    foreach (var kv in r.Attributes.Where(kv => !string.IsNullOrWhiteSpace(kv.Key)))
                    {
                        var k = kv.Key.Trim();
                        var existingAttr = prod.Attributes.FirstOrDefault(a => a.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
                        if (existingAttr == null)
                        {
                            prod.Attributes.Add(new ProductAttribute { ProductId = prod.Id, Name = k, Value = kv.Value?.Trim() });
                            changed = true;
                        }
                        else if (existingAttr.Value != (kv.Value?.Trim() ?? ""))
                        {
                            existingAttr.Value = kv.Value?.Trim();
                            changed = true;
                        }
                    }
                }
                if (changed)
                {
                    prod.LuBy = actor;
                    prod.UpdatedAt = DateTime.Now;
                    updated++;
                }
                else skipped++;
            }
        }
        await db.SaveChangesAsync();

        return Ok(new
        {
            created,
            updated,
            skipped,
            message = $"Import thành công: Tạo mới {created} SKU, cập nhật {updated} SKU, bỏ qua {skipped} dòng."
        });
    }

    // ==================== Product Versions, Rollback & Approval Center ====================

    [HttpGet("products/{id:int}/versions")]
    public async Task<IActionResult> ListProductVersions(int id)
    {
        var versions = await db.ProductVersions
            .Where(v => v.ProductId == id)
            .OrderByDescending(v => v.VersionNo)
            .ToListAsync();
        return Ok(new { items = versions, count = versions.Count });
    }

    [HttpPost("products/{id:int}/snapshot")]
    public async Task<IActionResult> CreateProductSnapshot(int id, [FromBody] SnapshotReq? req)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound(new { error = "Không tìm thấy sản phẩm." });

        var nextVer = (await db.ProductVersions.Where(v => v.ProductId == id).MaxAsync(v => (int?)v.VersionNo) ?? 0) + 1;
        var snap = JsonSerializer.Serialize(new
        {
            p.Code, p.Name, p.ProductNameEn, p.Uom, p.VatRateCode,
            p.CostPrice, p.SalePrice, p.WeightGram, p.LengthCm, p.WidthCm, p.HeightCm,
            p.ProductOrigin, p.ProductStd, p.Gtin, p.Barcode, p.Description
        });
        var ver = new ProductVersion
        {
            ProductId = p.Id,
            ProductCode = p.Code,
            VersionNo = nextVer,
            ApprovalStatus = p.ApprovalStatus,
            SnapshotJson = snap,
            ChangeSummary = string.IsNullOrWhiteSpace(req?.Summary) ? $"Chụp phiên bản v{nextVer}" : req.Summary.Trim(),
            CreatedBy = User?.Identity?.Name ?? req?.Actor ?? "system",
            CreatedAtUtc = DateTime.UtcNow
        };
        db.ProductVersions.Add(ver);
        await db.SaveChangesAsync();
        return Ok(new { version = ver, message = $"Đã lưu snapshot v{nextVer} cho {p.Code}." });
    }

    [HttpPost("products/{id:int}/rollback/{versionNo:int}")]
    public async Task<IActionResult> RollbackProductVersion(int id, int versionNo)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound(new { error = "Không tìm thấy sản phẩm." });
        var ver = await db.ProductVersions.FirstOrDefaultAsync(v => v.ProductId == id && v.VersionNo == versionNo);
        if (ver == null) return NotFound(new { error = $"Không tìm thấy phiên bản v{versionNo}." });

        using var doc = JsonDocument.Parse(ver.SnapshotJson);
        var root = doc.RootElement;
        if (root.TryGetProperty("Name", out var nEl) && nEl.ValueKind == JsonValueKind.String) p.Name = nEl.GetString() ?? p.Name;
        if (root.TryGetProperty("Uom", out var uEl) && uEl.ValueKind == JsonValueKind.String) p.Uom = uEl.GetString() ?? p.Uom;
        if (root.TryGetProperty("VatRateCode", out var vEl) && vEl.ValueKind == JsonValueKind.String) p.VatRateCode = vEl.GetString();
        if (root.TryGetProperty("CostPrice", out var cpEl) && cpEl.TryGetDecimal(out var cp)) p.CostPrice = cp;
        if (root.TryGetProperty("SalePrice", out var spEl) && spEl.TryGetDecimal(out var sp)) p.SalePrice = sp;
        if (root.TryGetProperty("WeightGram", out var wgEl) && wgEl.TryGetDecimal(out var wg)) p.WeightGram = wg;
        if (root.TryGetProperty("ProductOrigin", out var poEl) && poEl.ValueKind == JsonValueKind.String) p.ProductOrigin = poEl.GetString();
        if (root.TryGetProperty("Description", out var dEl) && dEl.ValueKind == JsonValueKind.String) p.Description = dEl.GetString();
        p.UpdatedAt = DateTime.Now;
        p.LuBy = User?.Identity?.Name ?? "rollback";
        await db.SaveChangesAsync();

        return Ok(new { ok = true, product = p, message = $"Đã khôi phục {p.Code} về phiên bản v{versionNo}." });
    }

    [HttpGet("approvals")]
    public async Task<IActionResult> GetApprovalCenter()
    {
        var prods = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Where(p => p.ApprovalStatus == "Review" || p.ApprovalStatus == "Draft")
            .OrderByDescending(p => p.ApprovalStatus == "Review")
            .ThenBy(p => p.Code)
            .ToListAsync();

        var pendingProducts = prods.Select(p =>
        {
            var comp = ProductCenterBiz.ComputeProductCompleteness(p);
            return new
            {
                p.Id,
                p.Code,
                p.Name,
                groupName = p.Group?.Name ?? "—",
                p.ApprovalStatus,
                p.SubmittedBy,
                p.SubmittedAtUtc,
                p.CostPrice,
                p.SalePrice,
                completenessScore = comp.Score,
                missingFields = comp.MissingFields
            };
        }).ToList();

        var pendingOrders = await db.OrderPos
            .Where(o => o.OrdStatus == "PENDING")
            .OrderByDescending(o => o.Id)
            .Select(o => new
            {
                o.Id,
                o.OrderPoNo,
                o.DealerCode,
                o.DealerSubName,
                o.AreaName,
                o.TotalPriceAfterDiscount,
                o.OrdStatus,
                o.OrderDate,
                o.CreateBy
            })
            .ToListAsync();

        var priceAlerts = (await db.SpecPrices.Where(s => s.FlagActive == "1").ToListAsync())
            .Where(s => s.AllowBelowCostOverride || (s.BuyPrice > 0 && (s.SellPrice - s.DiscountVnd) < s.BuyPrice))
            .Select(s => new
            {
                s.Id,
                s.SpecCode,
                s.SpecName,
                s.UnitCode,
                s.AreaCode,
                s.BuyPrice,
                s.SellPrice,
                s.DiscountVnd,
                netSell = s.SellPrice - s.DiscountVnd,
                s.AllowBelowCostOverride
            })
            .ToList();

        return Ok(new
        {
            summary = new
            {
                reviewProducts = pendingProducts.Count(x => x.ApprovalStatus == "Review"),
                draftProducts = pendingProducts.Count(x => x.ApprovalStatus == "Draft"),
                pendingOrders = pendingOrders.Count,
                priceAlerts = priceAlerts.Count
            },
            pendingProducts,
            pendingOrders,
            priceAlerts
        });
    }

    private sealed record ChannelCheckItem(string Field, string Label, bool Passed, string Detail);
    private sealed record ChannelEval(bool Ready, string Status, int Score, List<string> Reasons, List<ChannelCheckItem> Checks, DateTime? LastSyncedAtUtc);

    private static ChannelEval EvaluateChannelReadiness(
        Product p,
        ProductCenterBiz.CompletenessResult comp,
        string channel,
        Dictionary<string, ChannelSyncLog>? latestByKey,
        MstChannel? cfg = null,
        List<MediaAsset>? skuMedia = null)
    {
        var checks = new List<ChannelCheckItem>();
        void Check(string field, string label, bool passed, string detail) =>
            checks.Add(new ChannelCheckItem(field, label, passed, detail));

        Check("Status", "Trạng thái kinh doanh Active", p.Status == ProductStatus.Active,
            p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Sản phẩm đang ngừng kinh doanh");
        Check("ApprovalStatus", "Phê duyệt Published", p.ApprovalStatus == "Published",
            p.ApprovalStatus == "Published" ? "Đã phát hành" : $"Trạng thái duyệt phải là Published (hiện tại: {p.ApprovalStatus})");

        var hasDamHero = !string.IsNullOrWhiteSpace(p.ImageUrl) || (skuMedia?.Any(m => m.ResourceType == "Images") ?? false);
        var minPx = cfg?.MinImagePx ?? (channel is "Shopee" or "TikTokShop" or "Lazada" ? 800 : channel == "Website" ? 600 : 0);
        var maxImgPx = skuMedia?.Where(m => m.ResourceType == "Images").Select(m => Math.Min(m.WidthPx, m.HeightPx)).DefaultIfEmpty(0).Max() ?? 0;
        var imgSizeOk = minPx == 0 || (hasDamHero && (maxImgPx == 0 || maxImgPx >= minPx));

        if (channel is "Shopee" or "TikTokShop" or "Lazada")
        {
            var minComp = cfg?.MinCompleteness ?? 75;
            Check("Completeness", $"Completeness >= {minComp}%", comp.Score >= minComp, $"Điểm hiện tại {comp.Score}% / {minComp}%");
            Check("ImageUrl", $"Ảnh đại diện DAM (>= {minPx}px)", hasDamHero && imgSizeOk, hasDamHero ? (imgSizeOk ? "Đạt chuẩn ảnh sàn" : $"Ảnh < {minPx}px") : "Thiếu ảnh đại diện DAM");
            if (p.ProductType != "SERVICE")
            {
                Check("WeightGram", "Trọng lượng (gram) > 0", p.WeightGram > 0, p.WeightGram > 0 ? $"{p.WeightGram:N0} g" : "Thiếu trọng lượng (gram)");
                Check("Dimensions", "Kích thước L×W×H", p.LengthCm > 0 && p.WidthCm > 0 && p.HeightCm > 0,
                    p.LengthCm > 0 && p.WidthCm > 0 && p.HeightCm > 0 ? $"{p.LengthCm}×{p.WidthCm}×{p.HeightCm} cm" : "Thiếu kích thước L×W×H");
            }
            Check("SalePrice", "Giá bán > 0", p.SalePrice > 0, p.SalePrice > 0 ? $"{p.SalePrice:N0}đ" : "Chưa có giá bán");
        }
        else if (channel == "Website")
        {
            Check("ImageUrl", "Ảnh đại diện Website", hasDamHero, hasDamHero ? "Có ảnh sản phẩm" : "Thiếu ảnh đại diện DAM");
            Check("SeoDescription", "Mô tả / Giới thiệu sản phẩm", !string.IsNullOrWhiteSpace(p.Description) || !string.IsNullOrWhiteSpace(p.ProductIntro),
                !string.IsNullOrWhiteSpace(p.Description) || !string.IsNullOrWhiteSpace(p.ProductIntro) ? "Đã có mô tả SEO" : "Thiếu mô tả / giới thiệu Website");
            Check("SalePrice", "Giá bán niêm yết > 0", p.SalePrice > 0, p.SalePrice > 0 ? $"{p.SalePrice:N0}đ" : "Chưa có giá bán");
            Check("Attributes", "Thuộc tính thông số (>= 1)", p.Attributes.Count >= 1, $"{p.Attributes.Count} thuộc tính");
        }
        else if (channel == "QinvoiceLite")
        {
            Check("VatRateCode", "Mã thuế suất VAT (TT78)", !string.IsNullOrWhiteSpace(p.VatRateCode), p.VatRateCode ?? "Thiếu mã thuế suất VAT");
            Check("Uom", "Đơn vị tính chuẩn", !string.IsNullOrWhiteSpace(p.Uom), !string.IsNullOrWhiteSpace(p.Uom) ? p.Uom : "Thiếu ĐVT");
        }
        else if (channel is "MiniDMS" or "MiniWMS")
        {
            Check("SalePrice", "Giá bán > 0", p.SalePrice > 0, p.SalePrice > 0 ? $"{p.SalePrice:N0}đ" : "Giá bán phải > 0");
            Check("BarcodeGtin", "Mã vạch / GTIN", !string.IsNullOrWhiteSpace(p.Barcode) || !string.IsNullOrWhiteSpace(p.Gtin),
                !string.IsNullOrWhiteSpace(p.Barcode) || !string.IsNullOrWhiteSpace(p.Gtin) ? (p.Gtin ?? p.Barcode!) : "Thiếu Barcode/GTIN");
            if (channel == "MiniWMS" && p.ProductType != "SERVICE")
                Check("WeightGram", "Trọng lượng (gram)", p.WeightGram > 0, p.WeightGram > 0 ? $"{p.WeightGram:N0} g" : "Thiếu trọng lượng (gram)");
        }

        var reasons = checks.Where(c => !c.Passed).Select(c => c.Detail).ToList();
        var score = checks.Count > 0 ? (int)Math.Round(checks.Count(c => c.Passed) * 100.0 / checks.Count) : 100;

        ChannelSyncLog? log = null;
        latestByKey?.TryGetValue($"{p.Code}::{channel}", out log);
        var ready = reasons.Count == 0;
        var st = !ready ? "BLOCKED" : (log?.ReadinessStatus == "SYNCED" ? "SYNCED" : "READY");
        return new ChannelEval(ready, st, score, reasons, checks, log?.SyncedAtUtc);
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

public class MstChannelUpdateReq
{
    public string? ChannelName { get; set; }
    public int? MinImagePx { get; set; }
    public bool? RequireDims { get; set; }
    public bool? RequireVat { get; set; }
    public int? MinCompleteness { get; set; }
    public bool? AutoSyncOnPublish { get; set; }
    public string? FlagActive { get; set; }
}

public class BulkImportRowDto
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? GroupCode { get; set; }
    public string? BrandCode { get; set; }
    public string? Uom { get; set; }
    public string? VatRateCode { get; set; }
    public decimal? CostPrice { get; set; }
    public decimal? SalePrice { get; set; }
    public decimal? WeightGram { get; set; }
    public string? ProductOrigin { get; set; }
    public Dictionary<string, string?>? Attributes { get; set; }
}

public class BulkImportReq
{
    public List<BulkImportRowDto>? Rows { get; set; }
}

public class SnapshotReq
{
    public string? Summary { get; set; }
    public string? Actor { get; set; }
}
