using MiniPIM.Models;

namespace MiniPIM.Services;

/// <summary>
/// Chuẩn cây phân cấp địa bàn Mst_AreaExt (port 1:1 Mst_AreaExt.cs + Mst_AreaExtension.cs).
/// </summary>
public class MstAreaNode
{
    public MstArea Area { get; set; } = null!;
    public int HLevel { get; set; }
    public List<MstAreaNode> Children { get; set; } = [];

    public string HlevelTitle =>
        HLevel > 0 ? string.Concat(Enumerable.Repeat("|--", HLevel)) + Area.AreaName : Area.AreaName;

    public string HlevelCode =>
        HLevel > 0 ? string.Concat(Enumerable.Repeat("|--", HLevel)) + Area.AreaCode : Area.AreaCode;
}

/// <summary>
/// Helper nghiệp vụ thuần (dùng chung giữa Controller &amp; Unit Test):
/// - Dựng cây địa bàn Mst_AreaExt (ToFlatHierarchy).
/// - Tính công thức đơn hàng PO (TotalPriceAfterDiscount &amp; TotalValRemain).
/// - Chuẩn hóa auto-fill hóa đơn khách hàng (Mst_Customer.js:171-193).
/// - Sinh mã từ tên (genCode).
/// </summary>
public static class ProductCenterBiz
{
    public static readonly HashSet<string> ValidOrderPoStatuses = ["PENDING", "APPROVE", "DELIVERY", "FINISH", "CANCEL"];

    /// <summary>Port 1:1 Mst_AreaExtension.ToGroupBaseTree + ToFlatGroupBaseTree.</summary>
    public static List<MstAreaNode> BuildFlatAreaTree(IEnumerable<MstArea> areas)
    {
        var list = areas.OrderBy(a => a.AreaLevel).ThenBy(a => a.AreaCode).ToList();
        var byCode = list.ToDictionary(a => a.AreaCode, a => new MstAreaNode { Area = a }, StringComparer.OrdinalIgnoreCase);
        var roots = new List<MstAreaNode>();

        foreach (var a in list)
        {
            var node = byCode[a.AreaCode];
            var parentCode = (a.AreaCodeParent ?? "").Trim();
            if (string.IsNullOrEmpty(parentCode) || parentCode.Equals("ALL", StringComparison.OrdinalIgnoreCase)
                || !byCode.TryGetValue(parentCode, out var parentNode)
                || parentCode.Equals(a.AreaCode, StringComparison.OrdinalIgnoreCase))
            {
                roots.Add(node);
            }
            else
            {
                parentNode.Children.Add(node);
            }
        }

        var flat = new List<MstAreaNode>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(IEnumerable<MstAreaNode> nodes, int level)
        {
            foreach (var n in nodes)
            {
                if (!visited.Add(n.Area.AreaCode)) continue;
                n.HLevel = level;
                flat.Add(n);
                Walk(n.Children, level + 1);
            }
        }
        Walk(roots, 0);
        // Phòng trường hợp có chu trình dữ liệu cũ
        foreach (var n in byCode.Values)
            if (!visited.Contains(n.Area.AreaCode)) { n.HLevel = 0; flat.Add(n); }
        return flat;
    }

    /// <summary>
    /// Port 1:1 công thức BindDataOrd_Ord_OrderPO.cshtml:99,104:
    /// TotalPriceAfterDiscount = TotalValOrdActual - TotalValDiscountActual
    /// TotalValRemain = Math.Round(TotalPriceAfterDiscount - TotalValPaid, MidpointRounding.AwayFromZero)
    /// </summary>
    public static (decimal afterDiscount, decimal remain) ComputeOrderPoAmounts(decimal totalOrd, decimal totalDiscount, decimal totalPaid)
    {
        var afterDiscount = totalOrd - totalDiscount;
        var remain = Math.Round(afterDiscount - totalPaid, 0, MidpointRounding.AwayFromZero);
        return (afterDiscount, remain);
    }

