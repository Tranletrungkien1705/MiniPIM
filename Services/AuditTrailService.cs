using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MiniPIM.Data;
using MiniPIM.Models;

namespace MiniPIM.Services;

public interface IAuditTrailService
{
    Task<AuditPagedResult> SearchAsync(AuditSearchQuery query, CancellationToken ct = default);
    Task<AuditDiff?> GetDiffAsync(long entryId, CancellationToken ct = default);
    Task<RestorePreviewResult?> PreviewRestoreAsync(long entryId, CancellationToken ct = default);
    Task<(bool Ok, string Message, AuditDiff? AppliedDiff)> ApplyRestoreAsync(long entryId, string actor, string actorRole, CancellationToken ct = default);
}

public class AuditTrailService(AppDbContext db) : IAuditTrailService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = null
    };

    public static readonly IReadOnlyDictionary<string, string> FieldLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Product
        ["Code"] = "Mã SKU hệ thống",
        ["ProductCodeUser"] = "Mã SKU người dùng",
        ["Name"] = "Tên hàng hóa",
        ["ProductNameEn"] = "Tên tiếng Anh",
        ["ProductType"] = "Loại hàng hóa",
        ["ProductLevelSys"] = "Cấp hệ thống",
        ["GroupId"] = "ID Nhóm hàng",
        ["BrandCode"] = "Mã nhãn hiệu",
        ["BrandName"] = "Tên nhãn hiệu",
        ["Uom"] = "Đơn vị tính",
        ["ValConvert"] = "Hệ số quy đổi",
        ["Barcode"] = "Mã vạch (Barcode)",
        ["VatRateCode"] = "Mã thuế VAT",
        ["Gtin"] = "Mã GTIN",
        ["CostPrice"] = "Giá mua / vốn",
        ["SalePrice"] = "Giá bán niêm yết",
        ["FlagSell"] = "Cho phép bán",
        ["FlagBuy"] = "Cho phép mua",
        ["QtyMinSt"] = "Tồn tối thiểu",
        ["QtyEffSt"] = "Tồn tối ưu",
        ["QtyMaxSt"] = "Tồn tối đa",
        ["FlagSerial"] = "Quản lý Serial",
        ["FlagLot"] = "Quản lý Lô (LOT)",
        ["FlagFg"] = "Là thành phẩm",
        ["ProductStd"] = "Tiêu chuẩn chất lượng",
        ["ProductExpiry"] = "Hạn sử dụng",
        ["ProductQuyCach"] = "Quy cách đóng gói",
        ["ProductOrigin"] = "Xuất xứ",
        ["Description"] = "Mô tả sản phẩm",
        ["Status"] = "Trạng thái kinh doanh",
        ["ApprovalStatus"] = "Trạng thái phê duyệt",
        ["WeightGram"] = "Trọng lượng (gram)",
        ["LengthCm"] = "Chiều dài (cm)",
        ["WidthCm"] = "Chiều rộng (cm)",
        ["HeightCm"] = "Chiều cao (cm)",
        ["CustomField1"] = "Trường mở rộng 1",
        ["CustomField2"] = "Trường mở rộng 2",
        ["CustomField3"] = "Trường mở rộng 3",
        ["CustomField4"] = "Trường mở rộng 4",
        ["CustomField5"] = "Trường mở rộng 5",
        // SpecPrice
        ["SpecCode"] = "Mã SKU bảng giá",
        ["SpecName"] = "Tên hàng bảng giá",
        ["UnitCode"] = "ĐVT quy cách",
        ["AreaCode"] = "Khu vực áp dụng",
        ["CustomerGrpCode"] = "Nhóm khách hàng",
        ["BuyPrice"] = "Giá nhập quy cách",
        ["SellPrice"] = "Giá bán quy cách",
        ["CurrencyCode"] = "Loại tiền tệ",
        ["DiscountVnd"] = "Chiết khấu (VNĐ)",
        ["EffectDTimeStart"] = "Hiệu lực từ ngày",
        ["EffectDTimeEnd"] = "Hiệu lực đến ngày",
        ["Remark"] = "Ghi chú bảng giá",
        ["FlagActive"] = "Hiệu lực áp dụng",
        ["AllowBelowCostOverride"] = "Ngoại lệ bán dưới giá vốn",
        // BOM
        ["ProductCode"] = "Mã thành phẩm BOM",
        ["ComponentCount"] = "Số thành phần BOM",
        ["TotalBuyAmount"] = "Tổng giá vốn BOM",
        ["TotalSellAmount"] = "Tổng giá bán BOM",
        ["ComponentsSummary"] = "Danh sách thành phần BOM",
        // ProductUnit & ProductVariant
        ["ProductId"] = "ID Sản phẩm cha",
        ["UpBuy"] = "Giá mua ĐVT",
        ["UpSell"] = "Giá bán ĐVT",
        ["SkuCode"] = "Mã biến thể (SKU)",
        ["Color"] = "Màu sắc",
        ["Size"] = "Kích thước",
        ["SpecLabel"] = "Nhãn quy cách",
        ["StockQty"] = "Tồn kho biến thể"
    };

    public async Task<AuditPagedResult> SearchAsync(AuditSearchQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var qable = db.EntityAuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            var et = query.EntityType.Trim();
            qable = qable.Where(x => x.EntityType == et);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityId))
        {
            var eid = query.EntityId.Trim();
            var pat = $"%{eid}%";
            qable = qable.Where(x =>
                x.EntityId == eid ||
                EF.Functions.Like(x.EntityCode, pat) ||
                EF.Functions.Like(x.EntityName, pat));
        }

        if (!string.IsNullOrWhiteSpace(query.Actor))
        {
            var act = $"%{query.Actor.Trim()}%";
            qable = qable.Where(x =>
                EF.Functions.Like(x.Actor, act) ||
                EF.Functions.Like(x.ActorRole, act));
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var ac = query.Action.Trim();
            qable = qable.Where(x => x.Action == ac);
        }

        if (!string.IsNullOrWhiteSpace(query.From) &&
            DateTime.TryParse(query.From.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var fromDt))
        {
            qable = qable.Where(x => x.CreatedAtUtc >= fromDt);
        }

        if (!string.IsNullOrWhiteSpace(query.To) &&
            DateTime.TryParse(query.To.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var toDt))
        {
            if (query.To.Trim().Length <= 10) toDt = toDt.Date.AddDays(1).AddTicks(-1);
            qable = qable.Where(x => x.CreatedAtUtc <= toDt);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var kw = $"%{query.Q.Trim()}%";
            qable = qable.Where(x =>
                EF.Functions.Like(x.EntityCode, kw) ||
                EF.Functions.Like(x.EntityName, kw) ||
                EF.Functions.Like(x.Summary, kw) ||
                EF.Functions.Like(x.Actor, kw) ||
                EF.Functions.Like(x.DiffJson, kw));
        }

        var total = await qable.CountAsync(ct);
        var rows = await qable
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var allTypes = await db.EntityAuditLogs
            .AsNoTracking()
            .Select(x => x.EntityType)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(ct);

        var totalAll = await db.EntityAuditLogs.AsNoTracking().CountAsync(ct);
        var productEvents = await db.EntityAuditLogs.AsNoTracking().CountAsync(x => x.EntityType == "Product", ct);
        var bomEvents = await db.EntityAuditLogs.AsNoTracking().CountAsync(x => x.EntityType == "BomLine", ct);
        var priceEvents = await db.EntityAuditLogs.AsNoTracking().CountAsync(x => x.EntityType == "SpecPrice", ct);

        var items = rows.Select(ToEntry).ToList();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));

        return new AuditPagedResult(
            Items: items,
            Total: total,
            Page: page,
            PageSize: pageSize,
            TotalPages: totalPages,
            EntityTypes: allTypes,
            Summary: new
            {
                totalEvents = totalAll,
                filteredEvents = total,
                productEvents,
                bomEvents,
                priceEvents
            });
    }

    public async Task<AuditDiff?> GetDiffAsync(long entryId, CancellationToken ct = default)
    {
        var log = await db.EntityAuditLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == entryId, ct);
        if (log == null) return null;

        var before = DeserializeDict(log.BeforeJson);
        var after = DeserializeDict(log.AfterJson);
        var changes = ComputeFieldDiffs(before, after, log.EntityType);

        return new AuditDiff
        {
            EntryId = log.Id,
            EntityType = log.EntityType,
            EntityId = log.EntityId,
            EntityCode = log.EntityCode,
            EntityName = log.EntityName,
            Action = log.Action,
            ActionLabel = log.ActionLabel,
            Actor = log.Actor,
            ActorRole = log.ActorRole,
            Summary = log.Summary,
            CreatedAtUtc = log.CreatedAtUtc,
            BeforeJson = log.BeforeJson,
            AfterJson = log.AfterJson,
            Before = before,
            After = after,
            Changes = changes,
            ChangedCount = changes.Count(c => !string.Equals(c.ChangeType, "unchanged", StringComparison.OrdinalIgnoreCase)),
            TotalFieldCount = changes.Count
        };
    }

    public async Task<RestorePreviewResult?> PreviewRestoreAsync(long entryId, CancellationToken ct = default)
    {
        var log = await db.EntityAuditLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == entryId, ct);
        if (log == null) return null;

        var targetRestore = DeserializeDict(log.BeforeJson);
        var hasBefore = targetRestore.Count > 0 && !string.Equals(log.Action, "Create", StringComparison.OrdinalIgnoreCase);

        if (!hasBefore)
        {
            return new RestorePreviewResult
            {
                EntryId = log.Id,
                EntityType = log.EntityType,
                EntityId = log.EntityId,
                EntityCode = log.EntityCode,
                EntityName = log.EntityName,
                CanRestore = false,
                IsNoOp = false,
                DryRun = true,
                BlockedReason = "Bản ghi khởi tạo (Create) không có ảnh chụp trước đó để mô phỏng khôi phục.",
                Summary = "Không thể khôi phục ngược lại trước thời điểm tạo mới.",
                BeforeJson = log.BeforeJson,
                AfterJson = log.AfterJson,
                CurrentValues = DeserializeDict(log.AfterJson),
                RestoredValues = new Dictionary<string, object?>(),
                Changes = [],
                ChangedCount = 0
            };
        }

        Dictionary<string, object?> currentValues;
        string? warning = null;
        var canRestore = true;
        string? blockedReason = null;

        if (string.Equals(log.EntityType, "Product", StringComparison.OrdinalIgnoreCase))
        {
            Product? live = null;
            if (int.TryParse(log.EntityId, out var pid))
                live = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct);
            live ??= await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Code == log.EntityCode, ct);

            if (live == null)
            {
                currentValues = new Dictionary<string, object?>();
                warning = "Sản phẩm hiện không còn tồn tại trong DB (có thể đã bị xóa). Mô phỏng khôi phục theo ảnh chụp gốc.";
                canRestore = false;
                blockedReason = "Sản phẩm không còn tồn tại trong danh mục hiện hành.";
            }
            else
            {
                currentValues = BuildProductSnapshot(live);
            }
        }
        else if (string.Equals(log.EntityType, "SpecPrice", StringComparison.OrdinalIgnoreCase))
        {
            SpecPrice? live = null;
            if (int.TryParse(log.EntityId, out var spId))
                live = await db.SpecPrices.AsNoTracking().FirstOrDefaultAsync(s => s.Id == spId, ct);

            if (live == null)
            {
                currentValues = new Dictionary<string, object?>();
                warning = "Cấu hình giá quy cách hiện không còn tồn tại trong DB.";
                canRestore = false;
                blockedReason = "Cấu hình giá đã bị xóa khỏi hệ thống.";
            }
            else
            {
                currentValues = BuildSpecPriceSnapshot(live);
            }
        }
        else if (string.Equals(log.EntityType, "BomLine", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(log.EntityId, out var pid))
            {
                var prod = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct);
                var lines = await db.BomLines.AsNoTracking().Where(b => b.ProductId == pid).ToListAsync(ct);
                currentValues = BuildBomSnapshot(prod?.Code ?? log.EntityCode, lines);
                warning = "Định mức BOM hỗ trợ xem trước đối chiếu. Để khôi phục BOM, vui lòng xác nhận hoặc chỉnh trực tiếp trên màn Cấu trúc BOM.";
            }
            else
            {
                currentValues = new Dictionary<string, object?>();
                canRestore = false;
                blockedReason = "Không xác định được ID sản phẩm cha của định mức BOM.";
            }
        }
        else
        {
            currentValues = DeserializeDict(log.AfterJson);
            canRestore = false;
            blockedReason = $"Loại thực thể \"{log.EntityType}\" hiện chỉ hỗ trợ xem trước đối chiếu.";
        }

        var changes = ComputeFieldDiffs(currentValues, targetRestore, log.EntityType);
        var changedCount = changes.Count(c => !string.Equals(c.ChangeType, "unchanged", StringComparison.OrdinalIgnoreCase));
        var isNoOp = canRestore && changedCount == 0;

        var summary = !canRestore
            ? (blockedReason ?? "Không thể áp dụng khôi phục tự động.")
            : isNoOp
                ? "Dữ liệu hiện tại trong DB đã khớp hoàn toàn với phiên bản trước thay đổi (0 trường khác biệt)."
                : $"Mô phỏng khôi phục (Dry-run): sẽ hoàn nguyên {changedCount} trường về trạng thái trước nhật ký #{log.Id}.";

        return new RestorePreviewResult
        {
            EntryId = log.Id,
            EntityType = log.EntityType,
            EntityId = log.EntityId,
            EntityCode = log.EntityCode,
            EntityName = log.EntityName,
            CanRestore = canRestore,
            IsNoOp = isNoOp,
            DryRun = true,
            BlockedReason = blockedReason,
            Summary = summary,
            Warning = warning,
            BeforeJson = JsonSerializer.Serialize(currentValues, JsonOpts),
            AfterJson = JsonSerializer.Serialize(targetRestore, JsonOpts),
            CurrentValues = currentValues,
            RestoredValues = targetRestore,
            Changes = changes,
            ChangedCount = changedCount
        };
    }

    public async Task<(bool Ok, string Message, AuditDiff? AppliedDiff)> ApplyRestoreAsync(long entryId, string actor, string actorRole, CancellationToken ct = default)
    {
        var preview = await PreviewRestoreAsync(entryId, ct);
        if (preview == null) return (false, "Không tìm thấy bản ghi nhật ký kiểm toán.", null);
        if (!preview.CanRestore) return (false, preview.BlockedReason ?? "Không thể khôi phục bản ghi này.", null);
        if (preview.IsNoOp) return (true, "Dữ liệu hiện tại đã khớp trạng thái trước thay đổi.", null);

        var target = preview.RestoredValues;
        if (string.Equals(preview.EntityType, "Product", StringComparison.OrdinalIgnoreCase))
        {
            Product? prod = null;
            if (int.TryParse(preview.EntityId, out var pid))
                prod = await db.Products.FirstOrDefaultAsync(p => p.Id == pid, ct);
            prod ??= await db.Products.FirstOrDefaultAsync(p => p.Code == preview.EntityCode, ct);
            if (prod == null) return (false, "Không tìm thấy sản phẩm để khôi phục.", null);

            ApplyProductSnapshot(prod, target, actor);
            await db.SaveChangesAsync(ct);

            var latest = await db.EntityAuditLogs.AsNoTracking()
                .Where(x => x.EntityType == "Product" && x.EntityId == prod.Id.ToString())
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync(ct);
            var diff = latest != null ? await GetDiffAsync(latest.Id, ct) : null;
            return (true, $"Đã khôi phục {prod.Code} về trạng thái trước nhật ký #{entryId}.", diff);
        }

        if (string.Equals(preview.EntityType, "SpecPrice", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(preview.EntityId, out var spId))
                return (false, "ID bảng giá không hợp lệ.", null);
            var sp = await db.SpecPrices.FirstOrDefaultAsync(s => s.Id == spId, ct);
            if (sp == null) return (false, "Không tìm thấy bảng giá để khôi phục.", null);

            ApplySpecPriceSnapshot(sp, target, actor);
            await db.SaveChangesAsync(ct);

            var latest = await db.EntityAuditLogs.AsNoTracking()
                .Where(x => x.EntityType == "SpecPrice" && x.EntityId == sp.Id.ToString())
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync(ct);
            var diff = latest != null ? await GetDiffAsync(latest.Id, ct) : null;
            return (true, $"Đã khôi phục bảng giá {sp.SpecCode} ({sp.UnitCode}) về trạng thái trước nhật ký #{entryId}.", diff);
        }

        return (false, $"Chưa hỗ trợ khôi phục tự động cho loại thực thể \"{preview.EntityType}\".", null);
    }

    // ==================== Snapshot & Diff Helpers (Shared by Interceptor & Seeder) ====================

    public static Dictionary<string, object?> BuildProductSnapshot(Product p) => new(StringComparer.Ordinal)
    {
        ["Code"] = p.Code,
        ["ProductCodeUser"] = p.ProductCodeUser,
        ["Name"] = p.Name,
        ["ProductNameEn"] = p.ProductNameEn,
        ["ProductType"] = p.ProductType,
        ["ProductLevelSys"] = p.ProductLevelSys,
        ["GroupId"] = p.GroupId,
        ["BrandCode"] = p.BrandCode,
        ["BrandName"] = p.BrandName,
        ["Uom"] = p.Uom,
        ["ValConvert"] = p.ValConvert,
        ["Barcode"] = p.Barcode,
        ["VatRateCode"] = p.VatRateCode,
        ["Gtin"] = p.Gtin,
        ["CostPrice"] = p.CostPrice,
        ["SalePrice"] = p.SalePrice,
        ["FlagSell"] = p.FlagSell,
        ["FlagBuy"] = p.FlagBuy,
        ["QtyMinSt"] = p.QtyMinSt,
        ["QtyEffSt"] = p.QtyEffSt,
        ["QtyMaxSt"] = p.QtyMaxSt,
        ["FlagSerial"] = p.FlagSerial,
        ["FlagLot"] = p.FlagLot,
        ["FlagFg"] = p.FlagFg,
        ["ProductStd"] = p.ProductStd,
        ["ProductExpiry"] = p.ProductExpiry,
        ["ProductQuyCach"] = p.ProductQuyCach,
        ["ProductOrigin"] = p.ProductOrigin,
        ["Description"] = p.Description,
        ["Status"] = p.Status.ToString(),
        ["ApprovalStatus"] = p.ApprovalStatus,
        ["WeightGram"] = p.WeightGram,
        ["LengthCm"] = p.LengthCm,
        ["WidthCm"] = p.WidthCm,
        ["HeightCm"] = p.HeightCm,
        ["CustomField1"] = p.CustomField1,
        ["CustomField2"] = p.CustomField2,
        ["CustomField3"] = p.CustomField3,
        ["CustomField4"] = p.CustomField4,
        ["CustomField5"] = p.CustomField5
    };

    public static Dictionary<string, object?> BuildProductSnapshotFromPropertyValues(PropertyValues vals) => new(StringComparer.Ordinal)
    {
        ["Code"] = vals.GetValue<string>(nameof(Product.Code)),
        ["ProductCodeUser"] = vals.GetValue<string?>(nameof(Product.ProductCodeUser)),
        ["Name"] = vals.GetValue<string>(nameof(Product.Name)),
        ["ProductNameEn"] = vals.GetValue<string?>(nameof(Product.ProductNameEn)),
        ["ProductType"] = vals.GetValue<string>(nameof(Product.ProductType)),
        ["ProductLevelSys"] = vals.GetValue<string>(nameof(Product.ProductLevelSys)),
        ["GroupId"] = vals.GetValue<int?>(nameof(Product.GroupId)),
        ["BrandCode"] = vals.GetValue<string?>(nameof(Product.BrandCode)),
        ["BrandName"] = vals.GetValue<string?>(nameof(Product.BrandName)),
        ["Uom"] = vals.GetValue<string>(nameof(Product.Uom)),
        ["ValConvert"] = vals.GetValue<decimal>(nameof(Product.ValConvert)),
        ["Barcode"] = vals.GetValue<string?>(nameof(Product.Barcode)),
        ["VatRateCode"] = vals.GetValue<string?>(nameof(Product.VatRateCode)),
        ["Gtin"] = vals.GetValue<string?>(nameof(Product.Gtin)),
        ["CostPrice"] = vals.GetValue<decimal>(nameof(Product.CostPrice)),
        ["SalePrice"] = vals.GetValue<decimal>(nameof(Product.SalePrice)),
        ["FlagSell"] = vals.GetValue<string>(nameof(Product.FlagSell)),
        ["FlagBuy"] = vals.GetValue<string>(nameof(Product.FlagBuy)),
        ["QtyMinSt"] = vals.GetValue<decimal>(nameof(Product.QtyMinSt)),
        ["QtyEffSt"] = vals.GetValue<decimal>(nameof(Product.QtyEffSt)),
        ["QtyMaxSt"] = vals.GetValue<decimal>(nameof(Product.QtyMaxSt)),
        ["FlagSerial"] = vals.GetValue<string>(nameof(Product.FlagSerial)),
        ["FlagLot"] = vals.GetValue<string>(nameof(Product.FlagLot)),
        ["FlagFg"] = vals.GetValue<string>(nameof(Product.FlagFg)),
        ["ProductStd"] = vals.GetValue<string?>(nameof(Product.ProductStd)),
        ["ProductExpiry"] = vals.GetValue<string?>(nameof(Product.ProductExpiry)),
        ["ProductQuyCach"] = vals.GetValue<string?>(nameof(Product.ProductQuyCach)),
        ["ProductOrigin"] = vals.GetValue<string?>(nameof(Product.ProductOrigin)),
        ["Description"] = vals.GetValue<string?>(nameof(Product.Description)),
        ["Status"] = vals.GetValue<ProductStatus>(nameof(Product.Status)).ToString(),
        ["ApprovalStatus"] = vals.GetValue<string>(nameof(Product.ApprovalStatus)),
        ["WeightGram"] = vals.GetValue<decimal>(nameof(Product.WeightGram)),
        ["LengthCm"] = vals.GetValue<decimal>(nameof(Product.LengthCm)),
        ["WidthCm"] = vals.GetValue<decimal>(nameof(Product.WidthCm)),
        ["HeightCm"] = vals.GetValue<decimal>(nameof(Product.HeightCm)),
        ["CustomField1"] = vals.GetValue<string?>(nameof(Product.CustomField1)),
        ["CustomField2"] = vals.GetValue<string?>(nameof(Product.CustomField2)),
        ["CustomField3"] = vals.GetValue<string?>(nameof(Product.CustomField3)),
        ["CustomField4"] = vals.GetValue<string?>(nameof(Product.CustomField4)),
        ["CustomField5"] = vals.GetValue<string?>(nameof(Product.CustomField5))
    };

    public static Dictionary<string, object?> BuildSpecPriceSnapshot(SpecPrice s) => new(StringComparer.Ordinal)
    {
        ["SpecCode"] = s.SpecCode,
        ["SpecName"] = s.SpecName,
        ["UnitCode"] = s.UnitCode,
        ["AreaCode"] = s.AreaCode ?? "ALL",
        ["CustomerGrpCode"] = s.CustomerGrpCode ?? "ALL",
        ["BuyPrice"] = s.BuyPrice,
        ["SellPrice"] = s.SellPrice,
        ["CurrencyCode"] = s.CurrencyCode,
        ["DiscountVnd"] = s.DiscountVnd,
        ["VatRateCode"] = s.VatRateCode,
        ["EffectDTimeStart"] = s.EffectDTimeStart,
        ["EffectDTimeEnd"] = s.EffectDTimeEnd,
        ["Remark"] = s.Remark,
        ["FlagActive"] = s.FlagActive,
        ["AllowBelowCostOverride"] = s.AllowBelowCostOverride
    };

    public static Dictionary<string, object?> BuildSpecPriceSnapshotFromPropertyValues(PropertyValues vals) => new(StringComparer.Ordinal)
    {
        ["SpecCode"] = vals.GetValue<string>(nameof(SpecPrice.SpecCode)),
        ["SpecName"] = vals.GetValue<string?>(nameof(SpecPrice.SpecName)),
        ["UnitCode"] = vals.GetValue<string>(nameof(SpecPrice.UnitCode)),
        ["AreaCode"] = vals.GetValue<string?>(nameof(SpecPrice.AreaCode)) ?? "ALL",
        ["CustomerGrpCode"] = vals.GetValue<string?>(nameof(SpecPrice.CustomerGrpCode)) ?? "ALL",
        ["BuyPrice"] = vals.GetValue<decimal>(nameof(SpecPrice.BuyPrice)),
        ["SellPrice"] = vals.GetValue<decimal>(nameof(SpecPrice.SellPrice)),
        ["CurrencyCode"] = vals.GetValue<string>(nameof(SpecPrice.CurrencyCode)),
        ["DiscountVnd"] = vals.GetValue<decimal>(nameof(SpecPrice.DiscountVnd)),
        ["VatRateCode"] = vals.GetValue<string?>(nameof(SpecPrice.VatRateCode)),
        ["EffectDTimeStart"] = vals.GetValue<string?>(nameof(SpecPrice.EffectDTimeStart)),
        ["EffectDTimeEnd"] = vals.GetValue<string?>(nameof(SpecPrice.EffectDTimeEnd)),
        ["Remark"] = vals.GetValue<string?>(nameof(SpecPrice.Remark)),
        ["FlagActive"] = vals.GetValue<string>(nameof(SpecPrice.FlagActive)),
        ["AllowBelowCostOverride"] = vals.GetValue<bool>(nameof(SpecPrice.AllowBelowCostOverride))
    };

    public static Dictionary<string, object?> BuildProductUnitSnapshotFromPropertyValues(PropertyValues vals) => new(StringComparer.Ordinal)
    {
        ["ProductId"] = vals.GetValue<int>(nameof(ProductUnit.ProductId)),
        ["UnitCode"] = vals.GetValue<string>(nameof(ProductUnit.UnitCode)),
        ["ValConvert"] = vals.GetValue<decimal>(nameof(ProductUnit.ValConvert)),
        ["UpBuy"] = vals.GetValue<decimal>(nameof(ProductUnit.UpBuy)),
        ["UpSell"] = vals.GetValue<decimal>(nameof(ProductUnit.UpSell)),
        ["FlagSell"] = vals.GetValue<string>(nameof(ProductUnit.FlagSell)),
        ["FlagBuy"] = vals.GetValue<string>(nameof(ProductUnit.FlagBuy)),
        ["ProductLevelSys"] = vals.GetValue<string>(nameof(ProductUnit.ProductLevelSys))
    };

    public static Dictionary<string, object?> BuildProductVariantSnapshotFromPropertyValues(PropertyValues vals) => new(StringComparer.Ordinal)
    {
        ["ProductId"] = vals.GetValue<int>(nameof(ProductVariant.ProductId)),
        ["SkuCode"] = vals.GetValue<string>(nameof(ProductVariant.SkuCode)),
        ["Color"] = vals.GetValue<string>(nameof(ProductVariant.Color)),
        ["Size"] = vals.GetValue<string>(nameof(ProductVariant.Size)),
        ["SpecLabel"] = vals.GetValue<string?>(nameof(ProductVariant.SpecLabel)),
        ["CostPrice"] = vals.GetValue<decimal>(nameof(ProductVariant.CostPrice)),
        ["SalePrice"] = vals.GetValue<decimal>(nameof(ProductVariant.SalePrice)),
        ["StockQty"] = vals.GetValue<int>(nameof(ProductVariant.StockQty)),
        ["Barcode"] = vals.GetValue<string?>(nameof(ProductVariant.Barcode)),
        ["FlagActive"] = vals.GetValue<string>(nameof(ProductVariant.FlagActive))
    };

    public static Dictionary<string, object?> BuildBomSnapshot(string productCode, IEnumerable<BomLine> lines)
    {
        var ordered = lines.OrderBy(l => l.ComponentCode, StringComparer.OrdinalIgnoreCase).ToList();
        var totalBuy = ordered.Sum(l => l.Quantity * (1m + l.ScrapPct / 100m) * l.UpBuy);
        var totalSell = ordered.Sum(l => l.Quantity * l.UpSell);
        var summary = ordered.Count == 0
            ? "—"
            : string.Join("; ", ordered.Select(l => $"{l.ComponentCode} x{l.Quantity.ToString("0.###", CultureInfo.InvariantCulture)} {l.Uom} (vốn {l.UpBuy:0.##}, hao {l.ScrapPct:0.##}%)"));

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ProductCode"] = productCode,
            ["ComponentCount"] = ordered.Count,
            ["TotalBuyAmount"] = Math.Round(totalBuy, 2),
            ["TotalSellAmount"] = Math.Round(totalSell, 2),
            ["ComponentsSummary"] = summary
        };
    }

    public static List<FieldChange> ComputeFieldDiffs(
        IReadOnlyDictionary<string, object?> before,
        IReadOnlyDictionary<string, object?> after,
        string entityType = "")
    {
        var keys = before.Keys.Union(after.Keys, StringComparer.Ordinal).ToList();
        var result = new List<FieldChange>(keys.Count);
        foreach (var k in keys)
        {
            before.TryGetValue(k, out var bv);
            after.TryGetValue(k, out var av);
            var oldStr = FormatScalar(bv);
            var newStr = FormatScalar(av);
            var eq = ValuesEqual(bv, av);

            string changeType;
            if (eq)
            {
                changeType = "unchanged";
            }
            else if (IsEmpty(bv) && !IsEmpty(av))
            {
                changeType = "added";
            }
            else if (!IsEmpty(bv) && IsEmpty(av))
            {
                changeType = "removed";
            }
            else
            {
                changeType = "changed";
            }

            result.Add(new FieldChange
            {
                Field = k,
                Label = FieldLabels.TryGetValue(k, out var lbl) ? lbl : k,
                OldValue = oldStr,
                NewValue = newStr,
                ChangeType = changeType
            });
        }
        return result;
    }

    public static EntityAuditLog BuildAuditLogRecord(
        Guid orgId,
        string entityType,
        string entityId,
        string entityCode,
        string entityName,
        string action,
        string actionLabel,
        string actor,
        string actorRole,
        Dictionary<string, object?> before,
        Dictionary<string, object?> after,
        DateTime? createdAtUtc = null,
        string? customSummary = null)
    {
        var changes = ComputeFieldDiffs(before, after, entityType);
        var changedOnly = changes.Where(c => !string.Equals(c.ChangeType, "unchanged", StringComparison.OrdinalIgnoreCase)).ToList();
        var summary = customSummary;
        if (string.IsNullOrWhiteSpace(summary))
        {
            summary = changedOnly.Count == 0
                ? actionLabel
                : $"{actionLabel}: {string.Join(", ", changedOnly.Take(4).Select(c => c.Label))}{(changedOnly.Count > 4 ? $" (+{changedOnly.Count - 4} trường)" : "")}";
        }

        return new EntityAuditLog
        {
            OrgId = orgId,
            EntityType = entityType,
            EntityId = entityId,
            EntityCode = entityCode,
            EntityName = entityName,
            Action = action,
            ActionLabel = actionLabel,
            Actor = string.IsNullOrWhiteSpace(actor) ? "system" : actor,
            ActorRole = actorRole,
            Summary = summary,
            BeforeJson = JsonSerializer.Serialize(before, JsonOpts),
            AfterJson = JsonSerializer.Serialize(after, JsonOpts),
            DiffJson = JsonSerializer.Serialize(changedOnly, JsonOpts),
            ChangedFieldCount = changedOnly.Count,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };
    }

    private static EntityAuditEntry ToEntry(EntityAuditLog log)
    {
        var before = DeserializeDict(log.BeforeJson);
        var after = DeserializeDict(log.AfterJson);
        var changes = DeserializeChanges(log.DiffJson);
        if (changes.Count == 0 && (before.Count > 0 || after.Count > 0))
        {
            changes = ComputeFieldDiffs(before, after, log.EntityType)
                .Where(c => !string.Equals(c.ChangeType, "unchanged", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        return new EntityAuditEntry
        {
            Id = log.Id,
            EntityType = log.EntityType,
            EntityId = log.EntityId,
            EntityCode = log.EntityCode,
            EntityName = log.EntityName,
            Action = log.Action,
            ActionLabel = log.ActionLabel,
            Actor = log.Actor,
            ActorRole = log.ActorRole,
            Summary = log.Summary,
            ChangedFieldCount = log.ChangedFieldCount,
            BeforeJson = log.BeforeJson,
            AfterJson = log.AfterJson,
            Before = before,
            After = after,
            Changes = changes,
            CreatedAtUtc = log.CreatedAtUtc
        };
    }

    private static Dictionary<string, object?> DeserializeDict(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, object?>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return new Dictionary<string, object?>(StringComparer.Ordinal);
            var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var prop in doc.RootElement.EnumerateObject())
                dict[prop.Name] = UnwrapJsonElement(prop.Value);
            return dict;
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"[MiniPIM.Audit] Invalid snapshot JSON ignored: {ex.Message}");
            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }
    }

    private static List<FieldChange> DeserializeChanges(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<FieldChange>>(json, JsonOpts) ?? [];
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"[MiniPIM.Audit] Invalid diff JSON ignored: {ex.Message}");
            return [];
        }
    }

    private static object? UnwrapJsonElement(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => el.TryGetDecimal(out var dec) ? dec : el.GetDouble(),
        JsonValueKind.String => el.GetString(),
        _ => el.GetRawText()
    };

    private static bool IsEmpty(object? val)
    {
        if (val is null) return true;
        if (val is string s) return string.IsNullOrEmpty(s);
        return false;
    }

    private static bool ValuesEqual(object? a, object? b)
    {
        if (IsEmpty(a) && IsEmpty(b)) return true;
        if (IsEmpty(a) || IsEmpty(b)) return false;
        if (TryAsDecimal(a, out var da) && TryAsDecimal(b, out var dbVal))
            return da == dbVal;
        return string.Equals(FormatScalar(a), FormatScalar(b), StringComparison.Ordinal);
    }

    private static bool TryAsDecimal(object? v, out decimal d)
    {
        switch (v)
        {
            case decimal dec: d = dec; return true;
            case int i: d = i; return true;
            case long l: d = l; return true;
            case double dbl: d = (decimal)dbl; return true;
            case float flt: d = (decimal)flt; return true;
            default: d = 0m; return false;
        }
    }

    private static string? FormatScalar(object? val) => val switch
    {
        null => null,
        bool b => b ? "true" : "false",
        decimal d => d.ToString("0.####", CultureInfo.InvariantCulture),
        double dbl => dbl.ToString("0.####", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        _ => val.ToString()
    };

    private static void ApplyProductSnapshot(Product p, IReadOnlyDictionary<string, object?> snap, string actor)
    {
        string? Str(string k) => snap.TryGetValue(k, out var v) ? v?.ToString() : null;
        decimal Dec(string k, decimal fb) => snap.TryGetValue(k, out var v) && TryAsDecimal(v, out var d) ? d : fb;
        int? IntN(string k) => snap.TryGetValue(k, out var v) && TryAsDecimal(v, out var d) ? (int)d : null;

        if (!string.IsNullOrWhiteSpace(Str("Name"))) p.Name = Str("Name")!;
        if (snap.ContainsKey("ProductNameEn")) p.ProductNameEn = Str("ProductNameEn");
        if (!string.IsNullOrWhiteSpace(Str("ProductType"))) p.ProductType = Str("ProductType")!;
        if (snap.ContainsKey("GroupId")) p.GroupId = IntN("GroupId");
        if (snap.ContainsKey("BrandCode")) p.BrandCode = Str("BrandCode");
        if (snap.ContainsKey("BrandName")) p.BrandName = Str("BrandName");
        if (!string.IsNullOrWhiteSpace(Str("Uom"))) p.Uom = Str("Uom")!;
        p.ValConvert = Dec("ValConvert", p.ValConvert);
        if (snap.ContainsKey("Barcode")) p.Barcode = Str("Barcode");
        if (snap.ContainsKey("VatRateCode")) p.VatRateCode = Str("VatRateCode");
        if (snap.ContainsKey("Gtin")) p.Gtin = Str("Gtin");
        p.CostPrice = Dec("CostPrice", p.CostPrice);
        p.SalePrice = Dec("SalePrice", p.SalePrice);
        if (!string.IsNullOrWhiteSpace(Str("FlagSell"))) p.FlagSell = Str("FlagSell")!;
        if (!string.IsNullOrWhiteSpace(Str("FlagBuy"))) p.FlagBuy = Str("FlagBuy")!;
        p.QtyMinSt = Dec("QtyMinSt", p.QtyMinSt);
        p.QtyEffSt = Dec("QtyEffSt", p.QtyEffSt);
        p.QtyMaxSt = Dec("QtyMaxSt", p.QtyMaxSt);
        if (!string.IsNullOrWhiteSpace(Str("FlagSerial"))) p.FlagSerial = Str("FlagSerial")!;
        if (!string.IsNullOrWhiteSpace(Str("FlagLot"))) p.FlagLot = Str("FlagLot")!;
        if (!string.IsNullOrWhiteSpace(Str("FlagFg"))) p.FlagFg = Str("FlagFg")!;
        if (snap.ContainsKey("ProductStd")) p.ProductStd = Str("ProductStd");
        if (snap.ContainsKey("ProductExpiry")) p.ProductExpiry = Str("ProductExpiry");
        if (snap.ContainsKey("ProductQuyCach")) p.ProductQuyCach = Str("ProductQuyCach");
        if (snap.ContainsKey("ProductOrigin")) p.ProductOrigin = Str("ProductOrigin");
        if (snap.ContainsKey("Description")) p.Description = Str("Description");
        if (Enum.TryParse<ProductStatus>(Str("Status"), true, out var st)) p.Status = st;
        if (!string.IsNullOrWhiteSpace(Str("ApprovalStatus"))) p.ApprovalStatus = Str("ApprovalStatus")!;
        p.WeightGram = Dec("WeightGram", p.WeightGram);
        p.LengthCm = Dec("LengthCm", p.LengthCm);
        p.WidthCm = Dec("WidthCm", p.WidthCm);
        p.HeightCm = Dec("HeightCm", p.HeightCm);
        if (snap.ContainsKey("CustomField1")) p.CustomField1 = Str("CustomField1");
        if (snap.ContainsKey("CustomField2")) p.CustomField2 = Str("CustomField2");
        if (snap.ContainsKey("CustomField3")) p.CustomField3 = Str("CustomField3");
        if (snap.ContainsKey("CustomField4")) p.CustomField4 = Str("CustomField4");
        if (snap.ContainsKey("CustomField5")) p.CustomField5 = Str("CustomField5");
        p.LuBy = actor;
        p.UpdatedAt = DateTime.Now;
    }

    private static void ApplySpecPriceSnapshot(SpecPrice s, IReadOnlyDictionary<string, object?> snap, string actor)
    {
        string? Str(string k) => snap.TryGetValue(k, out var v) ? v?.ToString() : null;
        decimal Dec(string k, decimal fb) => snap.TryGetValue(k, out var v) && TryAsDecimal(v, out var d) ? d : fb;

        if (!string.IsNullOrWhiteSpace(Str("SpecCode"))) s.SpecCode = Str("SpecCode")!;
        if (snap.ContainsKey("SpecName")) s.SpecName = Str("SpecName");
        if (!string.IsNullOrWhiteSpace(Str("UnitCode"))) s.UnitCode = Str("UnitCode")!;
        if (snap.ContainsKey("AreaCode")) s.AreaCode = Str("AreaCode") ?? "ALL";
        if (snap.ContainsKey("CustomerGrpCode")) s.CustomerGrpCode = Str("CustomerGrpCode") ?? "ALL";
        s.BuyPrice = Dec("BuyPrice", s.BuyPrice);
        s.SellPrice = Dec("SellPrice", s.SellPrice);
        if (!string.IsNullOrWhiteSpace(Str("CurrencyCode"))) s.CurrencyCode = Str("CurrencyCode")!;
        s.DiscountVnd = Dec("DiscountVnd", s.DiscountVnd);
        if (snap.ContainsKey("VatRateCode")) s.VatRateCode = Str("VatRateCode");
        if (snap.ContainsKey("EffectDTimeStart")) s.EffectDTimeStart = Str("EffectDTimeStart");
        if (snap.ContainsKey("EffectDTimeEnd")) s.EffectDTimeEnd = Str("EffectDTimeEnd");
        if (snap.ContainsKey("Remark")) s.Remark = Str("Remark");
        if (!string.IsNullOrWhiteSpace(Str("FlagActive"))) s.FlagActive = Str("FlagActive")!;
        if (snap.TryGetValue("AllowBelowCostOverride", out var ov) && ov is bool b) s.AllowBelowCostOverride = b;
        s.LogLUBy = actor;
        s.LogLUDTimeUtc = DateTime.UtcNow;
    }
}

