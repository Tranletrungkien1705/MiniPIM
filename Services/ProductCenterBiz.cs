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
}
