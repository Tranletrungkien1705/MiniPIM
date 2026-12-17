using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON Wave 3 cho 6 màn hình mới từ 2019.4.ProductCenter:
/// - ProductIngredient.cshtml (Prd_BOM / Prd_BOMUI)
/// - SearchProduct.cshtml (Tìm kiếm hàng hóa thành phần đa tiêu chí)
/// - ProductOtherInformation.cshtml (Thông tin khác &amp; mô tả chi tiết SP — partial update không wipe cột)
/// - Mst_Customer/Create.cshtml &amp; Mst_Customer/Update.cshtml (bổ sung endpoint tỉnh/quận/phường DB + check mã ký tự đặc biệt)
/// - LoadMst_Province.cshtml (Quản trị &amp; tra cứu Tỉnh/Thành phố, Quận/Huyện, Phường/Xã)
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Wave3Controller(AppDbContext db) : ControllerBase
{
    // ==================== Prd_BOM / ProductIngredient.cshtml ====================

    [HttpGet("products/{id:int}/bom")]
    public async Task<IActionResult> GetProductBom(int id)
    {
        var prod = await db.Products.Include(p => p.Bom).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy hàng hóa." });

        var (totalBuy, totalSell) = ProductCenterBiz.ComputeBomTotals(prod.Bom);
        var allProds = await db.Products.Include(p => p.Bom).ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var rollup = ProductCenterBiz.ComputeMultiLevelBomRollup(prod.Code, allProds);
        return Ok(new
        {
            productId = prod.Id,
            productCode = prod.Code,
            productCodeUser = prod.ProductCodeUser ?? prod.Code,
            productName = prod.Name,
            productType = prod.ProductType,
            salePrice = prod.SalePrice,
            costPrice = prod.CostPrice,
            count = prod.Bom.Count,
            totalBuyAmount = totalBuy,
            totalSellAmount = totalSell,
            rolledUpCost = rollup.RolledUpCost,
            rolledUpSell = rollup.RolledUpSell,
            marginPct = rollup.MarginPct,
            costDriftPct = rollup.CostDriftPct,
            marginErosionAlert = rollup.MarginErosionAlert,
            maxDepth = rollup.MaxDepth,
            breakdown = rollup.Breakdown,
            items = prod.Bom.Select(b => ToBomDto(prod, b))
        });
    }

    [HttpGet("products/{id:int}/bom-rollup")]
    public async Task<IActionResult> GetProductBomRollup(int id)
    {
        var prod = await db.Products.Include(p => p.Bom).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy hàng hóa." });

        var allProds = await db.Products.Include(p => p.Bom).ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var rollup = ProductCenterBiz.ComputeMultiLevelBomRollup(prod.Code, allProds);
        return Ok(new
        {
            productId = prod.Id,
            productCode = prod.Code,
            productName = prod.Name,
            costPrice = prod.CostPrice,
            salePrice = prod.SalePrice,
            rolledUpCost = rollup.RolledUpCost,
            rolledUpSell = rollup.RolledUpSell,
            marginPct = rollup.MarginPct,
            costDriftPct = rollup.CostDriftPct,
            marginErosionAlert = rollup.MarginErosionAlert,
            maxDepth = rollup.MaxDepth,
            breakdown = rollup.Breakdown
        });
    }

    [HttpPost("products/{id:int}/bom")]
    [HttpPut("products/{id:int}/bom")]
    public async Task<IActionResult> SaveProductBom(int id, [FromBody] SaveBomReq req)
    {
        var prod = await db.Products.Include(p => p.Bom).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy hàng hóa." });

        if (prod.ProductType == "SERVICE")
            return BadRequest(new { errorCode = "Mst_Product_ServiceCannotHaveBom", error = "Loại hàng Dịch vụ (SERVICE) không được cấu hình thành phần BOM!" });

        var input = (req.Items ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x.ComponentCode) || !string.IsNullOrWhiteSpace(x.ComponentName))
            .ToList();

        if (prod.ProductType == "COMBO" && input.Count == 0)
            return BadRequest(new { errorCode = "Mst_Product_Create_InvalidCOMBO", error = "Danh sách hàng thành phần trống!" });

        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var compCodes = input
            .Where(x => !string.IsNullOrWhiteSpace(x.ComponentCode))
            .Select(x => x.ComponentCode!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var compMap = await db.Products
            .Where(p => compCodes.Contains(p.Code))
            .ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);

        var newLines = new List<BomLine>();
        foreach (var item in input)
        {
            var cCode = (item.ComponentCode ?? "").Trim();
            if (string.IsNullOrWhiteSpace(cCode))
                return BadRequest(new { errorCode = "Mst_Product_InvalidBomComponentCode", error = "Mã hàng thành phần (ProductCode) không được trống!" });

            if (cCode.Equals(prod.Code, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { errorCode = "Mst_Product_BomSelfReference", error = $"Hàng thành phần \"{cCode}\" không được trùng với chính hàng hóa cha!" });

            if (!seenCodes.Add(cCode))
                return BadRequest(new { errorCode = "Mst_Product_DuplicateBomComponent", error = $"Hàng thành phần \"{cCode}\" bị trùng trên lưới!" });

            if (item.Quantity <= 0)
                return BadRequest(new { errorCode = "Mst_Product_InvalidBomQty", error = $"Số lượng định mức của \"{cCode}\" phải > 0!" });

            compMap.TryGetValue(cCode, out var cp);
            if (prod.ProductType == "COMBO" && cp != null)
            {
                if (cp.ProductType == "COMBO")
                    return BadRequest(new { errorCode = "Mst_Product_Create_InvalidCOMBO", error = $"Loại sản phẩm là combo thì hàng thành phần không chứa combo {cp.Name}!" });
                if (cp.FlagSerial == "1" || cp.FlagLot == "1")
                    return BadRequest(new { errorCode = "Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", error = $"Hàng thành phần \"{cp.Code}\" quản lý Serial/LOT không được nằm trong COMBO!" });
            }

            var compName = !string.IsNullOrWhiteSpace(item.ComponentName)
                ? item.ComponentName.Trim()
                : (cp?.Name ?? cCode);

            newLines.Add(new BomLine
            {
                ProductId = prod.Id,
                OrgIdParent = string.IsNullOrWhiteSpace(item.OrgIdParent) ? prod.OrgId.ToString() : item.OrgIdParent.Trim(),
                ProductCodeParent = string.IsNullOrWhiteSpace(item.ProductCodeParent) ? prod.Code : item.ProductCodeParent.Trim(),
                ComponentCode = cCode,
                ComponentCodeUser = string.IsNullOrWhiteSpace(item.ComponentCodeUser) ? (cp?.ProductCodeUser ?? cCode) : item.ComponentCodeUser.Trim(),
                ComponentName = compName,
                Quantity = item.Quantity,
                ScrapPct = Math.Max(0m, item.ScrapPct),
                Uom = string.IsNullOrWhiteSpace(item.Uom) ? (cp?.Uom ?? "cái") : item.Uom.Trim(),
                UpBuy = item.UpBuy ?? cp?.CostPrice ?? 0,
                UpSell = item.UpSell ?? cp?.SalePrice ?? 0,
                FlagActive = item.FlagActive == "0" ? "0" : "1",
                LogLUDTimeUtc = DateTime.UtcNow,
                LogLUBy = item.LogLUBy ?? User?.Identity?.Name ?? "system"
            });
        }

        // Kiểm tra chu trình BOM đa cấp (DFS: A -> B -> C -> A bị chặn)
        var allBomEdges = await db.BomLines
            .Where(b => b.ProductId != prod.Id && b.ProductCodeParent != null)
            .Select(b => new { Parent = b.ProductCodeParent!, Child = b.ComponentCode })
            .ToListAsync();
        var graph = allBomEdges
            .GroupBy(x => x.Parent, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Child).ToList(), StringComparer.OrdinalIgnoreCase);
        var (hasCycle, cyclePath) = ProductCenterBiz.DetectBomCycle(prod.Code, newLines.Select(x => x.ComponentCode), graph);
        if (hasCycle)
            return BadRequest(new { errorCode = "Mst_Product_BomCycleDetected", error = $"Phát hiện chu trình BOM đa cấp không hợp lệ: {cyclePath}" });

        db.BomLines.RemoveRange(prod.Bom);
        prod.Bom = newLines;
        prod.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();

        var (totalBuy, totalSell) = ProductCenterBiz.ComputeBomTotals(prod.Bom);
        var allProds = await db.Products.Include(p => p.Bom).ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        var rollup = ProductCenterBiz.ComputeMultiLevelBomRollup(prod.Code, allProds);
        return Ok(new
        {
            productId = prod.Id,
            productCode = prod.Code,
            count = prod.Bom.Count,
            totalBuyAmount = totalBuy,
            totalSellAmount = totalSell,
            rolledUpCost = rollup.RolledUpCost,
            marginPct = rollup.MarginPct,
            marginErosionAlert = rollup.MarginErosionAlert,
            maxDepth = rollup.MaxDepth,
            breakdown = rollup.Breakdown,
            items = prod.Bom.Select(b => ToBomDto(prod, b)),
            message = rollup.MarginErosionAlert
                ? "Đã lưu BOM (Cảnh báo: Giá thành BOM làm xói mòn biên lợi nhuận < 10% hoặc vượt giá vốn gốc > 5%!)"
                : "Lưu danh sách hàng thành phần (BOM) thành công!"
        });
    }

    // ==================== SearchProduct.cshtml ====================

    [HttpGet("products/search-ingredient")]
    public async Task<IActionResult> SearchIngredients(
        [FromQuery] string? q,
        [FromQuery] string? productGrpCode,
        [FromQuery] string? ckbproduct,
        [FromQuery] string? ckbservices,
        [FromQuery] string? ckbcombo,
        [FromQuery] string? lstattribute,
        [FromQuery] int? excludeProductId)
    {
        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Where(p => p.Status == ProductStatus.Active)
            .AsQueryable();

        if (excludeProductId.HasValue && excludeProductId.Value > 0)
            query = query.Where(p => p.Id != excludeProductId.Value);

        if (!string.IsNullOrWhiteSpace(productGrpCode))
            query = query.Where(p => p.Group != null && p.Group.Code == productGrpCode.Trim());

        var types = new List<string>();
        if (ckbproduct == "1") types.Add("PRODUCT");
        if (ckbservices == "1") types.Add("SERVICE");
        if (ckbcombo == "1") types.Add("COMBO");
        if (types.Count > 0)
            query = query.Where(p => types.Contains(p.ProductType));

        if (!string.IsNullOrWhiteSpace(lstattribute))
        {
            var attrs = lstattribute.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var at in attrs)
            {
                var apat = $"%{at}%";
                query = query.Where(p => p.Attributes.Any(a =>
                    EF.Functions.Like(a.Name, apat) || (a.Value != null && EF.Functions.Like(a.Value, apat))));
            }
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pat) ||
                EF.Functions.Like(p.Code, pat) ||
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)));
        }

        var rows = await query.OrderBy(p => p.Code).Take(100).AsNoTracking().ToListAsync();
        return Ok(rows.Select(p => new
        {
            p.Id,
            productCode = p.Code,
            productCodeUser = p.ProductCodeUser ?? p.Code,
            productName = p.Name,
            p.ProductType,
            productGrpCode = p.Group?.Code ?? "",
            productGrpName = p.Group?.Name ?? "",
            p.BrandCode,
            p.BrandName,
            unitCode = p.Uom,
            p.FlagBuy,
            p.FlagSell,
            upBuy = p.CostPrice,
            upSell = p.SalePrice,
            qtyEffSt = p.QtyEffSt > 0 ? p.QtyEffSt : 1,
            p.ProductLevelSys,
            productCodeBase = p.ProductCodeBase ?? p.Code,
            productCodeRoot = p.ProductCodeRoot ?? p.Code,
            orgId = p.OrgId,
            p.FlagSerial,
            p.FlagLot
        }));
    }

    // ==================== ProductOtherInformation.cshtml ====================

    [HttpGet("products/{id:int}/other-info")]
    public async Task<IActionResult> GetProductOtherInfo(int id)
    {
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy hàng hóa." });

        return Ok(ToOtherInfoDto(p));
    }

    [HttpPut("products/{id:int}/other-info")]
    public async Task<IActionResult> UpdateProductOtherInfo(int id, [FromBody] ProductOtherInfoReq r)
    {
        var p = await db.Products.Include(x => x.Units).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy hàng hóa." });

        var nextFlagSerial = r.FlagSerial != null ? (r.FlagSerial == "1" ? "1" : "0") : p.FlagSerial;
        var nextFlagLot = r.FlagLot != null ? (r.FlagLot == "1" ? "1" : "0") : p.FlagLot;

        if (nextFlagSerial == "1" && nextFlagLot == "1")
            return BadRequest(new { errorCode = "Mst_Product_SerialAndLotMutuallyExclusive", error = "Không được bật đồng thời cả quản lý Serial (FlagSerial) và quản lý LOT (FlagLot)!" });

        if (nextFlagSerial == "1" && p.Units.Count > 0)
            return BadRequest(new { errorCode = "Mst_Product_SerialCannotHaveUnits", error = "Sản phẩm đang có đơn vị quy đổi, không thể bật cờ quản lý Serial!" });

        if (nextFlagSerial == "1" || nextFlagLot == "1")
        {
            if (p.ProductType is "COMBO" or "SERVICE")
                return BadRequest(new { errorCode = "Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", error = $"Loại hàng {p.ProductType} không được bật quản lý Serial/LOT!" });

            var usedInComboBom = await db.BomLines
                .Include(b => b.Product)
                .AnyAsync(b => b.ComponentCode == p.Code && b.Product != null && b.Product.ProductType == "COMBO");
            if (usedInComboBom)
                return BadRequest(new { errorCode = "Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", error = $"Hàng hóa \"{p.Code}\" đang là thành phần trong BOM của sản phẩm COMBO, không thể bật quản lý Serial/LOT!" });
        }

        // Partial update: chỉ ghi các cột được gửi khác null, bảo toàn giá/tồn/nhóm/BOM/thuộc tính
        if (r.ProductNameEn != null) p.ProductNameEn = r.ProductNameEn.Trim();
        if (r.ProductStd != null) p.ProductStd = r.ProductStd.Trim();
        if (r.FlagSerial != null) p.FlagSerial = nextFlagSerial;
        if (r.FlagLot != null) p.FlagLot = nextFlagLot;
        if (r.ProductOrigin != null) p.ProductOrigin = r.ProductOrigin.Trim();
        if (r.ProductExpiry != null) p.ProductExpiry = r.ProductExpiry.Trim();
        if (r.ProductQuyCach != null) p.ProductQuyCach = r.ProductQuyCach.Trim();
        if (r.ProductMnfUrl != null) p.ProductMnfUrl = r.ProductMnfUrl.Trim();
        if (r.ProductIntro != null) p.ProductIntro = r.ProductIntro;
        if (r.ProductUserGuide != null) p.ProductUserGuide = r.ProductUserGuide;
        if (r.ProductDrawing != null) p.ProductDrawing = r.ProductDrawing;
        if (!string.IsNullOrWhiteSpace(r.LuBy)) p.LuBy = r.LuBy;
        p.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync();
        return Ok(new { id = p.Id, otherInfo = ToOtherInfoDto(p), message = "Cập nhật thông tin khác thành công!" });
    }

    // ==================== Mst_Province / Mst_District / Mst_Ward (LoadMst_Province.cshtml) ====================

    [HttpGet("provinces")]
    public async Task<IActionResult> ListProvinces([FromQuery] string? q, [FromQuery] string? flagActive)
    {
        var query = db.MstProvinces.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(p => p.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.ProvinceCode, pat) || EF.Functions.Like(p.ProvinceName, pat));
        }
        var rows = await query.OrderBy(p => p.ProvinceCode).AsNoTracking().ToListAsync();
        var distCounts = await db.MstDistricts.GroupBy(d => d.ProvinceCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);

        return Ok(rows.Select(p => ToProvinceDto(p, distCounts.GetValueOrDefault(p.ProvinceCode, 0))));
    }

    [HttpGet("provinces/{code}")]
    public async Task<IActionResult> GetProvince(string code)
    {
        var p = await db.MstProvinces.FirstOrDefaultAsync(x => x.ProvinceCode == code);
        if (p == null)
            return NotFound(new { errorCode = "Mst_Province_NotFound", error = $"Không tìm thấy Tỉnh/Thành phố \"{code}\"." });
        var dc = await db.MstDistricts.CountAsync(d => d.ProvinceCode == p.ProvinceCode);
        return Ok(ToProvinceDto(p, dc));
    }

    [HttpPost("provinces")]
    public async Task<IActionResult> CreateProvince([FromBody] ProvinceReq r)
    {
        if (string.IsNullOrWhiteSpace(r.ProvinceName))
            return BadRequest(new { errorCode = "Mst_Province_InvalidProvinceName", error = "Tên Tỉnh/Thành phố không được trống!" });

        var name = r.ProvinceName.Trim();
        var code = string.IsNullOrWhiteSpace(r.ProvinceCode)
            ? ProductCenterBiz.GenCodeFromTitle(name, "PRV")
            : r.ProvinceCode.Trim().ToUpperInvariant();

        if (!ProductCenterBiz.IsValidCodeNoSpecialChars(code))
            return BadRequest(new { errorCode = "Mst_Province_InvalidProvinceCode", error = "Mã Tỉnh/Thành phố chỉ được chứa chữ cái, số, dấu '-' hoặc '_'!" });

        if (await db.MstProvinces.AnyAsync(x => x.ProvinceCode == code))
            return BadRequest(new { errorCode = "Mst_Province_DuplicateCode", error = $"Mã Tỉnh/Thành phố \"{code}\" đã tồn tại!" });

        var entity = new MstProvince
        {
            ProvinceCode = code,
            ProvinceName = name,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.MstProvinces.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, province = ToProvinceDto(entity, 0), message = "Tạo mới Tỉnh/Thành phố thành công!" });
    }

    [HttpPut("provinces/{code}")]
    public async Task<IActionResult> UpdateProvince(string code, [FromBody] ProvinceReq r)
    {
        var entity = await db.MstProvinces.FirstOrDefaultAsync(x => x.ProvinceCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Province_NotFound", error = $"Không tìm thấy Tỉnh/Thành phố \"{code}\"." });
        if (string.IsNullOrWhiteSpace(r.ProvinceName))
            return BadRequest(new { errorCode = "Mst_Province_InvalidProvinceName", error = "Tên Tỉnh/Thành phố không được trống!" });

        entity.ProvinceName = r.ProvinceName.Trim();
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();
        var dc = await db.MstDistricts.CountAsync(d => d.ProvinceCode == entity.ProvinceCode);
        return Ok(new { id = entity.Id, province = ToProvinceDto(entity, dc), message = "Cập nhật Tỉnh/Thành phố thành công!" });
    }

    [HttpDelete("provinces/{code}")]
    public async Task<IActionResult> DeleteProvince(string code)
    {
        var entity = await db.MstProvinces.FirstOrDefaultAsync(x => x.ProvinceCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Province_NotFound", error = $"Không tìm thấy Tỉnh/Thành phố \"{code}\"." });

        if (await db.Customers.AnyAsync(c => c.ProvinceCode == entity.ProvinceCode))
            return BadRequest(new { errorCode = "Mst_Province_UsedByCustomer", error = $"Tỉnh/Thành phố \"{entity.ProvinceCode}\" đang được khách hàng sử dụng, không thể xóa!" });

        if (await db.MstDistricts.AnyAsync(d => d.ProvinceCode == entity.ProvinceCode))
            return BadRequest(new { errorCode = "Mst_Province_HasDistricts", error = $"Tỉnh/Thành phố \"{entity.ProvinceCode}\" đang có Quận/Huyện trực thuộc, không thể xóa!" });

        db.MstProvinces.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    [HttpGet("districts")]
    public async Task<IActionResult> ListDistricts([FromQuery] string? provinceCode, [FromQuery] string? flagActive, [FromQuery] string? q = null)
    {
        var query = db.MstDistricts.AsQueryable();
        if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(d => d.ProvinceCode == provinceCode.Trim());
        if (flagActive is "1" or "0") query = query.Where(d => d.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(d => EF.Functions.Like(d.DistrictCode, pat) || EF.Functions.Like(d.DistrictName, pat));
        }
        var rows = await query.OrderBy(d => d.DistrictCode).AsNoTracking().ToListAsync();
        return Ok(rows.Select(d => new { d.Id, d.DistrictCode, d.ProvinceCode, d.DistrictName, d.FlagActive, d.LogLUDTimeUtc, d.LogLUBy }));
    }

    [HttpGet("wards")]
    public async Task<IActionResult> ListWards([FromQuery] string? provinceCode, [FromQuery] string? districtCode, [FromQuery] string? flagActive, [FromQuery] string? q = null)
    {
        var query = db.MstWards.AsQueryable();
        if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(w => w.ProvinceCode == provinceCode.Trim());
        if (!string.IsNullOrWhiteSpace(districtCode)) query = query.Where(w => w.DistrictCode == districtCode.Trim());
        if (flagActive is "1" or "0") query = query.Where(w => w.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(w => EF.Functions.Like(w.WardCode, pat) || EF.Functions.Like(w.WardName, pat));
        }
        var rows = await query.OrderBy(w => w.WardCode).AsNoTracking().ToListAsync();
        return Ok(rows.Select(w => new { w.Id, w.WardCode, w.ProvinceCode, w.DistrictCode, w.WardName, w.FlagActive, w.LogLUDTimeUtc, w.LogLUBy }));
    }

    // ==================== Projection DTOs ====================

    private static object ToBomDto(Product parent, BomLine b)
    {
        var (amountBuy, amountSell) = ProductCenterBiz.ComputeBomAmounts(b.Quantity, b.UpBuy, b.UpSell);
        return new
        {
            b.Id,
            b.ProductId,
            productCode = b.ComponentCode,
            componentCode = b.ComponentCode,
            productCodeUser = b.ComponentCodeUser ?? b.ComponentCode,
            productName = b.ComponentName,
            componentName = b.ComponentName,
            qty = b.Quantity,
            quantity = b.Quantity,
            scrapPct = b.ScrapPct,
            uom = b.Uom,
            upBuy = b.UpBuy,
            amountBuy,
            upSell = b.UpSell,
            amountSell,
            orgId = b.OrgId,
            orgIdParent = b.OrgIdParent ?? parent.OrgId.ToString(),
            productCodeParent = b.ProductCodeParent ?? parent.Code,
            b.FlagActive,
            b.LogLUDTimeUtc,
            b.LogLUBy
        };
    }

    private static object ToOtherInfoDto(Product p) => new
    {
        p.Id,
        p.Code,
        productCodeUser = p.ProductCodeUser ?? p.Code,
        productName = p.Name,
        p.ProductType,
        p.ProductNameEn,
        p.ProductStd,
        p.FlagSerial,
        p.FlagLot,
        p.ProductOrigin,
        p.ProductExpiry,
        p.ProductQuyCach,
        p.ProductMnfUrl,
        p.ProductIntro,
        p.ProductUserGuide,
        p.ProductDrawing,
        p.LuBy,
        p.UpdatedAt
    };

    private static object ToProvinceDto(MstProvince p, int districtCount) => new
    {
        p.Id,
        p.ProvinceCode,
        p.ProvinceName,
        p.FlagActive,
        districtCount,
        p.LogLUDTimeUtc,
        p.LogLUBy
    };
}

public class SaveBomReq
{
    public List<BomItemReq>? Items { get; set; }
}

public class BomItemReq
{
    public string? ComponentCode { get; set; }
    public string? ComponentCodeUser { get; set; }
    public string? ComponentName { get; set; }
    public decimal Quantity { get; set; } = 1;
    public decimal ScrapPct { get; set; }
    public string? Uom { get; set; }
    public decimal? UpBuy { get; set; }
    public decimal? UpSell { get; set; }
    public string? OrgIdParent { get; set; }
    public string? ProductCodeParent { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class ProductOtherInfoReq
{
    public string? ProductNameEn { get; set; }
    public string? ProductStd { get; set; }
    public string? FlagSerial { get; set; }
    public string? FlagLot { get; set; }
    public string? ProductOrigin { get; set; }
    public string? ProductExpiry { get; set; }
    public string? ProductQuyCach { get; set; }
    public string? ProductMnfUrl { get; set; }
    public string? ProductIntro { get; set; }
    public string? ProductUserGuide { get; set; }
    public string? ProductDrawing { get; set; }
    public string? LuBy { get; set; }
}

public class ProvinceReq
{
    public string? ProvinceCode { get; set; }
    public string ProvinceName { get; set; } = "";
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}
