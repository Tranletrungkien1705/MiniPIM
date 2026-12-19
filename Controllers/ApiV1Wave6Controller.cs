using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON mở rộng quản trị Bảng giá theo phiên bản/quy cách (Mst_SpecPrice)
/// và Nhãn trường mở rộng sản phẩm (Product_CustomField).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Wave6Controller(AppDbContext db) : ControllerBase
{
    // ==================== Mst_SpecPrice (Bảng giá quy cách) ====================

    [HttpGet("spec-prices")]
    public async Task<IActionResult> ListSpecPrices(
        [FromQuery] string? q,
        [FromQuery] string? specCode,
        [FromQuery] string? areaCode,
        [FromQuery] string? customerGrpCode,
        [FromQuery] string? flagActive)
    {
        var query = db.SpecPrices.AsQueryable();
        if (!string.IsNullOrWhiteSpace(specCode))
        {
            var sc = specCode.Trim();
            query = query.Where(x => EF.Functions.Like(x.SpecCode, sc));
        }
        if (!string.IsNullOrWhiteSpace(areaCode))
        {
            var ac = areaCode.Trim();
            query = query.Where(x => x.AreaCode == ac);
        }
        if (!string.IsNullOrWhiteSpace(customerGrpCode))
        {
            var cg = customerGrpCode.Trim();
            query = query.Where(x => x.CustomerGrpCode == cg);
        }
        if (!string.IsNullOrWhiteSpace(flagActive))
            query = query.Where(x => x.FlagActive == flagActive.Trim());

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(x =>
                EF.Functions.Like(x.SpecCode, pat) ||
                (x.SpecName != null && EF.Functions.Like(x.SpecName, pat)) ||
                EF.Functions.Like(x.UnitCode, pat) ||
                (x.Remark != null && EF.Functions.Like(x.Remark, pat)));
        }

        var items = await query.OrderBy(x => x.SpecCode).ThenBy(x => x.UnitCode).ThenByDescending(x => x.Id).AsNoTracking().ToListAsync();
        return Ok(new
        {
            items = items.Select(ToSpecPriceDto),
            count = items.Count,
            activeCount = items.Count(x => x.FlagActive == "1")
        });
    }

    [HttpGet("spec-prices/{id:int}")]
    public async Task<IActionResult> GetSpecPrice(int id)
    {
        var item = await db.SpecPrices.FirstOrDefaultAsync(x => x.Id == id);
        return item == null
            ? NotFound(new { errorCode = "Mst_SpecPrice_NotFound", error = "Không tìm thấy cấu hình giá quy cách." })
            : Ok(ToSpecPriceDto(item));
    }

    /// <summary>
    /// Tra cứu đơn giá hiệu lực cho 1 dòng đơn hàng theo SKU, ĐVT, Khu vực và Nhóm khách hàng.
    /// Ưu tiên khớp chính xác AreaCode + CustomerGrpCode → AreaCode + ALL → ALL + CustomerGrpCode → ALL + ALL → ProductUnit/Product.
    /// </summary>
    [HttpGet("spec-prices/resolve")]
    public async Task<IActionResult> ResolveSpecPrice(
        [FromQuery] string specCode,
        [FromQuery] string? unitCode,
        [FromQuery] string? areaCode,
        [FromQuery] string? customerGrpCode,
        [FromQuery] string? asOfDate = null)
    {
        if (string.IsNullOrWhiteSpace(specCode))
            return BadRequest(new { errorCode = "Mst_SpecPrice_InvalidSpecCode", error = "Thiếu mã hàng hóa (SpecCode)!" });

        var sc = specCode.Trim();
        var prd = await db.Products.Include(p => p.Units).FirstOrDefaultAsync(p => p.Code == sc);
        if (prd == null)
            return NotFound(new { errorCode = "Mst_Product_NotFound", error = $"Không tìm thấy hàng hóa \"{sc}\"." });

        var targetUnit = string.IsNullOrWhiteSpace(unitCode) ? prd.Uom : unitCode.Trim();
        var targetArea = string.IsNullOrWhiteSpace(areaCode) ? "ALL" : areaCode.Trim();
        var targetGrp = string.IsNullOrWhiteSpace(customerGrpCode) ? "ALL" : customerGrpCode.Trim();
        var checkDate = string.IsNullOrWhiteSpace(asOfDate) ? DateTime.UtcNow.ToString("yyyy-MM-dd") : asOfDate.Trim();

        var candidates = await db.SpecPrices
            .AsNoTracking()
            .Where(s => s.SpecCode == prd.Code && s.FlagActive == "1")
            .ToListAsync();

        var best = candidates
            .Where(s => s.UnitCode.Equals(targetUnit, StringComparison.OrdinalIgnoreCase)
                && ProductCenterBiz.IsSpecPriceEffectiveOnDate(s, checkDate)
                && ((s.AreaCode ?? "ALL").Equals(targetArea, StringComparison.OrdinalIgnoreCase) || (s.AreaCode ?? "ALL").Equals("ALL", StringComparison.OrdinalIgnoreCase))
                && ((s.CustomerGrpCode ?? "ALL").Equals(targetGrp, StringComparison.OrdinalIgnoreCase) || (s.CustomerGrpCode ?? "ALL").Equals("ALL", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => (s.AreaCode ?? "ALL").Equals(targetArea, StringComparison.OrdinalIgnoreCase) ? 2 : ((s.AreaCode ?? "ALL").Equals("ALL", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            .ThenByDescending(s => (s.CustomerGrpCode ?? "ALL").Equals(targetGrp, StringComparison.OrdinalIgnoreCase) ? 2 : ((s.CustomerGrpCode ?? "ALL").Equals("ALL", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            .ThenByDescending(s => s.EffectDTimeStart ?? "")
            .FirstOrDefault();

        if (best != null)
        {
            return Ok(new
            {
                source = "SpecPrice",
                specPriceId = best.Id,
                productCode = prd.Code,
                productName = prd.Name,
                unitCode = best.UnitCode,
                sellPrice = best.SellPrice,
                buyPrice = best.BuyPrice,
                discountVnd = best.DiscountVnd,
                vatRateCode = best.VatRateCode ?? prd.VatRateCode ?? "VAT10",
                vatRate = ProductCenterBiz.ParseVatPercent(best.VatRateCode ?? prd.VatRateCode)
            });
        }

        var unitRow = prd.Units.FirstOrDefault(u => u.UnitCode.Equals(targetUnit, StringComparison.OrdinalIgnoreCase));
        return Ok(new
        {
            source = unitRow != null ? "ProductUnit" : "ProductMaster",
            specPriceId = (int?)null,
            productCode = prd.Code,
            productName = prd.Name,
            unitCode = unitRow?.UnitCode ?? prd.Uom,
            sellPrice = unitRow?.UpSell ?? prd.SalePrice,
            buyPrice = unitRow?.UpBuy ?? prd.CostPrice,
            discountVnd = 0m,
            vatRateCode = prd.VatRateCode ?? "VAT10",
            vatRate = ProductCenterBiz.ParseVatPercent(prd.VatRateCode)
        });
    }

    [HttpPost("spec-prices")]
    public async Task<IActionResult> SaveSpecPrice([FromBody] SpecPriceReq r)
    {
        if (string.IsNullOrWhiteSpace(r.SpecCode))
            return BadRequest(new { errorCode = "Mst_SpecPrice_InvalidSpecCode", error = "Mã hàng hóa / quy cách không được trống!" });
        if (string.IsNullOrWhiteSpace(r.UnitCode))
            return BadRequest(new { errorCode = "Mst_SpecPrice_InvalidUnitCode", error = "Đơn vị tính không được trống!" });
        if (r.BuyPrice < 0 || r.SellPrice < 0 || r.DiscountVnd < 0)
            return BadRequest(new { errorCode = "Mst_SpecPrice_InvalidPrice", error = "Giá mua, giá bán và chiết khấu không được âm!" });
        if (r.DiscountVnd > r.SellPrice && r.SellPrice > 0)
            return BadRequest(new { errorCode = "Mst_SpecPrice_DiscountExceedsPrice", error = "Chiết khấu mặc định không được vượt quá giá bán!" });

        var netSell = r.SellPrice - r.DiscountVnd;
        if (r.BuyPrice > 0 && netSell < r.BuyPrice && !r.AllowBelowCostOverride)
            return BadRequest(new { errorCode = "Mst_SpecPrice_BelowCostNotAllowed", error = $"Giá sau chiết khấu ({netSell:N0} đ) thấp hơn giá vốn ({r.BuyPrice:N0} đ)! Bật phê duyệt ngoại lệ nếu cần bán dưới giá vốn." });

        var startStr = r.EffectDTimeStart?.Trim();
        var endStr = r.EffectDTimeEnd?.Trim();
        if (!string.IsNullOrEmpty(startStr) && !string.IsNullOrEmpty(endStr) && string.CompareOrdinal(startStr, endStr) > 0)
            return BadRequest(new { errorCode = "Mst_SpecPrice_InvalidDateRange", error = "Ngày bắt đầu hiệu lực không được lớn hơn ngày kết thúc!" });

        var specCode = r.SpecCode.Trim();
        var prd = await db.Products.FirstOrDefaultAsync(p => p.Code == specCode);
        var specName = !string.IsNullOrWhiteSpace(r.SpecName) ? r.SpecName.Trim() : (prd?.Name ?? specCode);
        var targetUnit = r.UnitCode.Trim();
        var targetArea = string.IsNullOrWhiteSpace(r.AreaCode) ? "ALL" : r.AreaCode.Trim();
        var targetGrp = string.IsNullOrWhiteSpace(r.CustomerGrpCode) ? "ALL" : r.CustomerGrpCode.Trim();
        var targetFlag = r.FlagActive == "0" ? "0" : "1";

        if (targetFlag == "1")
        {
            var sameKeyRows = await db.SpecPrices
                .AsNoTracking()
                .Where(x => x.Id != r.Id && x.FlagActive == "1" && x.SpecCode == (prd != null ? prd.Code : specCode)
                    && x.UnitCode == targetUnit && (x.AreaCode ?? "ALL") == targetArea && (x.CustomerGrpCode ?? "ALL") == targetGrp)
                .ToListAsync();
            if (sameKeyRows.Any(x => ProductCenterBiz.DatesOverlap(startStr, endStr, x.EffectDTimeStart, x.EffectDTimeEnd)))
                return BadRequest(new { errorCode = "Mst_SpecPrice_OverlappingDateRange", error = "Đã tồn tại bảng giá hiệu lực trùng khóa (SKU + ĐVT + Khu vực + Nhóm KH) có khoảng ngày giao nhau!" });
        }

        SpecPrice entity;
        if (r.Id > 0)
        {
            var found = await db.SpecPrices.FirstOrDefaultAsync(x => x.Id == r.Id);
            if (found == null)
                return NotFound(new { errorCode = "Mst_SpecPrice_NotFound", error = "Không tìm thấy cấu hình giá để cập nhật." });
            entity = found;
        }
        else
        {
            entity = new SpecPrice();
            db.SpecPrices.Add(entity);
        }

        entity.SpecCode = prd?.Code ?? specCode;
        entity.SpecName = specName;
        entity.UnitCode = targetUnit;
        entity.AreaCode = targetArea;
        entity.CustomerGrpCode = targetGrp;
        entity.BuyPrice = r.BuyPrice;
        entity.SellPrice = r.SellPrice;
        entity.CurrencyCode = string.IsNullOrWhiteSpace(r.CurrencyCode) ? "VND" : r.CurrencyCode.Trim().ToUpperInvariant();
        entity.DiscountVnd = r.DiscountVnd;
        entity.VatRateCode = string.IsNullOrWhiteSpace(r.VatRateCode) ? "VAT10" : r.VatRateCode.Trim().ToUpperInvariant();
        entity.EffectDTimeStart = startStr;
        entity.EffectDTimeEnd = endStr;
        entity.Remark = r.Remark?.Trim();
        entity.FlagActive = targetFlag;
        entity.AllowBelowCostOverride = r.AllowBelowCostOverride;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";

        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, item = ToSpecPriceDto(entity) });
    }

    [HttpPut("spec-prices/{id:int}")]
    public Task<IActionResult> UpdateSpecPrice(int id, [FromBody] SpecPriceReq r)
    {
        r.Id = id;
        return SaveSpecPrice(r);
    }

    [HttpDelete("spec-prices/{id:int}")]
    public async Task<IActionResult> DeleteSpecPrice(int id)
    {
        var item = await db.SpecPrices.FirstOrDefaultAsync(x => x.Id == id);
        if (item == null)
            return NotFound(new { errorCode = "Mst_SpecPrice_NotFound", error = "Không tìm thấy cấu hình giá để xóa." });
        db.SpecPrices.Remove(item);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Product_CustomField (Nhãn trường mở rộng SP) ====================

    [HttpGet("product-custom-fields")]
    public async Task<IActionResult> ListProductCustomFields()
    {
        var rows = await db.ProductCustomFields
            .OrderBy(f => f.ProductCustomFieldCode)
            .AsNoTracking().ToListAsync();
        return Ok(rows.Select(f => new
        {
            f.Id,
            f.ProductCustomFieldCode,
            f.ProductCustomFieldName,
            f.DbPhysicalType,
            f.FlagActive,
            f.LogLUDTimeUtc,
            f.LogLUBy
        }));
    }

    [HttpPut("product-custom-fields/{code}")]
    public async Task<IActionResult> UpdateProductCustomField(string code, [FromBody] ProductCustomFieldReq r)
    {
        if (string.IsNullOrWhiteSpace(r.ProductCustomFieldName))
            return BadRequest(new { errorCode = "Product_CustomField_InvalidName", error = "Tên hiển thị trường mở rộng không được trống!" });

        var normCode = code.Trim();
        var item = await db.ProductCustomFields.FirstOrDefaultAsync(f => f.ProductCustomFieldCode == normCode);
        if (item == null)
        {
            item = new ProductCustomField
            {
                ProductCustomFieldCode = normCode,
                DbPhysicalType = "NVARCHAR(250)"
            };
            db.ProductCustomFields.Add(item);
        }
        item.ProductCustomFieldName = r.ProductCustomFieldName.Trim();
        item.FlagActive = r.FlagActive == "0" ? "0" : "1";
        item.LogLUDTimeUtc = DateTime.UtcNow;
        item.LogLUBy = User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();

        return Ok(new
        {
            item.Id,
            item.ProductCustomFieldCode,
            item.ProductCustomFieldName,
            item.DbPhysicalType,
            item.FlagActive,
            item.LogLUDTimeUtc,
            item.LogLUBy
        });
    }

    private static object ToSpecPriceDto(SpecPrice s) => new
    {
        s.Id,
        s.SpecCode,
        s.SpecName,
        s.UnitCode,
        s.AreaCode,
        s.CustomerGrpCode,
        s.BuyPrice,
        s.SellPrice,
        s.CurrencyCode,
        s.DiscountVnd,
        s.VatRateCode,
        vatRate = ProductCenterBiz.ParseVatPercent(s.VatRateCode),
        s.EffectDTimeStart,
        s.EffectDTimeEnd,
        s.Remark,
        s.FlagActive,
        s.AllowBelowCostOverride,
        s.LogLUDTimeUtc,
        s.LogLUBy
    };
}

public class SpecPriceReq
{
    public int Id { get; set; }
    public string SpecCode { get; set; } = "";
    public string? SpecName { get; set; }
    public string UnitCode { get; set; } = "cái";
    public string? AreaCode { get; set; }
    public string? CustomerGrpCode { get; set; }
    public decimal BuyPrice { get; set; }
    public decimal SellPrice { get; set; }
    public string? CurrencyCode { get; set; }
    public decimal DiscountVnd { get; set; }
    public string? VatRateCode { get; set; }
    public string? EffectDTimeStart { get; set; }
    public string? EffectDTimeEnd { get; set; }
    public string? Remark { get; set; }
    public string? FlagActive { get; set; }
    public bool AllowBelowCostOverride { get; set; }
    public string? LogLUBy { get; set; }
}

public class ProductCustomFieldReq
{
    public string ProductCustomFieldName { get; set; } = "";
    public string? FlagActive { get; set; }
}
