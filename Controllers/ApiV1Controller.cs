using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON cho SPA React và cụm màn 1:1 ProductCenter (Mst_Product &amp; Mst_Customer).
/// Đủ 4 tầng: bảng/cột (Const.Main.cs), nghiệp vụ &amp; guard (ProductCenter.Biz + Mst_Product.js/Mst_Customer.js),
/// POST/PUT lưu đủ cột và GET projection trả đủ cột (tránh lỗi câm §12).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Controller(IProductService svc, AppDbContext db, ICache cache, ITenantContext tenant) : ControllerBase
{
    private static readonly HashSet<string> ValidProductTypes = ["PRODUCT", "SERVICE", "COMBO"];
    private static readonly HashSet<string> ValidCustomerTypes = ["CANHAN", "TOCHUC"];
    private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    private static readonly Regex PhoneRx = new(@"^[0-9+\-\s\.()]{8,18}$", RegexOptions.Compiled);
    private static readonly Regex DigitsOnlyRx = new(@"^\d+$", RegexOptions.Compiled);

    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard()
    {
        var key = $"pim:dash:{tenant.OrgId}";
        var hit = await cache.GetAsync<DashDto>(key);
        if (hit != null) { Response.Headers["X-Cache"] = "HIT"; return Ok(hit); }
        var d = await svc.DashboardAsync();
        var dto = new DashDto(d.Products, d.Active, d.Groups, d.WithBom,
            d.ByGroup.Select(g => new ByGroupDto(g.Group, g.Count)).ToList());
        await cache.SetAsync(key, dto, TimeSpan.FromSeconds(30));
        Response.Headers["X-Cache"] = "MISS";
        return Ok(dto);
    }

    [HttpGet("groups")]
    public async Task<IActionResult> Groups()
        => Ok((await svc.GroupsAsync()).Select(g => new { g.Id, g.Code, g.Name }));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup([FromBody] GroupReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên nhóm." });
        var code = string.IsNullOrWhiteSpace(r.Code) ? "" : r.Code.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(code) && await db.Groups.AnyAsync(g => g.Code == code))
            return BadRequest(new { error = $"Mã nhóm \"{code}\" đã tồn tại!" });
        var id = await svc.CreateGroupAsync(new ProductGroup { Name = r.Name.Trim(), Code = code });
        return Ok(new { id });
    }

    [HttpPut("groups/{id:int}")]
    public async Task<IActionResult> UpdateGroup(int id, [FromBody] GroupReq r)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound(new { error = "Không tìm thấy nhóm sản phẩm." });
        if (string.IsNullOrWhiteSpace(r.Name)) return BadRequest(new { error = "Cần tên nhóm." });
        if (!string.IsNullOrWhiteSpace(r.Code))
        {
            var code = r.Code.Trim().ToUpperInvariant();
            if (await db.Groups.AnyAsync(x => x.Id != id && x.Code == code))
                return BadRequest(new { error = $"Mã nhóm \"{code}\" đã tồn tại!" });
            g.Code = code;
        }
        g.Name = r.Name.Trim();
        await db.SaveChangesAsync();
        return Ok(new { g.Id, g.Code, g.Name });
    }

    [HttpDelete("groups/{id:int}")]
    public async Task<IActionResult> DeleteGroup(int id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound(new { error = "Không tìm thấy nhóm sản phẩm." });
        if (await db.Products.AnyAsync(p => p.GroupId == id))
            return BadRequest(new { error = $"Nhóm \"{g.Name}\" đang có sản phẩm sử dụng, không thể xóa!" });
        db.Groups.Remove(g);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Mst_Product ====================

    [HttpGet("products")]
    public async Task<IActionResult> Products(
        [FromQuery] string? q,
        [FromQuery] int? groupId,
        [FromQuery] string? productGrpCode,
        [FromQuery] string? productType,
        [FromQuery] string? brandCode,
        [FromQuery] string? flagActive,
        [FromQuery] string? ckbproduct,
        [FromQuery] string? ckbservices,
        [FromQuery] string? ckbcombo,
        [FromQuery] string? lstattribute,
        [FromQuery] string? approvalStatus = null)
    {
        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Units)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Variants)
            .AsQueryable();

        if (groupId.HasValue) query = query.Where(p => p.GroupId == groupId.Value);
        if (!string.IsNullOrWhiteSpace(productGrpCode))
        {
            var grps = productGrpCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (grps.Length > 0)
                query = query.Where(p => p.Group != null && grps.Contains(p.Group.Code));
        }
        if (!string.IsNullOrWhiteSpace(brandCode))
            query = query.Where(p => p.BrandCode == brandCode.Trim());

        var types = new List<string>();
        if (!string.IsNullOrWhiteSpace(productType)) types.Add(productType.Trim().ToUpperInvariant());
        if (ckbproduct == "1") types.Add("PRODUCT");
        if (ckbservices == "1") types.Add("SERVICE");
        if (ckbcombo == "1") types.Add("COMBO");
        if (types.Count > 0)
            query = query.Where(p => types.Contains(p.ProductType));

        if (flagActive == "1") query = query.Where(p => p.Status == ProductStatus.Active);
        else if (flagActive == "0") query = query.Where(p => p.Status == ProductStatus.Inactive);
        if (!string.IsNullOrWhiteSpace(approvalStatus))
        {
            var normApp = ProductCenterBiz.NormalizeApprovalStatus(approvalStatus);
            if (!string.IsNullOrEmpty(normApp))
                query = query.Where(p => p.ApprovalStatus == normApp);
        }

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
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, pat)));
        }

        var list = await query.OrderBy(p => p.Code).AsNoTracking().ToListAsync();
        return Ok(list.Select(ToListDto));
    }

    [HttpGet("products/{id:int}")]
    public async Task<IActionResult> Product(int id)
    {
        var p = await svc.GetAsync(id);
        return p == null ? NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm." }) : Ok(ToDetailDto(p));
    }

    [HttpPost("products")]
    public async Task<IActionResult> Save([FromBody] ProductReq r)
    {
        // Guard 1: Tên hàng & Mã hàng bắt buộc (Mst_Product.js:30-31)
        if (string.IsNullOrWhiteSpace(r.Name))
            return BadRequest(new { errorCode = "Mst_Product_InvalidProductName", error = "Tên hàng không được trống!" });

        var codeCandidate = (r.Code ?? r.ProductCodeUser ?? "").Trim();
        var userCodeCandidate = (r.ProductCodeUser ?? r.Code ?? "").Trim();
        if (string.IsNullOrWhiteSpace(userCodeCandidate))
            return BadRequest(new { errorCode = "Mst_Product_InvalidProductCodeUser", error = "Mã hàng (ProductCodeUser) không được trống!" });

        // Guard 2: Loại hàng hợp lệ PRODUCT/SERVICE/COMBO (Mst_Product.js:29)
        var prodType = string.IsNullOrWhiteSpace(r.ProductType) ? "PRODUCT" : r.ProductType.Trim().ToUpperInvariant();
        if (!ValidProductTypes.Contains(prodType))
            return BadRequest(new { errorCode = "Mst_Product_InvalidProductType", error = "Loại hàng không hợp lệ (PRODUCT / SERVICE / COMBO)!" });

        // Guard 2b: Nhóm hàng bắt buộc (Mst_Product.js:32, ProductInformation.cshtml:89)
        int? groupId = r.GroupId;
        if (!groupId.HasValue && !string.IsNullOrWhiteSpace(r.ProductGrpCode))
        {
            var grp = await db.Groups.FirstOrDefaultAsync(g => g.Code == r.ProductGrpCode.Trim());
            groupId = grp?.Id;
        }
        if (!groupId.HasValue)
            return BadRequest(new { errorCode = "Mst_Product_InvalidProductGrpCode", error = "Nhóm hàng (ProductGrpCode / GroupId) không được trống!" });

        // Guard 3: Cập nhật sản phẩm phải tồn tại (zTemp.cs:73 Mst_Product_CheckDB_ProductNotFound)
        if (r.Id > 0)
        {
            var exists = await db.Products.AnyAsync(x => x.Id == r.Id);
            if (!exists)
                return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm để cập nhật." });
        }

        // Guard 4: Kiểm tra trùng mã hàng Code / ProductCodeUser trong cùng Org (zTemp.cs:157,2525)
        if (!string.IsNullOrWhiteSpace(codeCandidate))
        {
            var dupCode = await db.Products.AnyAsync(x =>
                x.Id != r.Id &&
                (x.Code == codeCandidate || (x.ProductCodeUser != null && x.ProductCodeUser == userCodeCandidate)));
            if (dupCode)
                return BadRequest(new
                {
                    errorCode = "Mst_Product_Create_InvalidProductCodeUK",
                    error = $"Mã hàng \"{userCodeCandidate}\" đã tồn tại trong hệ thống!"
                });
        }

        // Guard 5: GTIN phải là chữ số và không trùng sản phẩm khác (zTemp.cs:1685-1698, 2660-2715)
        var gtin = string.IsNullOrWhiteSpace(r.Gtin) ? null : r.Gtin.Trim();
        if (gtin != null)
        {
            if (!DigitsOnlyRx.IsMatch(gtin))
                return BadRequest(new { errorCode = "Mst_Product_Create_IsNotNumberGTIN", error = "Mã GTIN phải là chuỗi chữ số!" });
            var dupGtin = await db.Products.AnyAsync(x => x.Id != r.Id && x.Gtin == gtin);
            if (dupGtin)
                return BadRequest(new { errorCode = "Mst_Product_Create_InvalidGTIN", error = $"Mã GTIN \"{gtin}\" đã tồn tại ở hàng hóa khác!" });
        }

        if (r.CostPrice < 0 || r.SalePrice < 0 || (r.Units ?? []).Any(u => u.UpBuy < 0 || u.UpSell < 0))
            return BadRequest(new { errorCode = "Mst_Product_InvalidPrice", error = "Giá mua và giá bán không được âm!" });

        // Guard 6: Định mức tồn kho hợp lệ
        if (r.QtyMinSt < 0 || r.QtyEffSt < 0 || r.QtyMaxSt < 0)
            return BadRequest(new { errorCode = "Mst_Product_InvalidStockQty", error = "Định mức tồn kho (Min/Eff/Max) không được âm!" });
        if (r.QtyMaxSt > 0 && r.QtyMinSt > r.QtyMaxSt)
            return BadRequest(new { errorCode = "Mst_Product_InvalidStockRange", error = "Tồn kho nhỏ nhất (QtyMinSt) không được lớn hơn tồn kho lớn nhất (QtyMaxSt)!" });

        // Guard 6b: Loại trừ lẫn nhau FlagSerial <-> FlagLot (Mst_Product.js / Audit #3)
        var flagSerial = r.FlagSerial == "1" ? "1" : "0";
        var flagLot = r.FlagLot == "1" ? "1" : "0";
        if (flagSerial == "1" && flagLot == "1")
            return BadRequest(new { errorCode = "Mst_Product_SerialAndLotMutuallyExclusive", error = "Không được bật đồng thời cả quản lý Serial (FlagSerial) và quản lý LOT (FlagLot)!" });

        // Guard 7: Đơn vị tính quy đổi & cờ Serial (Mst_Product.js:69-73, 1160)
        var basicUom = string.IsNullOrWhiteSpace(r.Uom) ? "cái" : r.Uom.Trim();
        var validUnits = r.Units?.Where(u => !string.IsNullOrWhiteSpace(u.UnitCode)).ToList();
        if (validUnits != null && validUnits.Count > 0)
        {
            if (flagSerial == "1")
                return BadRequest(new { errorCode = "Mst_Product_SerialCannotHaveUnits", error = "Cờ quản lý Serial không có đơn vị quy đổi!" });

            var seenUnits = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { basicUom };
            foreach (var u in validUnits)
            {
                var uName = u.UnitCode.Trim();
                if (uName.Equals(basicUom, StringComparison.OrdinalIgnoreCase))
                    return BadRequest(new { errorCode = "Mst_Product_DuplicateUnitCode", error = "Đơn vị khác không được trùng đơn vị cơ bản!" });
                if (!seenUnits.Add(uName))
                    return BadRequest(new { errorCode = "Mst_Product_DuplicateUnitCode", error = $"Đơn vị quy đổi \"{uName}\" bị trùng!" });
                if (u.ValConvert <= 0)
                    return BadRequest(new { errorCode = "Mst_Product_InvalidValConvert", error = $"Số lượng quy đổi của đơn vị \"{uName}\" phải > 0!" });
            }
        }

        // Guard 8: Luật COMBO & Prd_BOM (Mst_Product.js:49-59, zTemp.cs:2534-2658)
        var bomInput = (r.Bom ?? []).Where(b => !string.IsNullOrWhiteSpace(b.ComponentName) || !string.IsNullOrWhiteSpace(b.ComponentCode)).ToList();
        if (bomInput.Any(b => b.Quantity <= 0))
            return BadRequest(new { errorCode = "Mst_Product_InvalidBomQty", error = "Số lượng định mức của hàng thành phần phải > 0!" });
        var compProductMap = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        var compCodes = bomInput.Where(b => !string.IsNullOrWhiteSpace(b.ComponentCode)).Select(b => b.ComponentCode!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (compCodes.Count > 0)
        {
            var compProducts = await db.Products.AsNoTracking().Where(x => compCodes.Contains(x.Code)).ToListAsync();
            foreach (var cp in compProducts) compProductMap[cp.Code] = cp;
        }
        if (prodType == "COMBO")
        {
            if (bomInput.Count == 0)
                return BadRequest(new { errorCode = "Mst_Product_Create_InvalidCOMBO", error = "Danh sách hàng thành phần trống!" });

            foreach (var cp in compProductMap.Values)
            {
                if (cp.ProductType == "COMBO")
                    return BadRequest(new { errorCode = "Mst_Product_Create_InvalidCOMBO", error = $"Loại sản phẩm là combo thì hàng thành phần không chứa combo {cp.Name}!" });
                if (cp.FlagSerial == "1" || cp.FlagLot == "1")
                    return BadRequest(new { errorCode = "Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", error = $"Hàng thành phần \"{cp.Code}\" quản lý Serial/LOT không được nằm trong COMBO!" });
            }
        }

        if (bomInput.Count > 0)
        {
            var allBomRows = await db.BomLines
                .Where(b => b.ProductCodeParent != null && b.ProductCodeParent != codeCandidate)
                .Select(b => new { Parent = b.ProductCodeParent!, Child = b.ComponentCode })
                .ToListAsync();
            var graph = allBomRows
                .GroupBy(x => x.Parent, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Child).ToList(), StringComparer.OrdinalIgnoreCase);
            var (hasCycle, cyclePath) = ProductCenterBiz.DetectBomCycle(codeCandidate, compCodes, graph);
            if (hasCycle)
                return BadRequest(new { errorCode = "Mst_Product_BomCycleDetected", error = $"Phát hiện chu trình BOM đa cấp không hợp lệ: {cyclePath}" });
        }

        var status = r.FlagActive != null
            ? (r.FlagActive == "0" ? ProductStatus.Inactive : ProductStatus.Active)
            : (ProductStatus)r.Status;

        // Phát hành chỉ đi qua /workflow (người duyệt khác người trình): lưu hồ sơ không được tự đổi trạng thái duyệt.
        var approval = r.Id == 0 ? "Draft" : "";

        var p = new Product
        {
            Id = r.Id,
            Code = codeCandidate,
            ProductCodeUser = string.IsNullOrWhiteSpace(userCodeCandidate) ? null : userCodeCandidate,
            ProductType = prodType,
            ProductLevelSys = string.IsNullOrWhiteSpace(r.ProductLevelSys) ? "ROOTPRD" : r.ProductLevelSys.Trim(),
            ProductCodeBase = r.ProductCodeBase,
            ProductCodeRoot = r.ProductCodeRoot,
            ProductCodeNetwork = r.ProductCodeNetwork,
            ProductDelType = r.ProductDelType,
            Name = r.Name.Trim(),
            ProductNameEn = r.ProductNameEn,
            GroupId = groupId,
            BrandCode = r.BrandCode,
            BrandName = r.BrandName,
            Uom = basicUom,
            ValConvert = r.ValConvert <= 0 ? 1 : r.ValConvert,
            Barcode = r.Barcode,
            VatRateCode = r.VatRateCode,
            Gtin = gtin,
            SsccType = r.SsccType,
            CostPrice = r.CostPrice,
            SalePrice = r.SalePrice,
            FlagSell = r.FlagSell == "0" ? "0" : "1",
            FlagBuy = r.FlagBuy == "0" ? "0" : "1",
            QtyMinSt = r.QtyMinSt,
            QtyEffSt = r.QtyEffSt,
            QtyMaxSt = r.QtyMaxSt,
            FlagSerial = flagSerial,
            FlagLot = flagLot,
            FlagFg = r.FlagFg == "1" ? "1" : "0",
            ProductStd = r.ProductStd,
            ProductExpiry = r.ProductExpiry,
            ProductQuyCach = r.ProductQuyCach,
            ProductMnfUrl = r.ProductMnfUrl,
            ProductIntro = r.ProductIntro,
            ProductUserGuide = r.ProductUserGuide,
            ProductDrawing = r.ProductDrawing,
            ProductOrigin = r.ProductOrigin,
            ImageUrl = r.ImageUrl,
            ProductImagePathList = r.ProductImagePathList,
            ProductFilePathList = r.ProductFilePathList,
            ListOfPrdDynamicFieldValue = r.ListOfPrdDynamicFieldValue,
            Description = r.Description ?? r.Remark,
            Status = status,
            ApprovalStatus = approval,
            WeightGram = Math.Max(0m, r.WeightGram),
            LengthCm = Math.Max(0m, r.LengthCm),
            WidthCm = Math.Max(0m, r.WidthCm),
            HeightCm = Math.Max(0m, r.HeightCm),
            DTimeUsed = r.DTimeUsed,
            CustomField1 = r.CustomField1,
            CustomField2 = r.CustomField2,
            CustomField3 = r.CustomField3,
            CustomField4 = r.CustomField4,
            CustomField5 = r.CustomField5,
            CodeGuid = r.CodeGuid,
            CreateBy = r.CreateBy,
            LuBy = r.LuBy ?? User?.Identity?.Name ?? "system"
        };
        var attrs = (r.Attributes ?? []).Select(a => new ProductAttribute { Name = a.Name, Value = a.Value }).ToList();
        var bom = bomInput.Select(b =>
        {
            var cCode = (b.ComponentCode ?? "").Trim();
            compProductMap.TryGetValue(cCode, out var cp);
            return new BomLine
            {
                ProductCodeParent = codeCandidate,
                OrgIdParent = b.OrgIdParent,
                ComponentCode = cCode,
                ComponentCodeUser = string.IsNullOrWhiteSpace(b.ComponentCodeUser) ? (cp?.ProductCodeUser ?? cCode) : b.ComponentCodeUser.Trim(),
                ComponentName = string.IsNullOrWhiteSpace(b.ComponentName) ? (cp?.Name ?? cCode) : b.ComponentName.Trim(),
                Quantity = b.Quantity <= 0 ? 1 : b.Quantity,
                ScrapPct = Math.Max(0m, b.ScrapPct),
                Uom = string.IsNullOrWhiteSpace(b.Uom) ? (cp?.Uom ?? "cái") : b.Uom!.Trim(),
                UpBuy = b.UpBuy ?? cp?.CostPrice ?? 0,
                UpSell = b.UpSell ?? cp?.SalePrice ?? 0,
                FlagActive = "1",
                LogLUDTimeUtc = DateTime.UtcNow,
                LogLUBy = r.LuBy ?? User?.Identity?.Name ?? "system"
            };
        }).ToList();
        var units = validUnits?.Select(u => new ProductUnit
        {
            UnitCode = u.UnitCode.Trim(),
            ValConvert = u.ValConvert <= 0 ? 1 : u.ValConvert,
            UpBuy = u.UpBuy,
            UpSell = u.UpSell,
            FlagSell = u.FlagSell == "0" ? "0" : "1",
            FlagBuy = u.FlagBuy == "0" ? "0" : "1",
            ProductLevelSys = string.IsNullOrWhiteSpace(u.ProductLevelSys) ? "L2PRD" : u.ProductLevelSys!
        }).ToList();

        var id = await svc.SaveProductAsync(p, attrs, bom, units);
        var saved = await svc.GetAsync(id);
        return Ok(new { id, product = saved != null ? ToDetailDto(saved) : null });
    }

    [HttpPut("products/{id:int}")]
    public Task<IActionResult> UpdateProduct(int id, [FromBody] ProductReq r)
    {
        r.Id = id;
        return Save(r);
    }

    [HttpPost("products/stop")]
    public async Task<IActionResult> StopProducts([FromBody] IdListReq r)
    {
        if (r.Ids == null || r.Ids.Count == 0) return BadRequest(new { error = "Chưa chọn hàng hóa." });
        var rows = await db.Products.Where(p => r.Ids.Contains(p.Id)).ToListAsync();
        foreach (var p in rows) { p.Status = ProductStatus.Inactive; p.UpdatedAt = DateTime.Now; }
        await db.SaveChangesAsync();
        return Ok(new { updated = rows.Count, message = "Ngừng kinh doanh hàng hóa thành công!" });
    }

    [HttpPost("products/active")]
    public async Task<IActionResult> ActiveProducts([FromBody] IdListReq r)
    {
        if (r.Ids == null || r.Ids.Count == 0) return BadRequest(new { error = "Chưa chọn hàng hóa." });
        var rows = await db.Products.Where(p => r.Ids.Contains(p.Id)).ToListAsync();
        foreach (var p in rows) { p.Status = ProductStatus.Active; p.UpdatedAt = DateTime.Now; }
        await db.SaveChangesAsync();
        return Ok(new { updated = rows.Count, message = "Kinh doanh hàng hóa thành công!" });
    }

    [HttpPost("products/delete")]
    public async Task<IActionResult> DeleteProducts([FromBody] IdListReq r)
    {
        if (r.Ids == null || r.Ids.Count == 0) return BadRequest(new { error = "Chưa chọn bản ghi cần xóa!" });
        var rows = await db.Products.Where(p => r.Ids.Contains(p.Id)).ToListAsync();
        // Guard DTimeUsed (zTemp.cs:6690 Mst_Product_Delete_InvalidDTimeUsed)
        var used = rows.FirstOrDefault(p => p.DTimeUsed != null);
        if (used != null)
            return BadRequest(new
            {
                errorCode = "Mst_Product_Delete_InvalidDTimeUsed",
                error = $"Hàng hóa \"{used.ProductCodeUser ?? used.Code}\" đã phát sinh giao dịch (DTimeUsed) không thể xóa!"
            });
        var codes = rows.Select(p => p.Code).ToList();
        var parent = await db.BomLines.FirstOrDefaultAsync(b => codes.Contains(b.ComponentCode) && !r.Ids.Contains(b.ProductId));
        if (parent != null)
            return BadRequest(new
            {
                errorCode = "Mst_Product_Delete_UsedInBom",
                error = $"Hàng hóa \"{parent.ComponentCode}\" đang là thành phần định mức của \"{parent.ProductCodeParent}\", không thể xóa!"
            });
        var ordered = await db.OrderPos.Where(o => codes.Contains(o.ProductCode!) || o.Items.Any(i => codes.Contains(i.ProductCode))).Select(o => o.OrderPoNo).FirstOrDefaultAsync();
        if (ordered != null)
            return BadRequest(new { errorCode = "Mst_Product_Delete_UsedInOrder", error = $"Hàng hóa đang nằm trong đơn {ordered}, không thể xóa. Hãy dùng Ngừng kinh doanh." });
        db.Products.RemoveRange(rows);
        await db.SaveChangesAsync();
        return Ok(new { deleted = rows.Count });
    }

    // ==================== Product Approval Workflow (Draft -> Review -> Published -> Archived) ====================

    [HttpPost("products/{id:int}/workflow")]
    public async Task<IActionResult> TransitionProductWorkflow(int id, [FromBody] ProductWorkflowReq r)
    {
        var prod = await db.Products.Include(p => p.Attributes).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm." });

        // Ưu tiên danh tính đã xác thực trên HTTP pipeline để chặn giả mạo Actor; fallback r.Actor khi gọi nội bộ/unit test không có ClaimsPrincipal.
        var claimActor = User?.FindFirst("email")?.Value
            ?? User?.Identity?.Name
            ?? User?.FindFirst("sub")?.Value;
        var actor = !string.IsNullOrWhiteSpace(claimActor)
            ? claimActor
            : (string.IsNullOrWhiteSpace(r.Actor) ? "checker.admin" : r.Actor.Trim());
        var (ok, errCode, errMsg) = ProductCenterBiz.ValidateProductWorkflowTransition(
            prod.ApprovalStatus, r.TargetStatus, prod.SubmittedBy, actor);
        if (!ok)
            return BadRequest(new { errorCode = errCode, error = errMsg });

        var next = ProductCenterBiz.NormalizeApprovalStatus(r.TargetStatus);
        if (next == "Review")
        {
            prod.SubmittedBy = actor;
            prod.SubmittedAtUtc = DateTime.UtcNow;
            prod.ApprovalNote = r.Note?.Trim();
        }
        else if (next is "Published" or "Draft")
        {
            prod.ReviewedBy = actor;
            prod.ReviewedAtUtc = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(r.Note)) prod.ApprovalNote = r.Note.Trim();
            if (next == "Published") prod.Status = ProductStatus.Active;
        }
        else if (next == "Archived")
        {
            prod.ReviewedBy = actor;
            prod.ReviewedAtUtc = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(r.Note)) prod.ApprovalNote = r.Note.Trim();
            prod.Status = ProductStatus.Inactive;
        }

        prod.ApprovalStatus = next;
        prod.LuBy = actor;
        prod.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();

        if (next == "Published")
        {
            var nextVer = (await db.ProductVersions.Where(v => v.ProductId == prod.Id).MaxAsync(v => (int?)v.VersionNo) ?? 0) + 1;
            var snap = System.Text.Json.JsonSerializer.Serialize(new
            {
                prod.Code, prod.Name, prod.ProductNameEn, prod.Uom, prod.VatRateCode,
                prod.CostPrice, prod.SalePrice, prod.WeightGram, prod.LengthCm, prod.WidthCm, prod.HeightCm,
                prod.ProductOrigin, prod.ProductStd, prod.Gtin, prod.Barcode, prod.Description
            });
            db.ProductVersions.Add(new ProductVersion
            {
                ProductId = prod.Id,
                ProductCode = prod.Code,
                VersionNo = nextVer,
                ApprovalStatus = "Published",
                SnapshotJson = snap,
                ChangeSummary = string.IsNullOrWhiteSpace(r.Note) ? $"Phát hành phiên bản v{nextVer}" : r.Note.Trim(),
                CreatedBy = actor,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var saved = await svc.GetAsync(id);
        return Ok(new { id = prod.Id, approvalStatus = prod.ApprovalStatus, product = saved != null ? ToDetailDto(saved) : null });
    }

    // ==================== Variant Matrix (Color x Size / Spec) ====================

    [HttpGet("products/{id:int}/variants")]
    public async Task<IActionResult> ListVariants(int id)
    {
        var prod = await db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm." });

        return Ok(new
        {
            productId = prod.Id,
            productCode = prod.Code,
            productName = prod.Name,
            items = prod.Variants.OrderBy(v => v.SkuCode).Select(ToVariantDto)
        });
    }

    [HttpPost("products/{id:int}/variants/generate")]
    public async Task<IActionResult> GenerateVariantMatrix(int id, [FromBody] GenerateVariantMatrixReq r)
    {
        var prod = await db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm." });

        var colors = (r.Colors ?? []).Select(x => x.Trim()).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var sizes = (r.Sizes ?? []).Select(x => x.Trim()).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (colors.Count == 0 || sizes.Count == 0)
            return BadRequest(new { errorCode = "Mst_Product_InvalidVariantAxes", error = "Cần ít nhất 1 giá trị cho mỗi trục biến thể (Màu sắc & Kích thước)!" });

        var existingSkus = (await db.ProductVariants.Select(v => v.SkuCode).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var created = new List<ProductVariant>();
        foreach (var color in colors)
        {
            foreach (var size in sizes)
            {
                var cSlug = ProductCenterBiz.GenCodeFromTitle(color, "C");
                var sSlug = ProductCenterBiz.GenCodeFromTitle(size, "S");
                var sku = $"{prod.Code}-{cSlug}-{sSlug}";
                if (!existingSkus.Add(sku)) continue;

                var v = new ProductVariant
                {
                    ProductId = prod.Id,
                    SkuCode = sku,
                    Color = color,
                    Size = size,
                    SpecLabel = $"{color} · {size}",
                    CostPrice = r.BaseCostPrice ?? prod.CostPrice,
                    SalePrice = r.BaseSalePrice ?? prod.SalePrice,
                    StockQty = r.DefaultStockQty,
                    FlagActive = "1"
                };
                created.Add(v);
                db.ProductVariants.Add(v);
            }
        }
        await db.SaveChangesAsync();
        var all = await db.ProductVariants.AsNoTracking().Where(v => v.ProductId == id).OrderBy(v => v.SkuCode).ToListAsync();
        return Ok(new { added = created.Count, total = all.Count, items = all.Select(ToVariantDto) });
    }

    [HttpPut("products/variants/{variantId:int}")]
    public async Task<IActionResult> UpdateVariant(int variantId, [FromBody] VariantUpdateReq r)
    {
        var v = await db.ProductVariants.FirstOrDefaultAsync(x => x.Id == variantId);
        if (v == null) return NotFound(new { error = "Không tìm thấy biến thể." });
        if (r.CostPrice.HasValue) v.CostPrice = Math.Max(0, r.CostPrice.Value);
        if (r.SalePrice.HasValue) v.SalePrice = Math.Max(0, r.SalePrice.Value);
        if (r.StockQty.HasValue) v.StockQty = Math.Max(0, r.StockQty.Value);
        if (r.Barcode != null) v.Barcode = r.Barcode.Trim();
        if (r.FlagActive is "1" or "0") v.FlagActive = r.FlagActive;
        await db.SaveChangesAsync();
        return Ok(new { item = ToVariantDto(v) });
    }

    [HttpDelete("products/variants/{variantId:int}")]
    public async Task<IActionResult> DeleteVariant(int variantId)
    {
        var v = await db.ProductVariants.FirstOrDefaultAsync(x => x.Id == variantId);
        if (v == null) return NotFound(new { error = "Không tìm thấy biến thể." });
        db.ProductVariants.Remove(v);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    /// <summary>Port 1:1 Mst_ProductController.LoadData (:411-465) — trả danh sách Base &amp; L2PRD kèm thuộc tính &amp; ProductDelType.</summary>
    [HttpGet("products/load-data")]
    public async Task<IActionResult> LoadProductHierarchy([FromQuery] string? prcode)
    {
        var all = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Units)
            .Include(p => p.Attributes)
            .OrderBy(p => p.Code)
            .AsNoTracking().ToListAsync();

        var rootCode = prcode?.Trim();
        List<Product> baseList;
        if (!string.IsNullOrWhiteSpace(rootCode))
        {
            var matched = all.FirstOrDefault(p => p.Code == rootCode || p.ProductCodeUser == rootCode);
            var effectiveRoot = matched?.ProductCodeRoot ?? rootCode;
            baseList = all.Where(p => p.Code == effectiveRoot || p.ProductCodeRoot == effectiveRoot).ToList();
        }
        else
        {
            baseList = all;
        }

        var lstBase = baseList.Select(p =>
        {
            var isRoot = string.Equals(p.Code, p.ProductCodeRoot ?? p.Code, StringComparison.OrdinalIgnoreCase);
            return new
            {
                p.Id,
                productCode = p.Code,
                productCodeUser = p.ProductCodeUser ?? p.Code,
                p.ProductType,
                productTypeName = p.ProductType switch { "SERVICE" => "Dịch vụ", "COMBO" => "Combo", _ => "Hàng hóa" },
                productGrpCode = p.Group?.Code,
                productGrpName = p.Group?.Name,
                p.BrandCode,
                p.BrandName,
                p.ProductLevelSys,
                productDelType = isRoot ? "ROOTBASEPRD" : "BASEPRD",
                productCodeBase = p.ProductCodeBase ?? p.Code,
                productCodeRoot = p.ProductCodeRoot ?? p.Code,
                orgId = p.OrgId,
                productName = p.Name,
                unitCode = p.Uom,
                p.ValConvert,
                p.QtyEffSt,
                upBuy = p.CostPrice,
                upSell = p.SalePrice,
                p.FlagBuy,
                p.FlagSell,
                p.ProductOrigin,
                p.ImageUrl,
                p.ProductImagePathList,
                p.ProductFilePathList,
                p.ProductDrawing,
                p.ProductMnfUrl,
                flagActive = p.Status == ProductStatus.Active ? "1" : "0",
                attributes = p.Attributes.Select(a => new { a.Name, a.Value }),
                level2 = p.Units.Select(u => new
                {
                    u.Id,
                    productId = p.Id,
                    productCode = $"{p.Code}::{u.UnitCode}",
                    productCodeUser = $"{p.ProductCodeUser ?? p.Code}-{u.UnitCode}",
                    p.ProductType,
                    productTypeName = p.ProductType switch { "SERVICE" => "Dịch vụ", "COMBO" => "Combo", _ => "Hàng hóa" },
                    productGrpCode = p.Group?.Code,
                    productGrpName = p.Group?.Name,
                    p.BrandCode,
                    p.BrandName,
                    productLevelSys = string.IsNullOrWhiteSpace(u.ProductLevelSys) ? "L2PRD" : u.ProductLevelSys,
                    productDelType = "L2PRD",
                    productCodeBase = p.ProductCodeBase ?? p.Code,
                    productCodeRoot = p.ProductCodeRoot ?? p.Code,
                    orgId = p.OrgId,
                    productName = $"{p.Name} ({u.UnitCode})",
                    u.UnitCode,
                    u.ValConvert,
                    p.QtyEffSt,
                    u.UpBuy,
                    u.UpSell,
                    u.FlagBuy,
                    u.FlagSell,
                    flagActive = p.Status == ProductStatus.Active ? "1" : "0"
                }).ToList()
            };
        }).ToList();

        return Ok(new { prcode = rootCode, count = lstBase.Count, lstPrdBase = lstBase });
    }

    /// <summary>Thêm nhanh ĐVT quy đổi cấp L2PRD từ màn LoadData.cshtml (ADDDATA).</summary>
    [HttpPost("products/{id:int}/units")]
    public async Task<IActionResult> AddProductUnit(int id, [FromBody] ProductUnitReq u)
    {
        var prod = await db.Products.Include(p => p.Units).FirstOrDefaultAsync(p => p.Id == id);
        if (prod == null)
            return NotFound(new { errorCode = "Mst_Product_CheckDB_ProductNotFound", error = "Không tìm thấy sản phẩm." });
        if (prod.FlagSerial == "1")
            return BadRequest(new { errorCode = "Mst_Product_SerialCannotHaveUnits", error = "Cờ quản lý Serial không có đơn vị quy đổi!" });
        var uCode = (u.UnitCode ?? "").Trim();
        if (string.IsNullOrWhiteSpace(uCode))
            return BadRequest(new { errorCode = "Mst_Product_InvalidUnitCode", error = "Tên đơn vị quy đổi không được trống!" });
        if (uCode.Equals(prod.Uom, StringComparison.OrdinalIgnoreCase) || prod.Units.Any(x => x.UnitCode.Equals(uCode, StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { errorCode = "Mst_Product_DuplicateUnitCode", error = $"Đơn vị quy đổi \"{uCode}\" bị trùng với đơn vị hiện có!" });
        if (u.ValConvert <= 0)
            return BadRequest(new { errorCode = "Mst_Product_InvalidValConvert", error = "Số lượng quy đổi (ValConvert) phải > 0!" });

        var entity = new ProductUnit
        {
            ProductId = prod.Id,
            UnitCode = uCode,
            ValConvert = u.ValConvert,
            UpBuy = u.UpBuy,
            UpSell = u.UpSell,
            FlagSell = u.FlagSell == "0" ? "0" : "1",
            FlagBuy = u.FlagBuy == "0" ? "0" : "1",
            ProductLevelSys = string.IsNullOrWhiteSpace(u.ProductLevelSys) ? "L2PRD" : u.ProductLevelSys.Trim()
        };
        db.ProductUnits.Add(entity);
        prod.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, unit = new { entity.Id, entity.ProductId, entity.UnitCode, entity.ValConvert, entity.UpBuy, entity.UpSell, entity.FlagSell, entity.FlagBuy, entity.ProductLevelSys } });
    }

    [HttpDelete("products/{id:int}/units/{unitId:int}")]
    public async Task<IActionResult> DeleteProductUnit(int id, int unitId)
    {
        var unit = await db.ProductUnits.FirstOrDefaultAsync(x => x.ProductId == id && x.Id == unitId);
        if (unit == null) return NotFound(new { errorCode = "Mst_Product_UnitNotFound", error = "Không tìm thấy đơn vị tính quy đổi." });
        db.ProductUnits.Remove(unit);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // Catalog công khai theo mã (cấp cho WMS/DMS/Stamp) — chỉ SP Active.
    [HttpGet("catalog/{code}")]
    public async Task<IActionResult> Catalog(string code)
    {
        var p = await svc.GetByCodeAsync(code);
        if (p == null || p.Status != ProductStatus.Active) return NotFound(new { error = "Không tìm thấy sản phẩm Active." });
        return Ok(new { p.Code, p.Name, p.Uom, p.Barcode, p.SalePrice, group = p.Group?.Name, attributes = p.Attributes.Select(a => new { a.Name, a.Value }) });
    }

    // ==================== Mst_Customer ====================

    [HttpGet("customers")]
    public async Task<IActionResult> Customers(
        [FromQuery] string? q,
        [FromQuery] string? customerType,
        [FromQuery] string? customerGrpCode,
        [FromQuery] string? customerSourceCode,
        [FromQuery] string? customerMobilePhone,
        [FromQuery] string? contactEmail,
        [FromQuery] string? flagDealer,
        [FromQuery] string? flagSupplier,
        [FromQuery] string? flagShipper,
        [FromQuery] string? flagEndUser,
        [FromQuery] string? flagBank,
        [FromQuery] string? flagInsurrance,
        [FromQuery] string? flagActive)
    {
        var query = db.Customers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.CustomerName, pat) ||
                EF.Functions.Like(c.CustomerCode, pat) ||
                (c.CustomerMobilePhone != null && EF.Functions.Like(c.CustomerMobilePhone, pat)) ||
                (c.ContactEmail != null && EF.Functions.Like(c.ContactEmail, pat)));
        }
        if (!string.IsNullOrWhiteSpace(customerType))
        {
            var cts = customerType.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cts.Length > 0) query = query.Where(c => cts.Contains(c.CustomerType));
        }
        if (!string.IsNullOrWhiteSpace(customerGrpCode))
        {
            var grps = customerGrpCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (grps.Length == 1)
            {
                var gpat = $"%{grps[0]}%";
                query = query.Where(c => c.CustomerGrpCode != null && EF.Functions.Like(c.CustomerGrpCode, gpat));
            }
            else if (grps.Length > 1)
            {
                var allMatched = await query.AsNoTracking().ToListAsync();
                allMatched = allMatched.Where(c => !string.IsNullOrWhiteSpace(c.CustomerGrpCode) &&
                    grps.Any(g => c.CustomerGrpCode!.Contains(g, StringComparison.OrdinalIgnoreCase))).ToList();
                return Ok(ApplyRemainingCustomerFilters(allMatched, customerSourceCode, customerMobilePhone, contactEmail,
                    flagDealer, flagSupplier, flagShipper, flagEndUser, flagBank, flagInsurrance, flagActive)
                    .OrderBy(c => c.CustomerCode).Select(ToCustomerDto));
            }
        }
        if (!string.IsNullOrWhiteSpace(customerSourceCode))
        {
            var srcs = customerSourceCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (srcs.Length > 0) query = query.Where(c => c.CustomerSourceCode != null && srcs.Contains(c.CustomerSourceCode));
        }
        if (!string.IsNullOrWhiteSpace(customerMobilePhone))
        {
            var mpat = $"%{customerMobilePhone.Trim()}%";
            query = query.Where(c => c.CustomerMobilePhone != null && EF.Functions.Like(c.CustomerMobilePhone, mpat));
        }
        if (!string.IsNullOrWhiteSpace(contactEmail))
        {
            var epat = $"%{contactEmail.Trim()}%";
            query = query.Where(c => c.ContactEmail != null && EF.Functions.Like(c.ContactEmail, epat));
        }
        if (flagDealer is "1" or "0") query = query.Where(c => c.FlagDealer == flagDealer);
        if (flagSupplier is "1" or "0") query = query.Where(c => c.FlagSupplier == flagSupplier);
        if (flagShipper is "1" or "0") query = query.Where(c => c.FlagShipper == flagShipper);
        if (flagEndUser is "1" or "0") query = query.Where(c => c.FlagEndUser == flagEndUser);
        if (flagBank is "1" or "0") query = query.Where(c => c.FlagBank == flagBank);
        if (flagInsurrance is "1" or "0") query = query.Where(c => c.FlagInsurrance == flagInsurrance);
        if (flagActive is "1" or "0") query = query.Where(c => c.FlagActive == flagActive);

        var rows = await query.OrderBy(c => c.CustomerCode).AsNoTracking().ToListAsync();
        return Ok(rows.Select(ToCustomerDto));
    }

    [HttpGet("customers/{id:int}")]
    public async Task<IActionResult> CustomerById(int id)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == id);
        return c == null ? NotFound(new { errorCode = "Mst_Customer_NotFound", error = "Không tìm thấy khách hàng." }) : Ok(ToCustomerDto(c));
    }

    /// <summary>Port 1:1 Mst_CustomerController.Customer_Check (:1688-1815) — kiểm tra trùng SĐT di động / Email liên hệ / MST.</summary>
    [HttpPost("customers/check")]
    public async Task<IActionResult> CustomerCheck([FromBody] CustomerCheckReq r)
    {
        var mobile = r.CustomerMobilePhone?.Trim();
        var email = r.ContactEmail?.Trim();
        var mst = r.Mst?.Trim();
        if (string.IsNullOrEmpty(mobile) && string.IsNullOrEmpty(email) && string.IsNullOrEmpty(mst))
            return Ok(new { success = true, action = "0", customerCode = "", messages = "" });

        var query = db.Customers.AsQueryable();
        if (r.Id > 0) query = query.Where(x => x.Id != r.Id);
        if (!string.IsNullOrWhiteSpace(r.CustomerCodeSys))
            query = query.Where(x => x.CustomerCodeSys != r.CustomerCodeSys.Trim());

        var candidates = await query.AsNoTracking().Where(x =>
            (!string.IsNullOrEmpty(mobile) && x.CustomerMobilePhone == mobile) ||
            (!string.IsNullOrEmpty(email) && x.ContactEmail == email) ||
            (!string.IsNullOrEmpty(mst) && x.Mst == mst)).ToListAsync();

        if (candidates.Count == 0)
            return Ok(new { success = true, action = "0", customerCode = "", messages = "" });

        var hit = candidates[0];
        var msg = "";
        if (!string.IsNullOrEmpty(mobile) && hit.CustomerMobilePhone == mobile)
            msg = $"Khách hàng có số điện thoại '{mobile}' đã tồn tại. Bạn có muốn lấy thông tin KH hiện tại không?";
        else if (!string.IsNullOrEmpty(email) && hit.ContactEmail == email)
            msg = $"Khách hàng có email '{email}' đã tồn tại. Bạn có muốn lấy thông tin KH hiện tại không?";
        else if (!string.IsNullOrEmpty(mst) && hit.Mst == mst)
            msg = $"Khách hàng có MST '{mst}' đã tồn tại. Bạn có muốn lấy thông tin KH hiện tại không?";

        return Ok(new { success = true, action = "1", customerCode = hit.CustomerCode, id = hit.Id, messages = msg });
    }

    [HttpPost("customers")]
    public async Task<IActionResult> SaveCustomer([FromBody] CustomerReq r)
    {
        // Guard 1 & 2: Mã & tên khách hàng bắt buộc (Mst_Customer.js:113-114)
        if (string.IsNullOrWhiteSpace(r.CustomerCode))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidCustomerCode", error = "Mã khách hàng không được trống!" });
        if (string.IsNullOrWhiteSpace(r.CustomerName))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidCustomerName", error = "Tên khách hàng không được trống!" });

        // Guard 3: Loại khách hàng chỉ CANHAN hoặc TOCHUC (Mst_CustomerController.cs:805)
        var custType = string.IsNullOrWhiteSpace(r.CustomerType) ? "CANHAN" : r.CustomerType.Trim().ToUpperInvariant();
        if (!ValidCustomerTypes.Contains(custType))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidCustomerType", error = "Loại khách hàng chỉ có thể là 'CANHAN' (Cá nhân) hoặc 'TOCHUC' (Tổ chức)!" });

        // Guard 4: Validate định dạng Email (Mst_Customer.js:115-124, 155-164)
        if (!string.IsNullOrWhiteSpace(r.ContactEmail) && !EmailRx.IsMatch(r.ContactEmail.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidContactEmail", error = "Email liên hệ không hợp lệ!" });
        if (!string.IsNullOrWhiteSpace(r.InvoiceEmailSend) && !EmailRx.IsMatch(r.InvoiceEmailSend.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidInvoiceEmail", error = "Email nhận HĐ không hợp lệ!" });
        if (!string.IsNullOrWhiteSpace(r.CustomerEmail) && !EmailRx.IsMatch(r.CustomerEmail.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidCustomerEmail", error = "Email khách hàng không hợp lệ!" });

        // Guard 5: Validate định dạng Số điện thoại (Mst_Customer.js:125-154)
        if (!string.IsNullOrWhiteSpace(r.CustomerPhoneNo) && !PhoneRx.IsMatch(r.CustomerPhoneNo.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidPhoneNo", error = "Số điện thoại cố định không hợp lệ!" });
        if (!string.IsNullOrWhiteSpace(r.CustomerMobilePhone) && !PhoneRx.IsMatch(r.CustomerMobilePhone.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidMobilePhone", error = "Số điện thoại di động không hợp lệ!" });
        if (!string.IsNullOrWhiteSpace(r.ContactPhone) && !PhoneRx.IsMatch(r.ContactPhone.Trim()))
            return BadRequest(new { errorCode = "Mst_Customer_InvalidContactPhone", error = "Số điện thoại người liên hệ không hợp lệ!" });

        var code = r.CustomerCode.Trim();
        Customer entity;
        if (r.Id > 0)
        {
            var found = await db.Customers.FirstOrDefaultAsync(x => x.Id == r.Id);
            if (found == null)
                return NotFound(new { errorCode = "Mst_Customer_NotFound", error = "Không tìm thấy khách hàng để cập nhật." });
            var dup = await db.Customers.AnyAsync(x => x.Id != r.Id && x.CustomerCode == code);
            if (dup)
                return BadRequest(new { errorCode = "Mst_Customer_DuplicateCode", error = $"Mã khách hàng \"{code}\" đã tồn tại!" });
            entity = found;
        }
        else
        {
            var dup = await db.Customers.AnyAsync(x => x.CustomerCode == code);
            if (dup)
                return BadRequest(new { errorCode = "Mst_Customer_DuplicateCode", error = $"Mã khách hàng \"{code}\" đã tồn tại!" });
            entity = new Customer
            {
                CustomerCodeSys = string.IsNullOrWhiteSpace(r.CustomerCodeSys)
                    ? $"CTMSYS{DateTime.UtcNow:yyyyMMddHHmmssfff}"
                    : r.CustomerCodeSys.Trim(),
                CreatedAt = DateTime.UtcNow
            };
            db.Customers.Add(entity);
        }

        ApplyCustomer(entity, r, code, custType, r.Id > 0);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, customer = ToCustomerDto(entity) });
    }

    [HttpPut("customers/{id:int}")]
    public Task<IActionResult> UpdateCustomer(int id, [FromBody] CustomerReq r)
    {
        r.Id = id;
        return SaveCustomer(r);
    }

    [HttpDelete("customers/{id:int}")]
    public async Task<IActionResult> DeleteCustomer(int id)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound(new { errorCode = "Mst_Customer_NotFound", error = "Không tìm thấy khách hàng." });
        if (c.DTimeUsed != null)
            return BadRequest(new
            {
                errorCode = "Mst_Customer_Delete_InvalidDtimeUsedNotNull",
                error = $"Khách hàng \"{c.CustomerCode}\" đã phát sinh giao dịch (DTimeUsed) không thể xóa!"
            });
        if (await OrderOfCustomerAsync([c.CustomerCode]) is { } po)
            return BadRequest(new { errorCode = "Mst_Customer_Delete_UsedInOrder", error = $"Khách hàng \"{c.CustomerCode}\" đang có đơn {po}, không thể xóa." });
        db.Customers.Remove(c);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    [HttpPost("customers/delete")]
    public async Task<IActionResult> DeleteCustomers([FromBody] IdListReq r)
    {
        if (r.Ids == null || r.Ids.Count == 0) return BadRequest(new { error = "Chưa chọn khách hàng cần xóa!" });
        var rows = await db.Customers.Where(c => r.Ids.Contains(c.Id)).ToListAsync();
        var used = rows.FirstOrDefault(c => c.DTimeUsed != null);
        if (used != null)
            return BadRequest(new
            {
                errorCode = "Mst_Customer_Delete_InvalidDtimeUsedNotNull",
                error = $"Khách hàng \"{used.CustomerCode}\" đã phát sinh giao dịch (DTimeUsed) không thể xóa!"
            });
        if (await OrderOfCustomerAsync(rows.Select(c => c.CustomerCode).ToList()) is { } po)
            return BadRequest(new { errorCode = "Mst_Customer_Delete_UsedInOrder", error = $"Có khách hàng đang có đơn {po}, không thể xóa." });
        db.Customers.RemoveRange(rows);
        await db.SaveChangesAsync();
        return Ok(new { deleted = rows.Count });
    }

    private Task<string?> OrderOfCustomerAsync(List<string> codes) =>
        db.OrderPos.Where(o => codes.Contains(o.CustomerCode!) || codes.Contains(o.DealerCode!)).Select(o => o.OrderPoNo).FirstOrDefaultAsync();

    private static IEnumerable<Customer> ApplyRemainingCustomerFilters(
        IEnumerable<Customer> rows,
        string? customerSourceCode, string? customerMobilePhone, string? contactEmail,
        string? flagDealer, string? flagSupplier, string? flagShipper,
        string? flagEndUser, string? flagBank, string? flagInsurrance, string? flagActive)
    {
        if (!string.IsNullOrWhiteSpace(customerSourceCode))
        {
            var srcs = customerSourceCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            rows = rows.Where(c => c.CustomerSourceCode != null && srcs.Contains(c.CustomerSourceCode, StringComparer.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(customerMobilePhone))
            rows = rows.Where(c => c.CustomerMobilePhone != null && c.CustomerMobilePhone.Contains(customerMobilePhone.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(contactEmail))
            rows = rows.Where(c => c.ContactEmail != null && c.ContactEmail.Contains(contactEmail.Trim(), StringComparison.OrdinalIgnoreCase));
        if (flagDealer is "1" or "0") rows = rows.Where(c => c.FlagDealer == flagDealer);
        if (flagSupplier is "1" or "0") rows = rows.Where(c => c.FlagSupplier == flagSupplier);
        if (flagShipper is "1" or "0") rows = rows.Where(c => c.FlagShipper == flagShipper);
        if (flagEndUser is "1" or "0") rows = rows.Where(c => c.FlagEndUser == flagEndUser);
        if (flagBank is "1" or "0") rows = rows.Where(c => c.FlagBank == flagBank);
        if (flagInsurrance is "1" or "0") rows = rows.Where(c => c.FlagInsurrance == flagInsurrance);
        if (flagActive is "1" or "0") rows = rows.Where(c => c.FlagActive == flagActive);
        return rows;
    }

    private static void ApplyCustomer(Customer c, CustomerReq r, string code, string custType, bool isUpdate = false)
    {
        var oldCustomerName = c.CustomerName;
        var oldContactName = c.ContactName;
        var oldCustomerAddress = c.CustomerAddress;
        var oldContactEmail = c.ContactEmail;

        c.CustomerCode = code;
        if (!string.IsNullOrWhiteSpace(r.CustomerCodeSys)) c.CustomerCodeSys = r.CustomerCodeSys.Trim();
        if (!isUpdate || r.CustomerType != null) c.CustomerType = custType;
        if (!isUpdate || r.CustomerGrpCode != null) c.CustomerGrpCode = r.CustomerGrpCode;
        if (!isUpdate || r.CustomerGrpName != null) c.CustomerGrpName = r.CustomerGrpName;
        if (!isUpdate || r.CustomerSourceCode != null) c.CustomerSourceCode = r.CustomerSourceCode;
        if (!isUpdate || r.CustomerSourceName != null) c.CustomerSourceName = r.CustomerSourceName;
        c.CustomerName = r.CustomerName.Trim();
        if (!isUpdate || r.CustomerNameEn != null) c.CustomerNameEn = string.IsNullOrWhiteSpace(r.CustomerNameEn) ? c.CustomerName : r.CustomerNameEn.Trim();
        if (!isUpdate || r.CustomerGender != null) c.CustomerGender = string.IsNullOrWhiteSpace(r.CustomerGender) ? "MALE" : r.CustomerGender.Trim();
        if (!isUpdate || r.NetworkNntFullName != null) c.NetworkNntFullName = r.NetworkNntFullName;
        if (!isUpdate || r.CustomerPhoneNo != null) c.CustomerPhoneNo = r.CustomerPhoneNo?.Trim();
        if (!isUpdate || r.CustomerMobilePhone != null) c.CustomerMobilePhone = r.CustomerMobilePhone?.Trim();
        if (!isUpdate || r.CustomerEmail != null) c.CustomerEmail = r.CustomerEmail?.Trim();
        if (!isUpdate || r.CustomerAddress != null) c.CustomerAddress = r.CustomerAddress?.Trim();
        if (!isUpdate || r.ProvinceCode != null) c.ProvinceCode = r.ProvinceCode;
        if (!isUpdate || r.ProvinceName != null) c.ProvinceName = r.ProvinceName;
        if (!isUpdate || r.DistrictCode != null) c.DistrictCode = r.DistrictCode;
        if (!isUpdate || r.DistrictName != null) c.DistrictName = r.DistrictName;
        if (!isUpdate || r.WardCode != null) c.WardCode = r.WardCode;
        if (!isUpdate || r.WardName != null) c.WardName = r.WardName;
        if (!isUpdate || r.AreaCode != null) c.AreaCode = r.AreaCode;
        if (!isUpdate || r.AreaName != null) c.AreaName = r.AreaName;
        if (!isUpdate || r.CustomerAvatarName != null) c.CustomerAvatarName = r.CustomerAvatarName;
        if (!isUpdate || r.CustomerAvatarPath != null) c.CustomerAvatarPath = r.CustomerAvatarPath;
        if (r.CustomerAvatarSpec != null) c.CustomerAvatarSpec = r.CustomerAvatarSpec;
        if (!isUpdate || r.FlagCustomerAvatarPath != null) c.FlagCustomerAvatarPath = r.FlagCustomerAvatarPath == "1" ? "1" : "0";
        if (!isUpdate || r.CustomerDateOfBirth != null) c.CustomerDateOfBirth = r.CustomerDateOfBirth;
        if (!isUpdate || r.GovIdType != null) c.GovIdType = r.GovIdType;
        if (!isUpdate || r.GovIdTypeName != null) c.GovIdTypeName = r.GovIdTypeName;
        if (!isUpdate || r.GovIdCardNo != null) c.GovIdCardNo = r.GovIdCardNo?.Trim();
        if (!isUpdate || r.GovIdCardDate != null) c.GovIdCardDate = r.GovIdCardDate;
        if (!isUpdate || r.GovIdCardPlace != null) c.GovIdCardPlace = r.GovIdCardPlace;
        if (!isUpdate || r.TaxCode != null) c.TaxCode = r.TaxCode?.Trim();
        if (!isUpdate || r.BankCode != null || r.BankName != null) c.BankCode = string.IsNullOrWhiteSpace(r.BankCode) ? (r.BankName ?? c.BankCode) : r.BankCode;
        if (!isUpdate || r.BankName != null) c.BankName = r.BankName;
        if (!isUpdate || r.BankAccountNo != null) c.BankAccountNo = r.BankAccountNo?.Trim();
        if (!isUpdate || r.RepresentName != null) c.RepresentName = r.RepresentName;
        if (!isUpdate || r.RepresentPosition != null) c.RepresentPosition = r.RepresentPosition;
        if (!isUpdate || r.UserCodeOwner != null) c.UserCodeOwner = r.UserCodeOwner;
        if (!isUpdate || r.ContactName != null) c.ContactName = r.ContactName;
        if (!isUpdate || r.ContactPhone != null) c.ContactPhone = r.ContactPhone?.Trim();
        if (!isUpdate || r.ContactEmail != null) c.ContactEmail = r.ContactEmail?.Trim();
        if (!isUpdate || r.Fax != null) c.Fax = r.Fax?.Trim();
        if (!isUpdate || r.Facebook != null) c.Facebook = r.Facebook?.Trim();
        if (!isUpdate || r.InvoiceCustomerName != null) c.InvoiceCustomerName = r.InvoiceCustomerName?.Trim();
        else if (string.Equals(c.InvoiceCustomerName, oldContactName, StringComparison.Ordinal)) c.InvoiceCustomerName = null;
        if (!isUpdate || r.InvoiceOrgName != null) c.InvoiceOrgName = r.InvoiceOrgName?.Trim();
        else if (string.Equals(c.InvoiceOrgName, oldCustomerName, StringComparison.Ordinal)) c.InvoiceOrgName = null;
        if (!isUpdate || r.InvoiceCustomerAddress != null) c.InvoiceCustomerAddress = r.InvoiceCustomerAddress?.Trim();
        else if (string.Equals(c.InvoiceCustomerAddress, oldCustomerAddress, StringComparison.Ordinal)) c.InvoiceCustomerAddress = null;
        if (!isUpdate || r.InvoiceEmailSend != null) c.InvoiceEmailSend = r.InvoiceEmailSend?.Trim();
        else if (string.Equals(c.InvoiceEmailSend, oldContactEmail, StringComparison.Ordinal)) c.InvoiceEmailSend = null;
        // Audit #1: chuẩn auto-fill hóa đơn theo Mst_Customer.js:171-193
        ProductCenterBiz.ApplyInvoiceAutoFill(c);
        if (!isUpdate || r.Mst != null || r.TaxCode != null) c.Mst = string.IsNullOrWhiteSpace(r.Mst) ? (r.TaxCode?.Trim() ?? c.Mst) : r.Mst.Trim();
        if (!isUpdate || r.FlagDealer != null) c.FlagDealer = r.FlagDealer == "1" ? "1" : "0";
        if (!isUpdate || r.FlagSupplier != null) c.FlagSupplier = r.FlagSupplier == "1" ? "1" : "0";
        if (!isUpdate || r.FlagShipper != null) c.FlagShipper = r.FlagShipper == "1" ? "1" : "0";
        if (!isUpdate || r.FlagEndUser != null) c.FlagEndUser = r.FlagEndUser == "0" ? "0" : "1";
        if (!isUpdate || r.FlagBank != null) c.FlagBank = r.FlagBank == "1" ? "1" : "0";
        if (!isUpdate || r.FlagInsurrance != null) c.FlagInsurrance = r.FlagInsurrance == "1" ? "1" : "0";
        if (!isUpdate || r.FlagActive != null) c.FlagActive = r.FlagActive == "0" ? "0" : "1";
        // Audit #2: bảo toàn ListOfCustDynamicFieldValue khi client không gửi trường này
        if (r.ListOfCustDynamicFieldValue != null) c.ListOfCustDynamicFieldValue = r.ListOfCustDynamicFieldValue;
        if (!isUpdate || r.Remark != null) c.Remark = r.Remark;
        if (!isUpdate || r.Gln != null) c.Gln = r.Gln;
        if (!isUpdate || r.Coordinates != null) c.Coordinates = r.Coordinates;
        if (r.DTimeUsed.HasValue) c.DTimeUsed = r.DTimeUsed;
        if (!string.IsNullOrWhiteSpace(r.CreateBy) && string.IsNullOrWhiteSpace(c.CreateBy)) c.CreateBy = r.CreateBy;
        if (!string.IsNullOrWhiteSpace(r.LuBy)) c.LuBy = r.LuBy;
        if (r.OrgIdCtmInvoice != null) c.OrgIdCtmInvoice = r.OrgIdCtmInvoice;
        if (r.CtmCodeSysInvoice != null) c.CtmCodeSysInvoice = r.CtmCodeSysInvoice;
        c.UpdatedAt = DateTime.UtcNow;
    }

    // ==================== Projection DTOs ====================

    private static object ToListDto(Product p) => new
    {
        p.Id,
        p.Code,
        p.ProductCodeUser,
        p.ProductType,
        p.ProductLevelSys,
        p.ProductCodeBase,
        p.ProductCodeRoot,
        p.Name,
        p.ProductNameEn,
        p.GroupId,
        group = p.Group?.Name,
        productGrpCode = p.Group?.Code,
        p.BrandCode,
        p.BrandName,
        p.Uom,
        p.ValConvert,
        p.Barcode,
        p.VatRateCode,
        p.CostPrice,
        p.SalePrice,
        p.FlagSell,
        p.FlagBuy,
        p.QtyMinSt,
        p.QtyEffSt,
        p.QtyMaxSt,
        p.FlagSerial,
        p.FlagLot,
        p.FlagFg,
        p.ProductOrigin,
        p.ProductStd,
        p.ProductExpiry,
        p.ProductQuyCach,
        p.Gtin,
        p.SsccType,
        p.ImageUrl,
        p.ProductImagePathList,
        p.ProductFilePathList,
        p.ProductDrawing,
        p.ProductMnfUrl,
        countPrdBase = p.Units.Count + 1,
        unitsCount = p.Units.Count,
        variantsCount = p.Variants.Count,
        bomCount = p.Bom.Count,
        p.WeightGram,
        p.LengthCm,
        p.WidthCm,
        p.HeightCm,
        p.ApprovalStatus,
        p.SubmittedBy,
        p.SubmittedAtUtc,
        p.ReviewedBy,
        p.ReviewedAtUtc,
        p.ApprovalNote,
        completenessScore = ProductCenterBiz.ComputeProductCompleteness(p).Score,
        flagActive = p.Status == ProductStatus.Active ? "1" : "0",
        status = (int)p.Status,
        statusText = p.Status == ProductStatus.Active ? "Đang kinh doanh" : "Ngừng kinh doanh",
        p.UpdatedAt
    };

    private static object ToDetailDto(Product p) => new
    {
        p.Id,
        p.Code,
        p.ProductCodeUser,
        p.ProductType,
        p.ProductLevelSys,
        p.ProductCodeBase,
        p.ProductCodeRoot,
        p.ProductCodeNetwork,
        p.ProductDelType,
        p.Name,
        p.ProductNameEn,
        p.GroupId,
        group = p.Group?.Name,
        productGrpCode = p.Group?.Code,
        p.BrandCode,
        p.BrandName,
        p.Uom,
        p.ValConvert,
        p.Barcode,
        p.VatRateCode,
        p.Gtin,
        p.SsccType,
        p.CostPrice,
        p.SalePrice,
        p.FlagSell,
        p.FlagBuy,
        p.QtyMinSt,
        p.QtyEffSt,
        p.QtyMaxSt,
        p.FlagSerial,
        p.FlagLot,
        p.FlagFg,
        p.ProductStd,
        p.ProductExpiry,
        p.ProductQuyCach,
        p.ProductMnfUrl,
        p.ProductIntro,
        p.ProductUserGuide,
        p.ProductDrawing,
        p.ProductOrigin,
        p.ImageUrl,
        p.ProductImagePathList,
        p.ProductFilePathList,
        p.ListOfPrdDynamicFieldValue,
        p.Description,
        remark = p.Description,
        flagActive = p.Status == ProductStatus.Active ? "1" : "0",
        status = (int)p.Status,
        p.ApprovalStatus,
        p.SubmittedBy,
        p.SubmittedAtUtc,
        p.ReviewedBy,
        p.ReviewedAtUtc,
        p.ApprovalNote,
        p.WeightGram,
        p.LengthCm,
        p.WidthCm,
        p.HeightCm,
        completeness = ProductCenterBiz.ComputeProductCompleteness(p),
        p.DTimeUsed,
        p.CustomField1,
        p.CustomField2,
        p.CustomField3,
        p.CustomField4,
        p.CustomField5,
        p.CodeGuid,
        p.CreateBy,
        p.CreateDTimeUtc,
        p.LuBy,
        p.UpdatedAt,
        attributes = p.Attributes.Select(a => new { a.Name, a.Value }),
        bom = p.Bom.Select(b => new
        {
            b.Id,
            b.ComponentCode,
            componentCodeUser = b.ComponentCodeUser ?? b.ComponentCode,
            b.ComponentName,
            b.Quantity,
            b.ScrapPct,
            b.Uom,
            b.UpBuy,
            b.UpSell,
            amountBuy = Math.Round(b.Quantity * (1m + b.ScrapPct / 100m) * b.UpBuy, 2, MidpointRounding.AwayFromZero),
            amountSell = Math.Round(b.Quantity * b.UpSell, 2, MidpointRounding.AwayFromZero),
            b.ProductCodeParent,
            b.OrgIdParent,
            b.FlagActive,
            b.LogLUDTimeUtc,
            b.LogLUBy
        }),
        units = p.Units.Select(u => new { u.Id, u.UnitCode, u.ValConvert, u.UpBuy, u.UpSell, u.FlagSell, u.FlagBuy, u.ProductLevelSys }),
        variants = p.Variants.OrderBy(v => v.SkuCode).Select(ToVariantDto)
    };

    private static object ToVariantDto(ProductVariant v) => new
    {
        v.Id,
        v.ProductId,
        v.SkuCode,
        v.Color,
        v.Size,
        v.SpecLabel,
        v.CostPrice,
        v.SalePrice,
        v.StockQty,
        v.Barcode,
        v.FlagActive,
        v.CreatedAtUtc
    };

    private static object ToCustomerDto(Customer c) => new
    {
        c.Id,
        c.CustomerCodeSys,
        c.CustomerCode,
        c.CustomerType,
        customerTypeName = c.CustomerType == "TOCHUC" ? "Tổ chức" : "Cá nhân",
        c.CustomerGrpCode,
        c.CustomerGrpName,
        c.CustomerSourceCode,
        c.CustomerSourceName,
        c.CustomerName,
        c.CustomerNameEn,
        c.CustomerGender,
        c.NetworkNntFullName,
        c.CustomerPhoneNo,
        c.CustomerMobilePhone,
        c.CustomerEmail,
        c.CustomerAddress,
        c.ProvinceCode,
        c.ProvinceName,
        c.DistrictCode,
        c.DistrictName,
        c.WardCode,
        c.WardName,
        c.AreaCode,
        c.AreaName,
        c.CustomerAvatarName,
        c.CustomerAvatarPath,
        c.CustomerAvatarSpec,
        c.FlagCustomerAvatarPath,
        c.CustomerDateOfBirth,
        c.GovIdType,
        c.GovIdTypeName,
        c.GovIdCardNo,
        c.GovIdCardDate,
        c.GovIdCardPlace,
        c.TaxCode,
        c.BankCode,
        c.BankName,
        c.BankAccountNo,
        c.RepresentName,
        c.RepresentPosition,
        c.UserCodeOwner,
        c.ContactName,
        c.ContactPhone,
        c.ContactEmail,
        c.Fax,
        c.Facebook,
        c.InvoiceCustomerName,
        c.InvoiceOrgName,
        c.InvoiceCustomerAddress,
        c.InvoiceEmailSend,
        c.Mst,
        c.FlagDealer,
        c.FlagSupplier,
        c.FlagShipper,
        c.FlagEndUser,
        c.FlagBank,
        c.FlagInsurrance,
        c.FlagActive,
        c.ListOfCustDynamicFieldValue,
        c.Remark,
        c.Gln,
        c.Coordinates,
        c.DTimeUsed,
        c.CreateBy,
        c.LuBy,
        c.OrgIdCtmInvoice,
        c.CtmCodeSysInvoice,
        c.CreatedAt,
        c.UpdatedAt
    };
}

public record DashDto(int Products, int Active, int Groups, int WithBom, List<ByGroupDto> ByGroup);
public record ByGroupDto(string Group, int Count);

public class IdListReq { public List<int> Ids { get; set; } = []; }
public class GroupReq { public string Name { get; set; } = ""; public string? Code { get; set; } }
public class AttrReq { public string Name { get; set; } = ""; public string? Value { get; set; } }
public class BomReq
{
    public string? ComponentCode { get; set; }
    public string? ComponentCodeUser { get; set; }
    public string ComponentName { get; set; } = "";
    public decimal Quantity { get; set; } = 1;
    public decimal ScrapPct { get; set; }
    public string? Uom { get; set; }
    public decimal? UpBuy { get; set; }
    public decimal? UpSell { get; set; }
    public string? OrgIdParent { get; set; }
}
public class ProductUnitReq
{
    public string UnitCode { get; set; } = "";
    public decimal ValConvert { get; set; } = 1;
    public decimal UpBuy { get; set; }
    public decimal UpSell { get; set; }
    public string? FlagSell { get; set; }
    public string? FlagBuy { get; set; }
    public string? ProductLevelSys { get; set; }
}

public class CustomerCheckReq
{
    public int Id { get; set; }
    public string? CustomerCodeSys { get; set; }
    public string? CustomerMobilePhone { get; set; }
    public string? ContactEmail { get; set; }
    public string? Mst { get; set; }
}

public class ProductReq
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string? ProductCodeUser { get; set; }
    public string? ProductType { get; set; }
    public string? ProductLevelSys { get; set; }
    public string? ProductCodeBase { get; set; }
    public string? ProductCodeRoot { get; set; }
    public string? ProductCodeNetwork { get; set; }
    public string? ProductDelType { get; set; }
    public string Name { get; set; } = "";
    public string? ProductNameEn { get; set; }
    public int? GroupId { get; set; }
    public string? ProductGrpCode { get; set; }
    public string? BrandCode { get; set; }
    public string? BrandName { get; set; }
    public string? Uom { get; set; }
    public decimal ValConvert { get; set; } = 1;
    public string? Barcode { get; set; }
    public string? VatRateCode { get; set; }
    public string? Gtin { get; set; }
    public string? SsccType { get; set; }
    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    public string? FlagSell { get; set; }
    public string? FlagBuy { get; set; }
    public decimal QtyMinSt { get; set; }
    public decimal QtyEffSt { get; set; }
    public decimal QtyMaxSt { get; set; }
    public string? FlagSerial { get; set; }
    public string? FlagLot { get; set; }
    public string? FlagFg { get; set; }
    public string? ProductStd { get; set; }
    public string? ProductExpiry { get; set; }
    public string? ProductQuyCach { get; set; }
    public string? ProductMnfUrl { get; set; }
    public string? ProductIntro { get; set; }
    public string? ProductUserGuide { get; set; }
    public string? ProductDrawing { get; set; }
    public string? ProductOrigin { get; set; }
    public string? ImageUrl { get; set; }
    public string? ProductImagePathList { get; set; }
    public string? ProductFilePathList { get; set; }
    public string? ListOfPrdDynamicFieldValue { get; set; }
    public string? Description { get; set; }
    public string? Remark { get; set; }
    public string? FlagActive { get; set; }
    public int Status { get; set; }
    public string? ApprovalStatus { get; set; }
    public decimal WeightGram { get; set; }
    public decimal LengthCm { get; set; }
    public decimal WidthCm { get; set; }
    public decimal HeightCm { get; set; }
    public DateTime? DTimeUsed { get; set; }
    public string? CustomField1 { get; set; }
    public string? CustomField2 { get; set; }
    public string? CustomField3 { get; set; }
    public string? CustomField4 { get; set; }
    public string? CustomField5 { get; set; }
    public string? CodeGuid { get; set; }
    public string? CreateBy { get; set; }
    public string? LuBy { get; set; }
    public List<AttrReq>? Attributes { get; set; }
    public List<BomReq>? Bom { get; set; }
    public List<ProductUnitReq>? Units { get; set; }
}

public class CustomerReq
{
    public int Id { get; set; }
    public string? CustomerCodeSys { get; set; }
    public string CustomerCode { get; set; } = "";
    public string? CustomerType { get; set; }
    public string? CustomerGrpCode { get; set; }
    public string? CustomerGrpName { get; set; }
    public string? CustomerSourceCode { get; set; }
    public string? CustomerSourceName { get; set; }
    public string CustomerName { get; set; } = "";
    public string? CustomerNameEn { get; set; }
    public string? CustomerGender { get; set; }
    public string? NetworkNntFullName { get; set; }
    public string? CustomerPhoneNo { get; set; }
    public string? CustomerMobilePhone { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerAddress { get; set; }
    public string? ProvinceCode { get; set; }
    public string? ProvinceName { get; set; }
    public string? DistrictCode { get; set; }
    public string? DistrictName { get; set; }
    public string? WardCode { get; set; }
    public string? WardName { get; set; }
    public string? AreaCode { get; set; }
    public string? AreaName { get; set; }
    public string? CustomerAvatarName { get; set; }
    public string? CustomerAvatarPath { get; set; }
    public string? CustomerAvatarSpec { get; set; }
    public string? FlagCustomerAvatarPath { get; set; }
    public string? CustomerDateOfBirth { get; set; }
    public string? GovIdType { get; set; }
    public string? GovIdTypeName { get; set; }
    public string? GovIdCardNo { get; set; }
    public string? GovIdCardDate { get; set; }
    public string? GovIdCardPlace { get; set; }
    public string? TaxCode { get; set; }
    public string? BankCode { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNo { get; set; }
    public string? RepresentName { get; set; }
    public string? RepresentPosition { get; set; }
    public string? UserCodeOwner { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? ContactEmail { get; set; }
    public string? Fax { get; set; }
    public string? Facebook { get; set; }
    public string? InvoiceCustomerName { get; set; }
    public string? InvoiceOrgName { get; set; }
    public string? InvoiceCustomerAddress { get; set; }
    public string? InvoiceEmailSend { get; set; }
    public string? Mst { get; set; }
    public string? FlagDealer { get; set; }
    public string? FlagSupplier { get; set; }
    public string? FlagShipper { get; set; }
    public string? FlagEndUser { get; set; }
    public string? FlagBank { get; set; }
    public string? FlagInsurrance { get; set; }
    public string? FlagActive { get; set; }
    public string? ListOfCustDynamicFieldValue { get; set; }
    public string? Remark { get; set; }
    public string? Gln { get; set; }
    public string? Coordinates { get; set; }
    public DateTime? DTimeUsed { get; set; }
    public string? CreateBy { get; set; }
    public string? LuBy { get; set; }
    public string? OrgIdCtmInvoice { get; set; }
    public string? CtmCodeSysInvoice { get; set; }
}

public class ProductWorkflowReq
{
    public string TargetStatus { get; set; } = "";
    public string? Actor { get; set; }
    public string? Note { get; set; }
}

public class GenerateVariantMatrixReq
{
    public List<string>? Colors { get; set; }
    public List<string>? Sizes { get; set; }
    public decimal? BaseCostPrice { get; set; }
    public decimal? BaseSalePrice { get; set; }
    public int DefaultStockQty { get; set; } = 20;
}

public class VariantUpdateReq
{
    public decimal? CostPrice { get; set; }
    public decimal? SalePrice { get; set; }
    public int? StockQty { get; set; }
    public string? Barcode { get; set; }
    public string? FlagActive { get; set; }
}