    /// <summary>
    /// Port 1:1 Mst_Customer.js:171-193 (blur_Element):
    /// - InvoiceCustomerName ← ContactName (nếu trống)
    /// - InvoiceOrgName ← CustomerName (nếu trống)
    /// - InvoiceCustomerAddress ← CustomerAddress (nếu trống)
    /// - InvoiceEmailSend ← ContactEmail (nếu trống)
    /// </summary>
    public static void ApplyInvoiceAutoFill(Customer c)
    {
        if (string.IsNullOrWhiteSpace(c.InvoiceCustomerName) && !string.IsNullOrWhiteSpace(c.ContactName))
            c.InvoiceCustomerName = c.ContactName.Trim();
        if (string.IsNullOrWhiteSpace(c.InvoiceOrgName) && !string.IsNullOrWhiteSpace(c.CustomerName))
            c.InvoiceOrgName = c.CustomerName.Trim();
        if (string.IsNullOrWhiteSpace(c.InvoiceCustomerAddress) && !string.IsNullOrWhiteSpace(c.CustomerAddress))
            c.InvoiceCustomerAddress = c.CustomerAddress.Trim();
        if (string.IsNullOrWhiteSpace(c.InvoiceEmailSend) && !string.IsNullOrWhiteSpace(c.ContactEmail))
            c.InvoiceEmailSend = c.ContactEmail.Trim();
    }