/// <summary>
/// EF Core SaveChangesInterceptor tự động ghi vết BeforeJson / AfterJson / FieldChange
/// khi thay đổi Product, BomLine, SpecPrice, ProductUnit, ProductVariant.
/// </summary>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    public static readonly AuditSaveChangesInterceptor Instance = new();

    private sealed class PendingCapture
    {
        public required Func<string> ResolveEntityId { get; init; }
        public required string EntityType { get; init; }
        public required string EntityCode { get; init; }
        public required string EntityName { get; init; }
        public required string Action { get; init; }
        public required string ActionLabel { get; init; }
        public required string Actor { get; init; }
        public required string ActorRole { get; init; }
        public required Dictionary<string, object?> Before { get; init; }
        public required Dictionary<string, object?> After { get; init; }
        public string? CustomSummary { get; init; }
    }

    private static readonly ConditionalWeakTable<DbContext, List<PendingCapture>> PendingTable = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        CaptureChanges(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        CaptureChanges(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PersistPendingAudits(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await PersistPendingAuditsAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private static void CaptureChanges(DbContext? ctx)
    {
        if (ctx is not AppDbContext db || db.SuppressAuditCapture || db.IsSavingAuditLogs) return;

        var (ctxActor, ctxRole) = db.ResolveAuditActor();
        var captures = new List<PendingCapture>();
        var deletedProductIds = new HashSet<int>();

        foreach (var entry in db.ChangeTracker.Entries<Product>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            var p = entry.Entity;
            if (entry.State == EntityState.Deleted) deletedProductIds.Add(p.Id);

            var before = entry.State == EntityState.Added
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildProductSnapshotFromPropertyValues(entry.OriginalValues);
            var after = entry.State == EntityState.Deleted
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildProductSnapshotFromPropertyValues(entry.CurrentValues);

            if (entry.State == EntityState.Modified)
            {
                var diffs = AuditTrailService.ComputeFieldDiffs(before, after, "Product");
                if (diffs.All(d => d.ChangeType == "unchanged")) continue;
            }

            var isWorkflow = entry.State == EntityState.Modified &&
                             !string.Equals(
                                 entry.OriginalValues.GetValue<string>(nameof(Product.ApprovalStatus)),
                                 entry.CurrentValues.GetValue<string>(nameof(Product.ApprovalStatus)),
                                 StringComparison.Ordinal);

            var action = entry.State switch
            {
                EntityState.Added => "Create",
                EntityState.Deleted => "Delete",
                _ => isWorkflow ? "Workflow" : "Update"
            };
            var actionLabel = action switch
            {
                "Create" => "Tạo mới sản phẩm (SKU)",
                "Delete" => "Xóa sản phẩm (SKU)",
                "Workflow" => "Chuyển trạng thái phê duyệt SKU",
                _ => "Cập nhật thông tin SKU"
            };

            var actor = !string.IsNullOrWhiteSpace(ctxActor) && ctxActor != "system"
                ? ctxActor
                : (!string.IsNullOrWhiteSpace(p.LuBy) ? p.LuBy! : (p.CreateBy ?? "system"));

            captures.Add(new PendingCapture
            {
                ResolveEntityId = () => p.Id.ToString(CultureInfo.InvariantCulture),
                EntityType = "Product",
                EntityCode = p.Code,
                EntityName = p.Name,
                Action = action,
                ActionLabel = actionLabel,
                Actor = actor,
                ActorRole = ctxRole,
                Before = before,
                After = after
            });
        }

        foreach (var entry in db.ChangeTracker.Entries<SpecPrice>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            var s = entry.Entity;
            var before = entry.State == EntityState.Added
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildSpecPriceSnapshotFromPropertyValues(entry.OriginalValues);
            var after = entry.State == EntityState.Deleted
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildSpecPriceSnapshotFromPropertyValues(entry.CurrentValues);

            if (entry.State == EntityState.Modified)
            {
                var diffs = AuditTrailService.ComputeFieldDiffs(before, after, "SpecPrice");
                if (diffs.All(d => d.ChangeType == "unchanged")) continue;
            }

            var action = entry.State switch
            {
                EntityState.Added => "Create",
                EntityState.Deleted => "Delete",
                _ => "Update"
            };
            var actionLabel = action switch
            {
                "Create" => "Thêm chính sách giá quy cách",
                "Delete" => "Xóa chính sách giá quy cách",
                _ => "Cập nhật bảng giá quy cách"
            };
            var actor = !string.IsNullOrWhiteSpace(ctxActor) && ctxActor != "system"
                ? ctxActor
                : (s.LogLUBy ?? "system");

            captures.Add(new PendingCapture
            {
                ResolveEntityId = () => s.Id.ToString(CultureInfo.InvariantCulture),
                EntityType = "SpecPrice",
                EntityCode = s.SpecCode,
                EntityName = $"{s.SpecCode} ({s.UnitCode} · {s.AreaCode ?? "ALL"})",
                Action = action,
                ActionLabel = actionLabel,
                Actor = actor,
                ActorRole = ctxRole,
                Before = before,
                After = after
            });
        }

        // Aggregate BomLine mutations per Product
        var bomEntries = db.ChangeTracker.Entries<BomLine>().ToList();
        var mutatedBomProductIds = bomEntries
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity.ProductId)
            .Distinct()
            .Where(pid => !deletedProductIds.Contains(pid))
            .ToList();

        foreach (var pid in mutatedBomProductIds)
        {
            var group = bomEntries.Where(e => e.Entity.ProductId == pid).ToList();
            var prodEntry = db.ChangeTracker.Entries<Product>().FirstOrDefault(pe => pe.Entity.Id == pid || pe.Entity.Bom.Any(b => group.Any(g => ReferenceEquals(g.Entity, b))));
            var prodEntity = prodEntry?.Entity ?? (pid > 0 ? db.Products.Local.FirstOrDefault(p => p.Id == pid) : null);
            var prodCode = prodEntity?.Code ?? group.Select(g => g.Entity.ProductCodeParent).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) ?? $"SP#{pid}";
            var prodName = prodEntity?.Name ?? prodCode;

            var oldLines = new List<BomLine>();
            var newLines = new List<BomLine>();
            foreach (var ge in group)
            {
                if (ge.State is EntityState.Deleted or EntityState.Modified or EntityState.Unchanged)
                {
                    oldLines.Add(new BomLine
                    {
                        ComponentCode = ge.OriginalValues.GetValue<string>(nameof(BomLine.ComponentCode)),
                        ComponentName = ge.OriginalValues.GetValue<string>(nameof(BomLine.ComponentName)),
                        Quantity = ge.OriginalValues.GetValue<decimal>(nameof(BomLine.Quantity)),
                        ScrapPct = ge.OriginalValues.GetValue<decimal>(nameof(BomLine.ScrapPct)),
                        Uom = ge.OriginalValues.GetValue<string>(nameof(BomLine.Uom)),
                        UpBuy = ge.OriginalValues.GetValue<decimal>(nameof(BomLine.UpBuy)),
                        UpSell = ge.OriginalValues.GetValue<decimal>(nameof(BomLine.UpSell))
                    });
                }
                if (ge.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged)
                {
                    newLines.Add(new BomLine
                    {
                        ComponentCode = ge.CurrentValues.GetValue<string>(nameof(BomLine.ComponentCode)),
                        ComponentName = ge.CurrentValues.GetValue<string>(nameof(BomLine.ComponentName)),
                        Quantity = ge.CurrentValues.GetValue<decimal>(nameof(BomLine.Quantity)),
                        ScrapPct = ge.CurrentValues.GetValue<decimal>(nameof(BomLine.ScrapPct)),
                        Uom = ge.CurrentValues.GetValue<string>(nameof(BomLine.Uom)),
                        UpBuy = ge.CurrentValues.GetValue<decimal>(nameof(BomLine.UpBuy)),
                        UpSell = ge.CurrentValues.GetValue<decimal>(nameof(BomLine.UpSell))
                    });
                }
            }

            var before = oldLines.Count == 0
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildBomSnapshot(prodCode, oldLines);
            var after = newLines.Count == 0
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildBomSnapshot(prodCode, newLines);

            var diffs = AuditTrailService.ComputeFieldDiffs(before, after, "BomLine");
            if (diffs.All(d => d.ChangeType == "unchanged")) continue;

            var actor = !string.IsNullOrWhiteSpace(ctxActor) && ctxActor != "system"
                ? ctxActor
                : (group.Select(g => g.Entity.LogLUBy).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "system");

            captures.Add(new PendingCapture
            {
                ResolveEntityId = () => (prodEntity?.Id ?? pid).ToString(CultureInfo.InvariantCulture),
                EntityType = "BomLine",
                EntityCode = prodCode,
                EntityName = $"Định mức BOM — {prodName}",
                Action = "BomUpdate",
                ActionLabel = "Cập nhật định mức BOM",
                Actor = actor,
                ActorRole = ctxRole,
                Before = before,
                After = after
            });
        }

        // ProductVariant
        foreach (var entry in db.ChangeTracker.Entries<ProductVariant>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            var v = entry.Entity;
            if (deletedProductIds.Contains(v.ProductId)) continue;

            var before = entry.State == EntityState.Added
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildProductVariantSnapshotFromPropertyValues(entry.OriginalValues);
            var after = entry.State == EntityState.Deleted
                ? new Dictionary<string, object?>(StringComparer.Ordinal)
                : AuditTrailService.BuildProductVariantSnapshotFromPropertyValues(entry.CurrentValues);

            if (entry.State == EntityState.Modified &&
                AuditTrailService.ComputeFieldDiffs(before, after, "ProductVariant").All(d => d.ChangeType == "unchanged"))
                continue;

            var action = entry.State == EntityState.Added ? "Create" : entry.State == EntityState.Deleted ? "Delete" : "Update";
            var actionLabel = action switch
            {
                "Create" => "Tạo biến thể SKU",
                "Delete" => "Xóa biến thể SKU",
                _ => "Cập nhật biến thể SKU"
            };

            captures.Add(new PendingCapture
            {
                ResolveEntityId = () => v.Id.ToString(CultureInfo.InvariantCulture),
                EntityType = "ProductVariant",
                EntityCode = v.SkuCode,
                EntityName = $"Biến thể {v.SkuCode} ({v.Color}/{v.Size})",
                Action = action,
                ActionLabel = actionLabel,
                Actor = ctxActor,
                ActorRole = ctxRole,
                Before = before,
                After = after
            });
        }

        if (captures.Count > 0)
        {
            PendingTable.Remove(db);
            PendingTable.Add(db, captures);
        }
    }

    private static void PersistPendingAudits(DbContext? ctx)
    {
        if (ctx is not AppDbContext db || db.SuppressAuditCapture || db.IsSavingAuditLogs) return;
        if (!PendingTable.TryGetValue(db, out var captures) || captures.Count == 0) return;
        PendingTable.Remove(db);

        var logs = BuildLogs(db.CurrentOrgId, captures);
        db.IsSavingAuditLogs = true;
        try
        {
            db.EntityAuditLogs.AddRange(logs);
            db.SaveChanges();
        }
        finally
        {
            db.IsSavingAuditLogs = false;
        }
    }

    private static async Task PersistPendingAuditsAsync(DbContext? ctx, CancellationToken ct)
    {
        if (ctx is not AppDbContext db || db.SuppressAuditCapture || db.IsSavingAuditLogs) return;
        if (!PendingTable.TryGetValue(db, out var captures) || captures.Count == 0) return;
        PendingTable.Remove(db);

        var logs = BuildLogs(db.CurrentOrgId, captures);
        db.IsSavingAuditLogs = true;
        try
        {
            db.EntityAuditLogs.AddRange(logs);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.IsSavingAuditLogs = false;
        }
    }

    private static List<EntityAuditLog> BuildLogs(Guid orgId, List<PendingCapture> captures) =>
        captures.Select(c => AuditTrailService.BuildAuditLogRecord(
            orgId,
            c.EntityType,
            c.ResolveEntityId(),
            c.EntityCode,
            c.EntityName,
            c.Action,
            c.ActionLabel,
            c.Actor,
            c.ActorRole,
            c.Before,
            c.After,
            DateTime.UtcNow,
            c.CustomSummary)).ToList();
}
