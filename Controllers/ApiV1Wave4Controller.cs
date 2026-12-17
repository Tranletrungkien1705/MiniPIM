using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON Wave 4 (CHỐT 100% MÀN HÌNH WEB) cho 6 màn còn lại từ 2019.4.ProductCenter:
/// - LoadMst_CustomerGroup.cshtml (bổ sung GET chi tiết Mst_CustomerGroup)
/// - LoadMst_CustomerSource.cshtml (bổ sung GET chi tiết Mst_CustomerSource)
/// - LoadMst_District.cshtml (CRUD đầy đủ Mst_District + guard FK Province/Customer/Ward)
/// - LoadMst_GovIDType.cshtml (CRUD đầy đủ Mst_GovIDType + guard FK Customer)
/// - LoadMst_Ward.cshtml (CRUD đầy đủ Mst_Ward + guard FK Province/District/Customer)
/// - GetBOM.cshtml (Tra cứu BOM sản phẩm theo mã/tên hàng hóa — Mst_ProductController.GetBOM)
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Wave4Controller(AppDbContext db) : ControllerBase
{
    // ==================== Mst_CustomerGroup / Mst_CustomerSource (single GET) ====================

    [HttpGet("customer-groups/{code}")]
    public async Task<IActionResult> GetCustomerGroup(string code)
    {
        var g = await db.CustomerGroups.FirstOrDefaultAsync(x => x.CustomerGrpCode == code);
        if (g == null)
            return NotFound(new { errorCode = "Mst_CustomerGroup_CheckDB_OrganNotFound", error = $"Không tìm thấy nhóm khách hàng \"{code}\"." });
        return Ok(new
        {
            g.Id,
            g.CustomerGrpCode,
            g.CustomerGrpCodeParent,
            g.CustomerGrpBUCode,
            g.CustomerGrpBUPattern,
            g.CustomerGrpLevel,
            g.CustomerGrpName,
            g.CustomerGrpDesc,
            g.AvatarImageName,
            g.AvatarImagePath,
            g.FlagActive,
            g.LogLUDTimeUtc,
            g.LogLUBy
        });
    }

    [HttpGet("customer-sources/{code}")]
    public async Task<IActionResult> GetCustomerSource(string code)
    {
        var s = await db.CustomerSources.FirstOrDefaultAsync(x => x.CustomerSourceCode == code);
        if (s == null)
            return NotFound(new { errorCode = "Mst_CustomerSource_CheckDB_OrganNotFound", error = $"Không tìm thấy nguồn khách hàng \"{code}\"." });
        return Ok(new
        {
            s.Id,
            s.CustomerSourceCode,
            s.CustomerSourceCodeParent,
            s.CustomerSourceBUCode,
            s.CustomerSourceBUPattern,
            s.CustomerSourceLevel,
            s.CustomerSourceName,
            s.CustomerSourceDesc,
            s.AvatarImageName,
            s.AvatarImagePath,
            s.FlagActive,
            s.LogLUDTimeUtc,
            s.LogLUBy
        });
    }

    // ==================== Mst_District (LoadMst_District.cshtml) ====================

    [HttpGet("districts/{code}")]
    public async Task<IActionResult> GetDistrict(string code)
    {
        var d = await db.MstDistricts.FirstOrDefaultAsync(x => x.DistrictCode == code);
        if (d == null)
            return NotFound(new { errorCode = "Mst_District_NotFound", error = $"Không tìm thấy Quận/Huyện \"{code}\"." });
        var wardCount = await db.MstWards.CountAsync(w => w.DistrictCode == d.DistrictCode);
        return Ok(ToDistrictDto(d, wardCount));
    }

    [HttpPost("districts")]
    public async Task<IActionResult> CreateDistrict([FromBody] DistrictReq r)
    {
        if (string.IsNullOrWhiteSpace(r.ProvinceCode))
            return BadRequest(new { errorCode = "Mst_District_InvalidProvinceCode", error = "Mã Tỉnh/Thành phố (ProvinceCode) không được trống!" });

        var provCode = r.ProvinceCode.Trim();
        var prov = await db.MstProvinces.FirstOrDefaultAsync(p => p.ProvinceCode == provCode);
        if (prov == null)
            return BadRequest(new { errorCode = "Mst_District_ProvinceNotFound", error = $"Tỉnh/Thành phố \"{provCode}\" không tồn tại!" });

        if (string.IsNullOrWhiteSpace(r.DistrictName))
            return BadRequest(new { errorCode = "Mst_District_InvalidDistrictName", error = "Tên Quận/Huyện không được trống!" });

        var name = r.DistrictName.Trim();
        var code = string.IsNullOrWhiteSpace(r.DistrictCode)
            ? $"{prov.ProvinceCode}-{ProductCenterBiz.GenCodeFromTitle(name, "QH")}"
            : r.DistrictCode.Trim().ToUpperInvariant();

        if (!ProductCenterBiz.IsValidCodeNoSpecialChars(code))
            return BadRequest(new { errorCode = "Mst_District_InvalidDistrictCode", error = "Mã Quận/Huyện chỉ được chứa chữ cái, số, dấu '-' hoặc '_'!" });

        if (await db.MstDistricts.AnyAsync(x => x.DistrictCode == code))
            return BadRequest(new { errorCode = "Mst_District_DuplicateCode", error = $"Mã Quận/Huyện \"{code}\" đã tồn tại!" });

        var entity = new MstDistrict
        {
            DistrictCode = code,
            ProvinceCode = prov.ProvinceCode,
            DistrictName = name,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.MstDistricts.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, district = ToDistrictDto(entity, 0), message = "Tạo mới Quận/Huyện thành công!" });
    }

    [HttpPut("districts/{code}")]
    public async Task<IActionResult> UpdateDistrict(string code, [FromBody] DistrictReq r)
    {
        var entity = await db.MstDistricts.FirstOrDefaultAsync(x => x.DistrictCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_District_NotFound", error = $"Không tìm thấy Quận/Huyện \"{code}\"." });

        if (string.IsNullOrWhiteSpace(r.DistrictName))
            return BadRequest(new { errorCode = "Mst_District_InvalidDistrictName", error = "Tên Quận/Huyện không được trống!" });

        if (!string.IsNullOrWhiteSpace(r.ProvinceCode))
        {
            var provCode = r.ProvinceCode.Trim();
            var prov = await db.MstProvinces.FirstOrDefaultAsync(p => p.ProvinceCode == provCode);
            if (prov == null)
                return BadRequest(new { errorCode = "Mst_District_ProvinceNotFound", error = $"Tỉnh/Thành phố \"{provCode}\" không tồn tại!" });
            entity.ProvinceCode = prov.ProvinceCode;
        }

        entity.DistrictName = r.DistrictName.Trim();
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();

        var wardCount = await db.MstWards.CountAsync(w => w.DistrictCode == entity.DistrictCode);
        return Ok(new { id = entity.Id, district = ToDistrictDto(entity, wardCount), message = "Cập nhật Quận/Huyện thành công!" });
    }

    [HttpDelete("districts/{code}")]
    public async Task<IActionResult> DeleteDistrict(string code)
    {
        var entity = await db.MstDistricts.FirstOrDefaultAsync(x => x.DistrictCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_District_NotFound", error = $"Không tìm thấy Quận/Huyện \"{code}\"." });

        if (await db.Customers.AnyAsync(c => c.DistrictCode == entity.DistrictCode))
            return BadRequest(new { errorCode = "Mst_District_UsedByCustomer", error = $"Quận/Huyện \"{entity.DistrictCode}\" đang được khách hàng sử dụng, không thể xóa!" });

        if (await db.MstWards.AnyAsync(w => w.DistrictCode == entity.DistrictCode))
            return BadRequest(new { errorCode = "Mst_District_HasWards", error = $"Quận/Huyện \"{entity.DistrictCode}\" đang có Phường/Xã trực thuộc, không thể xóa!" });

        db.MstDistricts.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Mst_Ward (LoadMst_Ward.cshtml) ====================

    [HttpGet("wards/{code}")]
    public async Task<IActionResult> GetWard(string code)
    {
        var w = await db.MstWards.FirstOrDefaultAsync(x => x.WardCode == code);
        if (w == null)
            return NotFound(new { errorCode = "Mst_Ward_NotFound", error = $"Không tìm thấy Phường/Xã \"{code}\"." });
        return Ok(ToWardDto(w));
    }

    [HttpPost("wards")]
    public async Task<IActionResult> CreateWard([FromBody] WardReq r)
    {
        if (string.IsNullOrWhiteSpace(r.ProvinceCode))
            return BadRequest(new { errorCode = "Mst_Ward_InvalidProvinceCode", error = "Mã Tỉnh/Thành phố (ProvinceCode) không được trống!" });
        if (string.IsNullOrWhiteSpace(r.DistrictCode))
            return BadRequest(new { errorCode = "Mst_Ward_InvalidDistrictCode", error = "Mã Quận/Huyện (DistrictCode) không được trống!" });
        if (string.IsNullOrWhiteSpace(r.WardName))
            return BadRequest(new { errorCode = "Mst_Ward_InvalidWardName", error = "Tên Phường/Xã không được trống!" });

        var provCode = r.ProvinceCode.Trim();
        var distCode = r.DistrictCode.Trim();
        var prov = await db.MstProvinces.FirstOrDefaultAsync(p => p.ProvinceCode == provCode);
        if (prov == null)
            return BadRequest(new { errorCode = "Mst_Ward_ProvinceNotFound", error = $"Tỉnh/Thành phố \"{provCode}\" không tồn tại!" });

        var dist = await db.MstDistricts.FirstOrDefaultAsync(d => d.DistrictCode == distCode && d.ProvinceCode == prov.ProvinceCode);
        if (dist == null)
            return BadRequest(new { errorCode = "Mst_Ward_DistrictNotFound", error = $"Quận/Huyện \"{distCode}\" không tồn tại trong Tỉnh/TP \"{prov.ProvinceCode}\"!" });

        var name = r.WardName.Trim();
        var code = string.IsNullOrWhiteSpace(r.WardCode)
            ? $"{dist.DistrictCode}-{ProductCenterBiz.GenCodeFromTitle(name, "PX")}"
            : r.WardCode.Trim().ToUpperInvariant();

        if (!ProductCenterBiz.IsValidCodeNoSpecialChars(code))
            return BadRequest(new { errorCode = "Mst_Ward_InvalidWardCode", error = "Mã Phường/Xã chỉ được chứa chữ cái, số, dấu '-' hoặc '_'!" });

        if (await db.MstWards.AnyAsync(x => x.WardCode == code))
            return BadRequest(new { errorCode = "Mst_Ward_DuplicateCode", error = $"Mã Phường/Xã \"{code}\" đã tồn tại!" });

        var entity = new MstWard
        {
            WardCode = code,
            ProvinceCode = prov.ProvinceCode,
            DistrictCode = dist.DistrictCode,
            WardName = name,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.MstWards.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, ward = ToWardDto(entity), message = "Tạo mới Phường/Xã thành công!" });
    }

    [HttpPut("wards/{code}")]
    public async Task<IActionResult> UpdateWard(string code, [FromBody] WardReq r)
    {
        var entity = await db.MstWards.FirstOrDefaultAsync(x => x.WardCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Ward_NotFound", error = $"Không tìm thấy Phường/Xã \"{code}\"." });

        if (string.IsNullOrWhiteSpace(r.WardName))
            return BadRequest(new { errorCode = "Mst_Ward_InvalidWardName", error = "Tên Phường/Xã không được trống!" });

        var nextProv = string.IsNullOrWhiteSpace(r.ProvinceCode) ? entity.ProvinceCode : r.ProvinceCode.Trim();
        var nextDist = string.IsNullOrWhiteSpace(r.DistrictCode) ? entity.DistrictCode : r.DistrictCode.Trim();
        if (!string.IsNullOrWhiteSpace(r.ProvinceCode) || !string.IsNullOrWhiteSpace(r.DistrictCode))
        {
            var prov = await db.MstProvinces.FirstOrDefaultAsync(p => p.ProvinceCode == nextProv);
            if (prov == null)
                return BadRequest(new { errorCode = "Mst_Ward_ProvinceNotFound", error = $"Tỉnh/Thành phố \"{nextProv}\" không tồn tại!" });
            var dist = await db.MstDistricts.FirstOrDefaultAsync(d => d.DistrictCode == nextDist && d.ProvinceCode == prov.ProvinceCode);
            if (dist == null)
                return BadRequest(new { errorCode = "Mst_Ward_DistrictNotFound", error = $"Quận/Huyện \"{nextDist}\" không thuộc Tỉnh/TP \"{prov.ProvinceCode}\"!" });
            entity.ProvinceCode = prov.ProvinceCode;
            entity.DistrictCode = dist.DistrictCode;
        }

        entity.WardName = r.WardName.Trim();
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, ward = ToWardDto(entity), message = "Cập nhật Phường/Xã thành công!" });
    }

    [HttpDelete("wards/{code}")]
    public async Task<IActionResult> DeleteWard(string code)
    {
        var entity = await db.MstWards.FirstOrDefaultAsync(x => x.WardCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Ward_NotFound", error = $"Không tìm thấy Phường/Xã \"{code}\"." });

        if (await db.Customers.AnyAsync(c => c.WardCode == entity.WardCode))
            return BadRequest(new { errorCode = "Mst_Ward_UsedByCustomer", error = $"Phường/Xã \"{entity.WardCode}\" đang được khách hàng sử dụng, không thể xóa!" });

        db.MstWards.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Mst_GovIDType (LoadMst_GovIDType.cshtml) ====================

    [HttpGet("gov-id-types")]
    public async Task<IActionResult> ListGovIdTypes([FromQuery] string? q, [FromQuery] string? flagActive)
    {
        var query = db.MstGovIdTypes.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(g => g.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(g =>
                EF.Functions.Like(g.GovIdType, pat) ||
                EF.Functions.Like(g.GovIdTypeName, pat) ||
                (g.Remark != null && EF.Functions.Like(g.Remark, pat)));
        }
        var rows = await query.OrderBy(g => g.GovIdType).AsNoTracking().ToListAsync();
        var custCounts = await db.Customers
            .Where(c => c.GovIdType != null && c.GovIdType != "")
            .GroupBy(c => c.GovIdType!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);
        return Ok(rows.Select(g => ToGovIdTypeDto(g, custCounts.GetValueOrDefault(g.GovIdType, 0))));
    }

    [HttpGet("gov-id-types/{code}")]
    public async Task<IActionResult> GetGovIdType(string code)
    {
        var g = await db.MstGovIdTypes.FirstOrDefaultAsync(x => x.GovIdType == code);
        if (g == null)
            return NotFound(new { errorCode = "Mst_GovIDType_NotFound", error = $"Không tìm thấy loại giấy tờ \"{code}\"." });
        var cnt = await db.Customers.CountAsync(c => c.GovIdType == g.GovIdType);
        return Ok(ToGovIdTypeDto(g, cnt));
    }

    [HttpPost("gov-id-types")]
    public async Task<IActionResult> CreateGovIdType([FromBody] GovIdTypeReq r)
    {
        if (string.IsNullOrWhiteSpace(r.GovIdTypeName))
            return BadRequest(new { errorCode = "Mst_GovIDType_InvalidName", error = "Tên loại giấy tờ (GovIDTypeName) không được trống!" });

        var name = r.GovIdTypeName.Trim();
        var code = string.IsNullOrWhiteSpace(r.GovIdType)
            ? ProductCenterBiz.GenCodeFromTitle(name, "GID")
            : r.GovIdType.Trim().ToUpperInvariant();

        if (!ProductCenterBiz.IsValidCodeNoSpecialChars(code))
            return BadRequest(new { errorCode = "Mst_GovIDType_InvalidCode", error = "Mã loại giấy tờ chỉ được chứa chữ cái, số, dấu '-' hoặc '_'!" });

        if (await db.MstGovIdTypes.AnyAsync(x => x.GovIdType == code))
            return BadRequest(new { errorCode = "Mst_GovIDType_DuplicateCode", error = $"Mã loại giấy tờ \"{code}\" đã tồn tại!" });

        var entity = new MstGovIdType
        {
            GovIdType = code,
            GovIdTypeName = name,
            Remark = r.Remark?.Trim(),
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.MstGovIdTypes.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, govIdType = ToGovIdTypeDto(entity, 0), message = "Tạo mới loại giấy tờ thành công!" });
    }

    [HttpPut("gov-id-types/{code}")]
    public async Task<IActionResult> UpdateGovIdType(string code, [FromBody] GovIdTypeReq r)
    {
        var entity = await db.MstGovIdTypes.FirstOrDefaultAsync(x => x.GovIdType == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_GovIDType_NotFound", error = $"Không tìm thấy loại giấy tờ \"{code}\"." });

        if (string.IsNullOrWhiteSpace(r.GovIdTypeName))
            return BadRequest(new { errorCode = "Mst_GovIDType_InvalidName", error = "Tên loại giấy tờ (GovIDTypeName) không được trống!" });

        entity.GovIdTypeName = r.GovIdTypeName.Trim();
        if (r.Remark != null) entity.Remark = r.Remark.Trim();
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();

        var cnt = await db.Customers.CountAsync(c => c.GovIdType == entity.GovIdType);
        return Ok(new { id = entity.Id, govIdType = ToGovIdTypeDto(entity, cnt), message = "Cập nhật loại giấy tờ thành công!" });
    }

    [HttpDelete("gov-id-types/{code}")]
    public async Task<IActionResult> DeleteGovIdType(string code)
    {
        var entity = await db.MstGovIdTypes.FirstOrDefaultAsync(x => x.GovIdType == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_GovIDType_NotFound", error = $"Không tìm thấy loại giấy tờ \"{code}\"." });

        if (await db.Customers.AnyAsync(c => c.GovIdType == entity.GovIdType))
            return BadRequest(new { errorCode = "Mst_GovIDType_UsedByCustomer", error = $"Loại giấy tờ \"{entity.GovIdType}\" đang được khách hàng sử dụng, không thể xóa!" });

        db.MstGovIdTypes.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== GetBOM (Mst_ProductController.GetBOM) ====================

    [HttpGet("products/bom-lookup")]
    public async Task<IActionResult> BomLookup([FromQuery] string? prdid)
    {
        var kw = (prdid ?? "").Trim();
        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Bom)
            .Where(p => p.Status == ProductStatus.Active)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(kw))
        {
            var pat = $"%{kw}%";
            query = query.Where(p =>
                p.Code == kw ||
                (p.ProductCodeUser != null && p.ProductCodeUser == kw) ||
                EF.Functions.Like(p.Name, pat) ||
                EF.Functions.Like(p.Code, pat) ||
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)));
        }

        var products = await query.OrderBy(p => p.Code).Take(20).AsNoTracking().ToListAsync();
        var allComps = await db.Products.ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);

        var data = products.Select(p =>
        {
            var lines = p.Bom.Select(b =>
            {
                allComps.TryGetValue(b.ComponentCode, out var cp);
                var upBuy = b.UpBuy > 0 ? b.UpBuy : (cp?.CostPrice ?? 0);
                var upSell = b.UpSell > 0 ? b.UpSell : (cp?.SalePrice ?? 0);
                var (ab, asell) = ProductCenterBiz.ComputeBomAmounts(b.Quantity, upBuy, upSell);
                return new
                {
                    b.Id,
                    productCode = b.ComponentCode,
                    productCodeUser = b.ComponentCodeUser ?? cp?.ProductCodeUser ?? b.ComponentCode,
                    productName = string.IsNullOrWhiteSpace(b.ComponentName) ? (cp?.Name ?? b.ComponentCode) : b.ComponentName,
                    qty = b.Quantity,
                    uom = b.Uom,
                    upBuy,
                    amountBuy = ab,
                    upSell,
                    amountSell = asell,
                    productCodeParent = b.ProductCodeParent ?? p.Code,
                    b.FlagActive
                };
            }).ToList();

            return new
            {
                p.Id,
                productCode = p.Code,
                productCodeUser = p.ProductCodeUser ?? p.Code,
                productName = p.Name,
                p.ProductType,
                unitCode = p.Uom,
                upBuy = p.CostPrice,
                upSell = p.SalePrice,
                qtyEffSt = p.QtyEffSt > 0 ? p.QtyEffSt : 1,
                bomCount = lines.Count,
                totalBuyAmount = lines.Sum(x => x.amountBuy),
                totalSellAmount = lines.Sum(x => x.amountSell),
                lstPrdBom = lines
            };
        }).ToList();

        return Ok(new { data, count = data.Count });
    }

    // ==================== Projection DTOs ====================

    private static object ToDistrictDto(MstDistrict d, int wardCount) => new
    {
        d.Id,
        d.DistrictCode,
        d.ProvinceCode,
        d.DistrictName,
        d.FlagActive,
        wardCount,
        d.LogLUDTimeUtc,
        d.LogLUBy
    };

    private static object ToWardDto(MstWard w) => new
    {
        w.Id,
        w.WardCode,
        w.ProvinceCode,
        w.DistrictCode,
        w.WardName,
        w.FlagActive,
        w.LogLUDTimeUtc,
        w.LogLUBy
    };

    private static object ToGovIdTypeDto(MstGovIdType g, int customerCount) => new
    {
        g.Id,
        g.GovIdType,
        g.GovIdTypeName,
        g.Remark,
        g.FlagActive,
        customerCount,
        g.LogLUDTimeUtc,
        g.LogLUBy
    };
}

public class DistrictReq
{
    public string? DistrictCode { get; set; }
    public string? ProvinceCode { get; set; }
    public string DistrictName { get; set; } = "";
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class WardReq
{
    public string? WardCode { get; set; }
    public string? ProvinceCode { get; set; }
    public string? DistrictCode { get; set; }
    public string WardName { get; set; } = "";
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class GovIdTypeReq
{
    public string? GovIdType { get; set; }
    public string GovIdTypeName { get; set; } = "";
    public string? Remark { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}