    /// <summary>Sinh mã viết hoa không dấu từ tên (tương đương commonUtils.genCode ở Mst_Customer.js:450).</summary>
    public static string GenCodeFromTitle(string title, string prefix = "DF")
    {
        if (string.IsNullOrWhiteSpace(title)) return $"{prefix}{DateTime.UtcNow:HHmmssfff}";
        var norm = title.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in norm)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            var mapped = ch switch { 'đ' => 'd', 'Đ' => 'D', _ => ch };
            if (char.IsLetterOrDigit(mapped)) sb.Append(char.ToUpperInvariant(mapped));
            else if (mapped == ' ' || mapped == '-' || mapped == '_')
            {
                if (sb.Length > 0 && sb[^1] != '_') sb.Append('_');
            }
        }
        var res = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(res) ? $"{prefix}{DateTime.UtcNow:HHmmssfff}" : (res.Length > 32 ? res[..32] : res);
    }

    /// <summary>Cắt chuỗi hiển thị kèm dấu ... giống CUtils.CatChuoi ở BindDataOrd_Ord_OrderPO.cshtml:147.</summary>
    public static string Truncate(string? s, int maxLen)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
        return s[..maxLen] + "...";
    }

    private static readonly System.Text.RegularExpressions.Regex SafeCodeRx =
        new(@"^[a-zA-Z0-9\-_]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Port 1:1 CommonUtils.js:202 (checkCharSpecial) — mã không chứa ký tự đặc biệt ngoài [a-zA-Z0-9-_].</summary>
    public static bool IsValidCodeNoSpecialChars(string? code)
        => !string.IsNullOrWhiteSpace(code) && SafeCodeRx.IsMatch(code.Trim());

    /// <summary>Port 1:1 công thức thành tiền BOM ở ProductIngredient.cshtml:95-96 (UpAmount).</summary>
    public static (decimal amountBuy, decimal amountSell) ComputeBomAmounts(decimal qty, decimal upBuy, decimal upSell)
        => (Math.Round(qty * upBuy, 2, MidpointRounding.AwayFromZero),
            Math.Round(qty * upSell, 2, MidpointRounding.AwayFromZero));

    /// <summary>Tính tổng tiền mua và tổng tiền bán toàn bảng BOM (ProductIngredient.cshtml).</summary>
    public static (decimal totalBuyAmount, decimal totalSellAmount) ComputeBomTotals(IEnumerable<BomLine> lines)
    {
        decimal buy = 0, sell = 0;
        foreach (var l in lines)
        {
            var (ab, asell) = ComputeBomAmounts(l.Quantity, l.UpBuy, l.UpSell);
            buy += ab;
            sell += asell;
        }
        return (buy, sell);
    }

    /// <summary>Quy đổi mã thuế suất VAT (VAT10, VAT8, VAT5, VAT0, KCT) sang phần trăm số.</summary>
    public static decimal ParseVatPercent(string? vatRateCode) => (vatRateCode ?? "VAT10").Trim().ToUpperInvariant() switch
    {
        "VAT10" or "10" => 10m,
        "VAT8" or "8" => 8m,
        "VAT5" or "5" => 5m,
        "VAT0" or "0" or "KCT" => 0m,
        _ => 10m
    };

    /// <summary>
    /// Tính toán chi tiết 1 dòng OrderPoDtl và tổng hợp cho toàn đơn PO nhiều dòng SKU:
    /// LineSubtotal = Round(Qty * UnitPrice - DiscountAmount, 0)
    /// VatAmount = Round(LineSubtotal * VatRate / 100, 0)
    /// LineTotal = LineSubtotal + VatAmount
    /// </summary>
    public static void ComputeOrderPoLine(OrderPoDtl line)
    {
        var gross = Math.Round(line.Qty * line.UnitPrice, 0, MidpointRounding.AwayFromZero);
        var disc = Math.Max(0m, line.DiscountAmount);
        if (disc > gross) disc = gross;
        line.DiscountAmount = disc;
        line.LineSubtotal = gross - disc;
        line.VatAmount = Math.Round(line.LineSubtotal * (line.VatRate / 100m), 0, MidpointRounding.AwayFromZero);
        line.LineTotal = line.LineSubtotal + line.VatAmount;
    }

    /// <summary>Tổng hợp header OrderPo từ danh sách dòng OrderPoDtl và chiết khấu/thanh toán bổ sung.</summary>
    public static (decimal totalOrdActual, decimal totalDiscountActual, decimal totalVatAmount, decimal afterDiscount, decimal remain)
        ComputeOrderPoFromLines(IEnumerable<OrderPoDtl> lines, decimal headerExtraDiscount, decimal totalPaid)
    {
        decimal sumGrossPlusVat = 0m;
        decimal sumLineDiscount = 0m;
        decimal sumVat = 0m;
        foreach (var l in lines)
        {
            ComputeOrderPoLine(l);
            var gross = Math.Round(l.Qty * l.UnitPrice, 0, MidpointRounding.AwayFromZero);
            sumGrossPlusVat += gross + l.VatAmount;
            sumLineDiscount += l.DiscountAmount;
            sumVat += l.VatAmount;
        }
        var totalDiscount = sumLineDiscount + Math.Max(0m, headerExtraDiscount);
        var (afterDiscount, remain) = ComputeOrderPoAmounts(sumGrossPlusVat, totalDiscount, totalPaid);
        return (sumGrossPlusVat, totalDiscount, sumVat, afterDiscount, remain);
    }

    // ==================== Product Approval Workflow (Draft -> Review -> Published -> Archived) ====================

    public static readonly HashSet<string> ValidApprovalStatuses = ["Draft", "Review", "Published", "Archived"];

    public static string NormalizeApprovalStatus(string? status) => (status ?? "Draft").Trim().ToLowerInvariant() switch
    {
        "draft" => "Draft",
        "review" => "Review",
        "published" => "Published",
        "archived" => "Archived",
        _ => ""
    };

    public static (bool Ok, string? ErrorCode, string? ErrorMessage) ValidateProductWorkflowTransition(
        string? currentStatus,
        string? targetStatus,
        string? submittedBy,
        string? actor)
    {
        var cur = NormalizeApprovalStatus(string.IsNullOrWhiteSpace(currentStatus) ? "Draft" : currentStatus);
        var next = NormalizeApprovalStatus(targetStatus);
        if (string.IsNullOrEmpty(cur) || string.IsNullOrEmpty(next))
            return (false, "Mst_Product_InvalidApprovalStatus", "Trạng thái phê duyệt chỉ chấp nhận: Draft, Review, Published, Archived!");

        if (cur == next)
            return (false, "Mst_Product_InvalidWorkflowTransition", $"Sản phẩm đang ở trạng thái \"{cur}\".");

        bool allowed = (cur, next) switch
        {
            ("Draft", "Review") => true,
            ("Review", "Published") => true,
            ("Review", "Draft") => true,
            ("Published", "Archived") => true,
            ("Archived", "Draft") => true,
            _ => false
        };

        if (!allowed)
            return (false, "Mst_Product_InvalidWorkflowTransition", $"Không thể chuyển trạng thái từ \"{cur}\" sang \"{next}\"!");

        if (cur == "Review" && next == "Published"
            && !string.IsNullOrWhiteSpace(submittedBy)
            && !string.IsNullOrWhiteSpace(actor)
            && !actor.Trim().Equals("system", StringComparison.OrdinalIgnoreCase)
            && submittedBy.Trim().Equals(actor.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Mst_Product_MakerCheckerViolation",
                $"Vi phạm Maker-Checker: Người duyệt (\"{actor.Trim()}\") phải khác người trình duyệt (\"{submittedBy.Trim()}\")!");
        }

        return (true, null, null);
    }

    // ==================== Multi-Level BOM Cycle Detection & Cost Rollup ====================

    public static (bool HasCycle, string CyclePath) DetectBomCycle(
        string rootCode,
        IEnumerable<string> directChildCodes,
        IDictionary<string, List<string>> graph,
        int maxDepth = 12)
    {
        var root = rootCode.Trim();
        foreach (var childRaw in directChildCodes)
        {
            var child = (childRaw ?? "").Trim();
            if (string.IsNullOrEmpty(child)) continue;
            if (child.Equals(root, StringComparison.OrdinalIgnoreCase))
                return (true, $"{root} -> {child}");

            var trail = new List<string> { root, child };
            var stack = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root, child };
            if (DfsFindRoot(child, root, graph, stack, trail, 1, maxDepth))
                return (true, string.Join(" -> ", trail));
        }
        return (false, "");
    }

    private static bool DfsFindRoot(
        string current,
        string targetRoot,
        IDictionary<string, List<string>> graph,
        HashSet<string> onStack,
        List<string> trail,
        int depth,
        int maxDepth)
    {
        if (depth >= maxDepth) return false;
        if (!graph.TryGetValue(current, out var children)) return false;
        foreach (var next in children)
        {
            if (next.Equals(targetRoot, StringComparison.OrdinalIgnoreCase))
            {
                trail.Add(next);
                return true;
            }
            if (onStack.Add(next))
            {
                trail.Add(next);
                if (DfsFindRoot(next, targetRoot, graph, onStack, trail, depth + 1, maxDepth))
                    return true;
                trail.RemoveAt(trail.Count - 1);
                onStack.Remove(next);
            }
        }
        return false;
    }

    public sealed record BomRollupNode(
        int Level,
        string ParentCode,
        string ComponentCode,
        string ComponentName,
        decimal Quantity,
        decimal ScrapPct,
        decimal EffectiveQty,
        string Uom,
        decimal UnitCost,
        decimal RolledUpCost,
        bool HasSubBom);

    public sealed record BomRollupResult(
        decimal RolledUpCost,
        decimal RolledUpSell,
        decimal MarginPct,
        decimal CostDriftPct,
        bool MarginErosionAlert,
        int MaxDepth,
        List<BomRollupNode> Breakdown);

    public static BomRollupResult ComputeMultiLevelBomRollup(
        string rootCode,
        IDictionary<string, Product> productsByCode,
        decimal minMarginPct = 10m)
    {
        var nodes = new List<BomRollupNode>();
        int maxDepth = 0;

        (decimal cost, decimal sell) Walk(string parentCode, decimal multiplier, int level, HashSet<string> path)
        {
            if (!productsByCode.TryGetValue(parentCode, out var prod) || prod.Bom.Count == 0)
                return (0m, 0m);

            if (level > maxDepth) maxDepth = level;
            decimal sumCost = 0m, sumSell = 0m;

            foreach (var line in prod.Bom.Where(b => b.FlagActive != "0"))
            {
                var effQty = line.Quantity * (1m + Math.Max(0m, line.ScrapPct) / 100m);
                var totalQty = effQty * multiplier;
                productsByCode.TryGetValue(line.ComponentCode, out var comp);
                var hasSubBom = comp != null && comp.Bom.Any(b => b.FlagActive != "0") && !path.Contains(line.ComponentCode);

                decimal unitCost = line.UpBuy > 0 ? line.UpBuy : (comp?.CostPrice ?? 0m);
                decimal unitSell = line.UpSell > 0 ? line.UpSell : (comp?.SalePrice ?? 0m);
                decimal lineRollCost;
                decimal lineRollSell;

                if (hasSubBom && comp != null && level < 10)
                {
                    path.Add(line.ComponentCode);
                    var sub = Walk(comp.Code, totalQty, level + 1, path);
                    path.Remove(line.ComponentCode);
                    lineRollCost = sub.cost;
                    lineRollSell = sub.sell > 0 ? sub.sell : Math.Round(totalQty * unitSell, 2, MidpointRounding.AwayFromZero);
                    unitCost = totalQty > 0 ? Math.Round(lineRollCost / totalQty, 2, MidpointRounding.AwayFromZero) : unitCost;
                }
                else
                {
                    lineRollCost = Math.Round(totalQty * unitCost, 2, MidpointRounding.AwayFromZero);
                    lineRollSell = Math.Round(totalQty * unitSell, 2, MidpointRounding.AwayFromZero);
                }

                nodes.Add(new BomRollupNode(
                    level,
                    parentCode,
                    line.ComponentCode,
                    string.IsNullOrWhiteSpace(line.ComponentName) ? (comp?.Name ?? line.ComponentCode) : line.ComponentName,
                    line.Quantity,
                    line.ScrapPct,
                    Math.Round(totalQty, 4, MidpointRounding.AwayFromZero),
                    line.Uom,
                    unitCost,
                    lineRollCost,
                    hasSubBom));

                sumCost += lineRollCost;
                sumSell += lineRollSell;
            }
            return (sumCost, sumSell);
        }

        productsByCode.TryGetValue(rootCode, out var rootProd);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rootCode };
        var (rolledCost, rolledSell) = Walk(rootCode, 1m, 1, visited);

        var effectiveCost = rolledCost > 0 ? rolledCost : (rootProd?.CostPrice ?? 0m);
        var salePrice = rootProd?.SalePrice ?? 0m;
        var baseCost = rootProd?.CostPrice ?? 0m;

        var marginPct = salePrice > 0
            ? Math.Round((salePrice - effectiveCost) / salePrice * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var costDriftPct = baseCost > 0 && rolledCost > 0
            ? Math.Round((rolledCost - baseCost) / baseCost * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        bool marginAlert = (salePrice > 0 && (effectiveCost > salePrice || marginPct < minMarginPct))
            || (baseCost > 0 && rolledCost > baseCost * 1.05m);

        return new BomRollupResult(rolledCost, rolledSell, marginPct, costDriftPct, marginAlert, maxDepth, nodes);
    }

    // ==================== Completeness Readiness Score & SpecPrice Date Rules ====================

    public sealed record CompletenessResult(int Score, Dictionary<string, int> Breakdown, List<string> MissingFields);

    public static CompletenessResult ComputeProductCompleteness(Product p)
    {
        var missing = new List<string>();
        int idScore = 0;
        if (!string.IsNullOrWhiteSpace(p.Code)) idScore += 5; else missing.Add("Mã SKU");
        if (!string.IsNullOrWhiteSpace(p.Name)) idScore += 6; else missing.Add("Tên hàng hóa");
        if (p.GroupId.HasValue) idScore += 5; else missing.Add("Nhóm hàng");
        if (!string.IsNullOrWhiteSpace(p.VatRateCode)) idScore += 5; else missing.Add("Thuế VAT");
        if (!string.IsNullOrWhiteSpace(p.Barcode) || !string.IsNullOrWhiteSpace(p.Gtin)) idScore += 4; else missing.Add("Barcode/GTIN");

        int attrScore = 0;
        if (p.Attributes.Count >= 2) attrScore += 15;
        else if (p.Attributes.Count == 1) { attrScore += 8; missing.Add("Cần >= 2 thuộc tính kỹ thuật"); }
        else missing.Add("Thuộc tính kỹ thuật");
        if (!string.IsNullOrWhiteSpace(p.ProductOrigin)) attrScore += 5; else missing.Add("Xuất xứ");
        if (!string.IsNullOrWhiteSpace(p.ProductStd)) attrScore += 5; else missing.Add("Tiêu chuẩn chất lượng");

        int mediaScore = 0;
        var hasImages = !string.IsNullOrWhiteSpace(p.ImageUrl)
            || (!string.IsNullOrWhiteSpace(p.ProductImagePathList) && p.ProductImagePathList.Trim() != "[]");
        if (hasImages) mediaScore += 15; else missing.Add("Ảnh đại diện DAM");
        if (!string.IsNullOrWhiteSpace(p.Description) || !string.IsNullOrWhiteSpace(p.ProductIntro)) mediaScore += 5;
        else missing.Add("Mô tả / Giới thiệu SP");

        int logisticsScore = 0;
        if (p.ProductType == "SERVICE")
        {
            logisticsScore = 15;
        }
        else
        {
            if (p.WeightGram > 0) logisticsScore += 8; else missing.Add("Trọng lượng (gram)");
            if (p.LengthCm > 0 && p.WidthCm > 0 && p.HeightCm > 0) logisticsScore += 7; else missing.Add("Kích thước L×W×H (cm)");
        }

        int priceScore = 0;
        if (p.SalePrice > 0) priceScore += 8; else missing.Add("Giá bán niêm yết");
        if (p.CostPrice > 0 && (p.SalePrice == 0 || p.SalePrice >= p.CostPrice)) priceScore += 7;
        else missing.Add("Giá vốn & biên lợi nhuận dương");

        var total = Math.Clamp(idScore + attrScore + mediaScore + logisticsScore + priceScore, 0, 100);
        var breakdown = new Dictionary<string, int>
        {
            ["identityVat"] = idScore,
            ["attributes"] = attrScore,
            ["media"] = mediaScore,
            ["logistics"] = logisticsScore,
            ["pricing"] = priceScore
        };
        return new CompletenessResult(total, breakdown, missing);
    }

    public static bool IsSpecPriceEffectiveOnDate(SpecPrice s, string isoDate)
    {
        if (s.FlagActive != "1") return false;
        var day = string.IsNullOrWhiteSpace(isoDate) ? DateTime.UtcNow.ToString("yyyy-MM-dd") : isoDate.Trim();
        var start = s.EffectDTimeStart?.Trim();
        var end = s.EffectDTimeEnd?.Trim();
        if (!string.IsNullOrEmpty(start) && string.CompareOrdinal(day, start) < 0) return false;
        if (!string.IsNullOrEmpty(end) && string.CompareOrdinal(day, end) > 0) return false;
        return true;
    }

    public static bool DatesOverlap(string? startA, string? endA, string? startB, string? endB)
    {
        var sA = string.IsNullOrWhiteSpace(startA) ? "0000-00-00" : startA.Trim();
        var eA = string.IsNullOrWhiteSpace(endA) ? "9999-12-31" : endA.Trim();
        var sB = string.IsNullOrWhiteSpace(startB) ? "0000-00-00" : startB.Trim();
        var eB = string.IsNullOrWhiteSpace(endB) ? "9999-12-31" : endB.Trim();
        return string.CompareOrdinal(sA, eB) <= 0 && string.CompareOrdinal(sB, eA) <= 0;
    }

    public static readonly string[] TargetSyndicationChannels =
        ["Shopee", "TikTokShop", "Lazada", "Website", "MiniDMS", "MiniWMS", "QinvoiceLite"];

    public sealed record ChannelCheckItem(string Field, string Label, bool Passed, string Detail);

    public sealed record ChannelEval(
        bool Ready,
        string Status,
        int Score,
        List<string> Reasons,
        List<ChannelCheckItem> Checks,
        DateTime? LastSyncedAtUtc);

    public static ChannelEval EvaluateChannelReadiness(
        Product p,
        CompletenessResult comp,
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
}
