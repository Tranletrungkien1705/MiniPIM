using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// API JSON Wave 2 cho cụm 5 màn hình ProductCenter:
/// - Mst_Area (LoadMst_Area.cshtml &amp; Modals.cshtml)
/// - Mst_CustomerGroup / Mst_CustomerSource / Customer_DynamicField (Modals.cshtml &amp; AdditionalInformation.cshtml)
/// - Ord_Ord_OrderPO (BindDataOrd_Ord_OrderPO.cshtml)
/// Đủ 4 tầng: lưu/trả đủ cột (§12), guard mã lỗi từ ProductCenter.Biz/Customer.cs, lọc EF.Functions.Like (#18/#31).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiV1Wave2Controller(AppDbContext db) : ControllerBase
{
    // ==================== Mst_Area (LoadMst_Area.cshtml & Modals.cshtml) ====================

    [HttpGet("areas")]
    public async Task<IActionResult> ListAreas([FromQuery] string? q, [FromQuery] string? parentCode, [FromQuery] string? flagActive)
    {
        var query = db.MstAreas.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(a => a.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(parentCode))
            query = query.Where(a => a.AreaCodeParent == parentCode.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(a =>
                EF.Functions.Like(a.AreaCode, pat) ||
                EF.Functions.Like(a.AreaName, pat) ||
                (a.AreaDesc != null && EF.Functions.Like(a.AreaDesc, pat)));
        }
        var rows = await query.AsNoTracking().ToListAsync();
        var flat = ProductCenterBiz.BuildFlatAreaTree(rows);
        return Ok(flat.Select(ToAreaDto));
    }

    [HttpGet("areas/{code}")]
    public async Task<IActionResult> GetArea(string code)
    {
        var a = await db.MstAreas.FirstOrDefaultAsync(x => x.AreaCode == code);
        if (a == null)
            return NotFound(new { errorCode = "Mst_Area_CheckDB_AreaNotFound", error = $"Không tìm thấy khu vực \"{code}\"." });
        return Ok(ToAreaDto(new MstAreaNode { Area = a, HLevel = Math.Max(0, a.AreaLevel - 1) }));
    }

    [HttpPost("areas")]
    public async Task<IActionResult> CreateArea([FromBody] AreaReq r)
    {
        // Guard 1: Tên khu vực bắt buộc (Customer.cs:6804 Mst_Area_Create_InvalidAreaName, Mst_Customer.js:398)
        if (string.IsNullOrWhiteSpace(r.AreaName))
            return BadRequest(new { errorCode = "Mst_Area_Create_InvalidAreaName", error = "Tên khu vực không được trống!" });

        var areaName = r.AreaName.Trim();
        var code = string.IsNullOrWhiteSpace(r.AreaCode)
            ? $"AREA_{ProductCenterBiz.GenCodeFromTitle(areaName, "AR")}"
            : r.AreaCode.Trim().ToUpperInvariant();

        // Guard 2: Trùng mã khu vực (Customer.cs:5242 Mst_Area_CheckDB_AreaExist)
        if (await db.MstAreas.AnyAsync(x => x.AreaCode == code))
            return BadRequest(new { errorCode = "Mst_Area_CheckDB_AreaExist", error = $"Mã khu vực \"{code}\" đã tồn tại!" });

        var parentCode = string.IsNullOrWhiteSpace(r.AreaCodeParent) || r.AreaCodeParent.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? ""
            : r.AreaCodeParent.Trim();
        int level = 1;
        string buPattern = code;
        if (!string.IsNullOrEmpty(parentCode))
        {
            var parent = await db.MstAreas.FirstOrDefaultAsync(x => x.AreaCode == parentCode && x.FlagActive == "1");
            if (parent == null)
                return BadRequest(new { errorCode = "Mst_Area_CheckDB_AreaNotFound", error = $"Khu vực cha \"{parentCode}\" không tồn tại hoặc đã ngừng hoạt động!" });
            level = parent.AreaLevel + 1;
            buPattern = string.IsNullOrWhiteSpace(parent.AreaBUPattern) ? $"{parent.AreaCode}/{code}" : $"{parent.AreaBUPattern}/{code}";
        }

        var entity = new MstArea
        {
            AreaCode = code,
            AreaCodeUser = string.IsNullOrWhiteSpace(r.AreaCodeUser) ? code : r.AreaCodeUser.Trim(),
            AreaCodeParent = parentCode,
            AreaBUCode = string.IsNullOrWhiteSpace(r.AreaBUCode) ? code : r.AreaBUCode.Trim(),
            AreaBUPattern = buPattern,
            AreaLevel = level,
            AreaName = areaName,
            AreaDesc = r.AreaDesc?.Trim(),
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.MstAreas.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, area = ToAreaDto(new MstAreaNode { Area = entity, HLevel = Math.Max(0, entity.AreaLevel - 1) }), message = "Tạo mới khu vực thành công!" });
    }

    [HttpPut("areas/{code}")]
    public async Task<IActionResult> UpdateArea(string code, [FromBody] AreaReq r)
    {
        var entity = await db.MstAreas.FirstOrDefaultAsync(x => x.AreaCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Area_CheckDB_AreaNotFound", error = $"Không tìm thấy khu vực \"{code}\"." });
        if (string.IsNullOrWhiteSpace(r.AreaName))
            return BadRequest(new { errorCode = "Mst_Area_UpdateX_InvalidAreaName", error = "Tên khu vực không được trống!" });

        var parentCode = string.IsNullOrWhiteSpace(r.AreaCodeParent) || r.AreaCodeParent.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase)
            ? ""
            : r.AreaCodeParent.Trim();
        if (parentCode.Equals(entity.AreaCode, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { errorCode = "Mst_Area_InvalidParent", error = "Khu vực cha không được trùng chính khu vực hiện tại!" });

        if (!string.IsNullOrEmpty(parentCode))
        {
            var parent = await db.MstAreas.FirstOrDefaultAsync(x => x.AreaCode == parentCode && x.FlagActive == "1");
            if (parent == null)
                return BadRequest(new { errorCode = "Mst_Area_CheckDB_AreaNotFound", error = $"Khu vực cha \"{parentCode}\" không tồn tại hoặc không hoạt động!" });
            entity.AreaCodeParent = parentCode;
            entity.AreaLevel = parent.AreaLevel + 1;
            entity.AreaBUPattern = string.IsNullOrWhiteSpace(parent.AreaBUPattern) ? $"{parent.AreaCode}/{entity.AreaCode}" : $"{parent.AreaBUPattern}/{entity.AreaCode}";
        }
        else
        {
            entity.AreaCodeParent = "";
            entity.AreaLevel = 1;
            entity.AreaBUPattern = entity.AreaCode;
        }

        entity.AreaName = r.AreaName.Trim();
        if (r.AreaCodeUser != null) entity.AreaCodeUser = r.AreaCodeUser.Trim();
        if (r.AreaDesc != null) entity.AreaDesc = r.AreaDesc.Trim();
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";

        // Cập nhật đệ quy AreaLevel & AreaBUPattern cho toàn bộ nút con khi đổi cha
        var allAreas = await db.MstAreas.ToListAsync();
        var byParent = allAreas
            .Where(a => !string.IsNullOrWhiteSpace(a.AreaCodeParent))
            .GroupBy(a => a.AreaCodeParent!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        void CascadeChildren(MstArea node, HashSet<string> visited)
        {
            if (!byParent.TryGetValue(node.AreaCode, out var kids)) return;
            foreach (var child in kids)
            {
                if (!visited.Add(child.AreaCode)) continue;
                child.AreaLevel = node.AreaLevel + 1;
                child.AreaBUPattern = string.IsNullOrWhiteSpace(node.AreaBUPattern)
                    ? $"{node.AreaCode}/{child.AreaCode}"
                    : $"{node.AreaBUPattern}/{child.AreaCode}";
                CascadeChildren(child, visited);
            }
        }
        CascadeChildren(entity, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { entity.AreaCode });

        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, area = ToAreaDto(new MstAreaNode { Area = entity, HLevel = Math.Max(0, entity.AreaLevel - 1) }) });
    }

    [HttpDelete("areas/{code}")]
    public async Task<IActionResult> DeleteArea(string code)
    {
        var entity = await db.MstAreas.FirstOrDefaultAsync(x => x.AreaCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_Area_CheckDB_AreaNotFound", error = $"Không tìm thấy khu vực \"{code}\"." });

        // Guard Customer.cs:7052 Mst_Area_Check_CustomerUsedArea
        if (await db.Customers.AnyAsync(c => c.AreaCode == entity.AreaCode))
            return BadRequest(new { errorCode = "Mst_Area_Check_CustomerUsedArea", error = $"Khu vực \"{entity.AreaCode}\" đang được khách hàng sử dụng, không thể xóa!" });

        // Guard không xóa cha đang có khu vực con
        if (await db.MstAreas.AnyAsync(a => a.AreaCodeParent == entity.AreaCode))
            return BadRequest(new { errorCode = "Mst_Area_HasChildren", error = $"Khu vực \"{entity.AreaCode}\" còn khu vực con, không thể xóa!" });

        db.MstAreas.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Mst_CustomerGroup (Modals.cshtml:#ShowPopupAddCustomerGroup) ====================

    [HttpGet("customer-groups")]
    public async Task<IActionResult> ListCustomerGroups([FromQuery] string? q, [FromQuery] string? flagActive)
    {
        var query = db.CustomerGroups.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(g => g.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(g =>
                EF.Functions.Like(g.CustomerGrpCode, pat) ||
                EF.Functions.Like(g.CustomerGrpName, pat) ||
                (g.CustomerGrpDesc != null && EF.Functions.Like(g.CustomerGrpDesc, pat)));
        }
        var rows = await query.OrderBy(g => g.CustomerGrpCode).AsNoTracking().ToListAsync();
        return Ok(rows.Select(ToCustomerGroupDto));
    }

    [HttpPost("customer-groups")]
    public async Task<IActionResult> CreateCustomerGroup([FromBody] CustomerGroupReq r)
    {
        if (string.IsNullOrWhiteSpace(r.CustomerGrpName))
            return BadRequest(new { errorCode = "Mst_CustomerGroup_InvalidName", error = "Tên nhóm khách hàng không được trống!" });

        var name = r.CustomerGrpName.Trim();
        var code = string.IsNullOrWhiteSpace(r.CustomerGrpCode)
            ? $"CG_{ProductCenterBiz.GenCodeFromTitle(name, "CG")}"
            : r.CustomerGrpCode.Trim().ToUpperInvariant();

        if (await db.CustomerGroups.AnyAsync(x => x.CustomerGrpCode == code))
            return BadRequest(new { errorCode = "Mst_CustomerGroup_CheckDB_OrganExist", error = $"Mã nhóm khách hàng \"{code}\" đã tồn tại!" });

        var parent = string.IsNullOrWhiteSpace(r.CustomerGrpCodeParent) ? "ALL" : r.CustomerGrpCodeParent.Trim();
        int level = 1;
        string pattern = $"ALL/{code}";
        if (!parent.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            var p = await db.CustomerGroups.FirstOrDefaultAsync(x => x.CustomerGrpCode == parent);
            if (p != null) { level = p.CustomerGrpLevel + 1; pattern = $"{p.CustomerGrpBUPattern}/{code}"; }
        }

        var entity = new CustomerGroup
        {
            CustomerGrpCode = code,
            CustomerGrpCodeParent = parent,
            CustomerGrpBUCode = code,
            CustomerGrpBUPattern = pattern,
            CustomerGrpLevel = level,
            CustomerGrpName = name,
            CustomerGrpDesc = r.CustomerGrpDesc?.Trim(),
            AvatarImageName = r.AvatarImageName,
            AvatarImagePath = r.AvatarImagePath,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.CustomerGroups.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, group = ToCustomerGroupDto(entity), message = "Tạo mới nhóm khách hàng thành công!" });
    }

    [HttpPut("customer-groups/{code}")]
    public async Task<IActionResult> UpdateCustomerGroup(string code, [FromBody] CustomerGroupReq r)
    {
        var entity = await db.CustomerGroups.FirstOrDefaultAsync(x => x.CustomerGrpCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_CustomerGroup_CheckDB_OrganNotFound", error = $"Không tìm thấy nhóm khách hàng \"{code}\"." });
        if (string.IsNullOrWhiteSpace(r.CustomerGrpName))
            return BadRequest(new { errorCode = "Mst_CustomerGroup_InvalidName", error = "Tên nhóm khách hàng không được trống!" });

        entity.CustomerGrpName = r.CustomerGrpName.Trim();
        if (r.CustomerGrpDesc != null) entity.CustomerGrpDesc = r.CustomerGrpDesc.Trim();
        if (r.AvatarImageName != null) entity.AvatarImageName = r.AvatarImageName;
        if (r.AvatarImagePath != null) entity.AvatarImagePath = r.AvatarImagePath;
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, group = ToCustomerGroupDto(entity) });
    }

    [HttpDelete("customer-groups/{code}")]
    public async Task<IActionResult> DeleteCustomerGroup(string code)
    {
        var entity = await db.CustomerGroups.FirstOrDefaultAsync(x => x.CustomerGrpCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_CustomerGroup_CheckDB_OrganNotFound", error = $"Không tìm thấy nhóm khách hàng \"{code}\"." });

        // Guard Customer.cs:14188 Mst_CustomerGroup_Delete_Invalid_CustomerBelongCustomerGroup
        var customers = await db.Customers.Where(c => c.CustomerGrpCode != null).Select(c => c.CustomerGrpCode!).ToListAsync();
        var used = customers.Any(csv => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x.Equals(entity.CustomerGrpCode, StringComparison.OrdinalIgnoreCase)));
        if (used)
            return BadRequest(new { errorCode = "Mst_CustomerGroup_Delete_Invalid_CustomerBelongCustomerGroup", error = $"Nhóm khách hàng \"{entity.CustomerGrpCode}\" đang có khách hàng sử dụng, không thể xóa!" });

        db.CustomerGroups.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Mst_CustomerSource (Modals.cshtml:#ShowPopupAddCustomerSource) ====================

    [HttpGet("customer-sources")]
    public async Task<IActionResult> ListCustomerSources([FromQuery] string? q, [FromQuery] string? flagActive)
    {
        var query = db.CustomerSources.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(s => s.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(s =>
                EF.Functions.Like(s.CustomerSourceCode, pat) ||
                EF.Functions.Like(s.CustomerSourceName, pat) ||
                (s.CustomerSourceDesc != null && EF.Functions.Like(s.CustomerSourceDesc, pat)));
        }
        var rows = await query.OrderBy(s => s.CustomerSourceCode).AsNoTracking().ToListAsync();
        return Ok(rows.Select(ToCustomerSourceDto));
    }

    [HttpPost("customer-sources")]
    public async Task<IActionResult> CreateCustomerSource([FromBody] CustomerSourceReq r)
    {
        if (string.IsNullOrWhiteSpace(r.CustomerSourceName))
            return BadRequest(new { errorCode = "Mst_CustomerSource_InvalidName", error = "Tên nguồn khách hàng không được trống!" });

        var name = r.CustomerSourceName.Trim();
        var code = string.IsNullOrWhiteSpace(r.CustomerSourceCode)
            ? $"CS_{ProductCenterBiz.GenCodeFromTitle(name, "CS")}"
            : r.CustomerSourceCode.Trim().ToUpperInvariant();

        if (await db.CustomerSources.AnyAsync(x => x.CustomerSourceCode == code))
            return BadRequest(new { errorCode = "Mst_CustomerSource_CheckDB_OrganExist", error = $"Mã nguồn khách hàng \"{code}\" đã tồn tại!" });

        var parent = string.IsNullOrWhiteSpace(r.CustomerSourceCodeParent) ? "ALL" : r.CustomerSourceCodeParent.Trim();
        var entity = new CustomerSource
        {
            CustomerSourceCode = code,
            CustomerSourceCodeParent = parent,
            CustomerSourceBUCode = code,
            CustomerSourceBUPattern = $"ALL/{code}",
            CustomerSourceLevel = 1,
            CustomerSourceName = name,
            CustomerSourceDesc = r.CustomerSourceDesc?.Trim(),
            AvatarImageName = r.AvatarImageName,
            AvatarImagePath = r.AvatarImagePath,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.CustomerSources.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, source = ToCustomerSourceDto(entity), message = "Tạo mới nguồn khách hàng thành công!" });
    }

    [HttpPut("customer-sources/{code}")]
    public async Task<IActionResult> UpdateCustomerSource(string code, [FromBody] CustomerSourceReq r)
    {
        var entity = await db.CustomerSources.FirstOrDefaultAsync(x => x.CustomerSourceCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_CustomerSource_CheckDB_OrganNotFound", error = $"Không tìm thấy nguồn khách hàng \"{code}\"." });
        if (string.IsNullOrWhiteSpace(r.CustomerSourceName))
            return BadRequest(new { errorCode = "Mst_CustomerSource_InvalidName", error = "Tên nguồn khách hàng không được trống!" });

        entity.CustomerSourceName = r.CustomerSourceName.Trim();
        if (r.CustomerSourceDesc != null) entity.CustomerSourceDesc = r.CustomerSourceDesc.Trim();
        if (r.AvatarImageName != null) entity.AvatarImageName = r.AvatarImageName;
        if (r.AvatarImagePath != null) entity.AvatarImagePath = r.AvatarImagePath;
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, source = ToCustomerSourceDto(entity) });
    }

    [HttpDelete("customer-sources/{code}")]
    public async Task<IActionResult> DeleteCustomerSource(string code)
    {
        var entity = await db.CustomerSources.FirstOrDefaultAsync(x => x.CustomerSourceCode == code);
        if (entity == null)
            return NotFound(new { errorCode = "Mst_CustomerSource_CheckDB_OrganNotFound", error = $"Không tìm thấy nguồn khách hàng \"{code}\"." });
        if (await db.Customers.AnyAsync(c => c.CustomerSourceCode == entity.CustomerSourceCode))
            return BadRequest(new { errorCode = "Mst_CustomerSource_Delete_Invalid_CustomerUsedSource", error = $"Nguồn khách hàng \"{entity.CustomerSourceCode}\" đang được khách hàng sử dụng, không thể xóa!" });

        db.CustomerSources.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Customer_DynamicField (AdditionalInformation.cshtml & Modals.cshtml) ====================

    [HttpGet("customer-dynamic-fields")]
    public async Task<IActionResult> ListDynamicFields([FromQuery] string? q)
    {
        var query = db.CustomerDynamicFields.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(f => EF.Functions.Like(f.Code, pat) || EF.Functions.Like(f.Title, pat));
        }
        var rows = await query.OrderBy(f => f.Code).AsNoTracking().ToListAsync();
        return Ok(rows.Select(ToDynamicFieldDto));
    }

    [HttpPost("customer-dynamic-fields")]
    public async Task<IActionResult> CreateDynamicField([FromBody] DynamicFieldReq r)
    {
        if (string.IsNullOrWhiteSpace(r.Title))
            return BadRequest(new { errorCode = "Customer_DynamicField_InvalidTitle", error = "Tên thông tin bổ sung không được trống!" });

        var title = r.Title.Trim();
        var code = string.IsNullOrWhiteSpace(r.Code) ? ProductCenterBiz.GenCodeFromTitle(title, "DF") : r.Code.Trim().ToUpperInvariant();
        if (await db.CustomerDynamicFields.AnyAsync(x => x.Code == code))
            return BadRequest(new { errorCode = "Customer_DynamicField_DuplicateCode", error = "Mã thông tin đã tồn tại!" });

        var entity = new CustomerDynamicField
        {
            Code = code,
            Title = title,
            DataType = r.DataType is >= 1 and <= 6 ? r.DataType : 1,
            ControlType = r.ControlType is 0 or 1 or 3 ? r.ControlType : 1,
            DefaultValue = r.DefaultValue,
            FlagActive = r.FlagActive == "0" ? "0" : "1",
            LogLUDTimeUtc = DateTime.UtcNow,
            LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system"
        };
        db.CustomerDynamicFields.Add(entity);
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, field = ToDynamicFieldDto(entity), message = "Tạo mới thông tin bổ sung thành công!" });
    }

    [HttpPut("customer-dynamic-fields/{code}")]
    public async Task<IActionResult> UpdateDynamicField(string code, [FromBody] DynamicFieldReq r)
    {
        var entity = await db.CustomerDynamicFields.FirstOrDefaultAsync(x => x.Code == code);
        if (entity == null)
            return NotFound(new { errorCode = "Customer_DynamicField_NotFound", error = $"Không tìm thấy trường động \"{code}\"." });
        if (string.IsNullOrWhiteSpace(r.Title))
            return BadRequest(new { errorCode = "Customer_DynamicField_InvalidTitle", error = "Tên thông tin bổ sung không được trống!" });

        entity.Title = r.Title.Trim();
        if (r.DataType is >= 1 and <= 6) entity.DataType = r.DataType;
        if (r.ControlType is 0 or 1 or 3) entity.ControlType = r.ControlType;
        if (r.DefaultValue != null) entity.DefaultValue = r.DefaultValue;
        if (r.FlagActive is "1" or "0") entity.FlagActive = r.FlagActive;
        entity.LogLUDTimeUtc = DateTime.UtcNow;
        entity.LogLUBy = r.LogLUBy ?? User?.Identity?.Name ?? "system";
        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, field = ToDynamicFieldDto(entity), message = "Cập nhật thông tin bổ sung thành công!" });
    }

    [HttpDelete("customer-dynamic-fields/{code}")]
    public async Task<IActionResult> DeleteDynamicField(string code)
    {
        var entity = await db.CustomerDynamicFields.FirstOrDefaultAsync(x => x.Code == code);
        if (entity == null)
            return NotFound(new { errorCode = "Customer_DynamicField_NotFound", error = $"Không tìm thấy trường động \"{code}\"." });
        db.CustomerDynamicFields.Remove(entity);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Ord_Ord_OrderPO (BindDataOrd_Ord_OrderPO.cshtml) ====================

    [HttpGet("order-pos")]
    public async Task<IActionResult> ListOrderPos(
        [FromQuery] string? q,
        [FromQuery] string? areaCode,
        [FromQuery] string? ordStatus,
        [FromQuery] string? dealerCode)
    {
        var query = db.OrderPos.Include(o => o.Items).AsQueryable();
        if (!string.IsNullOrWhiteSpace(areaCode))
            query = query.Where(o => o.AreaCode == areaCode.Trim());
        if (!string.IsNullOrWhiteSpace(ordStatus))
            query = query.Where(o => o.OrdStatus == ordStatus.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(dealerCode))
            query = query.Where(o => o.DealerCode == dealerCode.Trim());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(o =>
                EF.Functions.Like(o.OrderPoNo, pat) ||
                (o.DealerSubName != null && EF.Functions.Like(o.DealerSubName, pat)) ||
                (o.AreaName != null && EF.Functions.Like(o.AreaName, pat)) ||
                (o.ProductName != null && EF.Functions.Like(o.ProductName, pat)));
        }

        var rows = await query.OrderByDescending(o => o.Id).AsNoTracking().ToListAsync();
        var totals = new
        {
            ttotalValOrdActual = rows.Sum(x => Math.Round(x.TotalValOrdActual, 0, MidpointRounding.AwayFromZero)),
            ttotalValDiscountActual = rows.Sum(x => Math.Round(x.TotalValDiscountActual, 0, MidpointRounding.AwayFromZero)),
            ttotalPriceAfterDiscount = rows.Sum(x => Math.Round(x.TotalPriceAfterDiscount, 0, MidpointRounding.AwayFromZero)),
            ttotalValPaid = rows.Sum(x => Math.Round(x.TotalValPaid, 0, MidpointRounding.AwayFromZero)),
            ttotalValRemain = rows.Sum(x => Math.Round(x.TotalValRemain, 0, MidpointRounding.AwayFromZero))
        };
        return Ok(new { items = rows.Select(ToOrderPoDto), count = rows.Count, totals });
    }

    [HttpGet("order-pos/{id:int}")]
    public async Task<IActionResult> GetOrderPo(int id)
    {
        var o = await db.OrderPos.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        return o == null
            ? NotFound(new { errorCode = "Ord_Ord_OrderPO_NotFound", error = "Không tìm thấy đơn đặt hàng PO." })
            : Ok(ToOrderPoDto(o));
    }

    [HttpPost("order-pos")]
    public async Task<IActionResult> SaveOrderPo([FromBody] OrderPoReq r)
    {
        if (string.IsNullOrWhiteSpace(r.OrderPoNo))
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidOrderPONo", error = "Số đơn hàng (OrderPONo) không được trống!" });

        var status = (r.OrdStatus ?? "").Trim().ToUpperInvariant();
        if (status != "" && !ProductCenterBiz.ValidOrderPoStatuses.Contains(status))
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidStatus", error = "Trạng thái đơn hàng không hợp lệ (PENDING / APPROVE / DELIVERY / FINISH / CANCEL)!" });

        if (r.TotalValOrdActual < 0 || r.TotalValDiscountActual < 0 || r.TotalValPaid < 0)
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidAmount", error = "Tổng tiền, tiền chiết khấu và tiền đã trả không được âm!" });

        var inputLines = (r.Items ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x.ProductCode) || !string.IsNullOrWhiteSpace(x.ProductName))
            .ToList();

        if (inputLines.Count == 0 && r.TotalValDiscountActual > r.TotalValOrdActual)
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_DiscountExceedsTotal", error = "Tiền chiết khấu (TotalValDiscountActual) không được lớn hơn tổng tiền đơn hàng (TotalValOrdActual)!" });

        var poNo = r.OrderPoNo.Trim();
        OrderPo entity;
        if (r.Id > 0)
        {
            var found = await db.OrderPos.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == r.Id);
            if (found == null)
                return NotFound(new { errorCode = "Ord_Ord_OrderPO_NotFound", error = "Không tìm thấy đơn đặt hàng PO để cập nhật." });
            if (await db.OrderPos.AnyAsync(x => x.Id != r.Id && x.OrderPoNo == poNo))
                return BadRequest(new { errorCode = "Ord_Ord_OrderPO_DuplicateOrderPONo", error = $"Số đơn hàng \"{poNo}\" đã tồn tại!" });
            entity = found;
        }
        else
        {
            if (await db.OrderPos.AnyAsync(x => x.OrderPoNo == poNo))
                return BadRequest(new { errorCode = "Ord_Ord_OrderPO_DuplicateOrderPONo", error = $"Số đơn hàng \"{poNo}\" đã tồn tại!" });
            entity = new OrderPo { OrdStatus = "PENDING", CreatedAt = DateTime.UtcNow, CreateBy = r.CreateBy ?? User?.Identity?.Name ?? "system" };
            db.OrderPos.Add(entity);
        }
        // Lưu đơn không được tự duyệt: trạng thái chỉ đổi qua /approve và /status.
        if (status != "" && status != entity.OrdStatus)
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidStatusTransition", error = "Không đổi trạng thái khi lưu đơn. Hãy dùng nút Phê duyệt, Giao hàng, Hoàn thành hoặc Hủy." });
        var approvedTotal = entity.OrdStatus == "PENDING" ? (decimal?)null : entity.TotalPriceAfterDiscount;

        // Tự tra tên vùng nếu client chỉ gửi AreaCode
        var areaName = r.AreaName?.Trim();
        if (string.IsNullOrWhiteSpace(areaName) && !string.IsNullOrWhiteSpace(r.AreaCode))
        {
            var area = await db.MstAreas.FirstOrDefaultAsync(a => a.AreaCode == r.AreaCode.Trim());
            areaName = area?.AreaName;
        }

        entity.OrderPoNo = poNo;
        entity.AreaCode = r.AreaCode?.Trim();
        entity.AreaName = areaName;
        entity.DealerCode = r.DealerCode?.Trim();
        entity.DealerSubName = r.DealerSubName?.Trim();
        entity.CustomerCode = r.CustomerCode?.Trim();
        entity.OrderDate = string.IsNullOrWhiteSpace(r.OrderDate) ? DateTime.UtcNow.ToString("yyyy-MM-dd") : r.OrderDate.Trim();
        entity.Remark = r.Remark?.Trim();
        entity.UpdatedAt = DateTime.UtcNow;

        if (inputLines.Count > 0)
        {
            var skuCodes = inputLines.Where(l => !string.IsNullOrWhiteSpace(l.ProductCode))
                .Select(l => l.ProductCode!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var prodMap = await db.Products.Where(p => skuCodes.Contains(p.Code))
                .ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);

            var builtLines = new List<OrderPoDtl>();
            var lineNo = 1;
            foreach (var li in inputLines)
            {
                if (li.Qty <= 0)
                    return BadRequest(new { errorCode = "Ord_Ord_OrderPODtl_InvalidQty", error = $"Số lượng tại dòng {lineNo} phải lớn hơn 0!" });
                if (li.UnitPrice < 0 || li.DiscountAmount < 0 || li.VatRate < 0)
                    return BadRequest(new { errorCode = "Ord_Ord_OrderPODtl_InvalidAmount", error = $"Đơn giá, chiết khấu và thuế VAT tại dòng {lineNo} không được âm!" });

                var code = (li.ProductCode ?? "").Trim();
                prodMap.TryGetValue(code, out var prd);
                var dtl = new OrderPoDtl
                {
                    OrderPoNo = poNo,
                    LineNo = lineNo++,
                    ProductCode = !string.IsNullOrWhiteSpace(code) ? code : (prd?.Code ?? ""),
                    ProductName = !string.IsNullOrWhiteSpace(li.ProductName) ? li.ProductName.Trim() : (prd?.Name ?? code),
                    UnitCode = !string.IsNullOrWhiteSpace(li.UnitCode) ? li.UnitCode.Trim() : (prd?.Uom ?? "cái"),
                    Qty = li.Qty,
                    UnitPrice = li.UnitPrice,
                    DiscountAmount = li.DiscountAmount,
                    VatRate = li.VatRate,
                    Remark = li.Remark?.Trim()
                };
                ProductCenterBiz.ComputeOrderPoLine(dtl);
                builtLines.Add(dtl);
            }

            // Thay thế danh sách dòng chi tiết
            if (entity.Items.Count > 0)
                db.OrderPoDtls.RemoveRange(entity.Items);
            entity.Items = builtLines;

            var headerExtraDiscount = Math.Max(0m, r.HeaderDiscountAmount ?? 0m);
            var (totOrd, totDisc, totVat, afterDiscount, remain) =
                ProductCenterBiz.ComputeOrderPoFromLines(builtLines, headerExtraDiscount, r.TotalValPaid);

            if (totDisc > totOrd)
                return BadRequest(new { errorCode = "Ord_Ord_OrderPO_DiscountExceedsTotal", error = "Tổng tiền chiết khấu không được lớn hơn tổng giá trị đơn hàng!" });

            entity.ProductCode = !string.IsNullOrWhiteSpace(r.ProductCode) ? r.ProductCode.Trim() : builtLines[0].ProductCode;
            entity.ProductName = !string.IsNullOrWhiteSpace(r.ProductName)
                ? r.ProductName.Trim()
                : (builtLines.Count == 1 ? builtLines[0].ProductName : $"{builtLines[0].ProductName} (+{builtLines.Count - 1} SKU)");
            entity.TotalValOrdActual = totOrd;
            entity.TotalValDiscountActual = totDisc;
            entity.TotalVatAmount = totVat;
            entity.TotalPriceAfterDiscount = afterDiscount;
            entity.TotalValPaid = r.TotalValPaid;
            entity.TotalValRemain = remain;
        }
        else
        {
            var (afterDiscount, remain) = ProductCenterBiz.ComputeOrderPoAmounts(r.TotalValOrdActual, r.TotalValDiscountActual, r.TotalValPaid);
            entity.ProductCode = r.ProductCode?.Trim();
            entity.ProductName = r.ProductName?.Trim();
            entity.TotalValOrdActual = r.TotalValOrdActual;
            entity.TotalValDiscountActual = r.TotalValDiscountActual;
            entity.TotalVatAmount = r.TotalVatAmount ?? 0m;
            entity.TotalPriceAfterDiscount = afterDiscount;
            entity.TotalValPaid = r.TotalValPaid;
            entity.TotalValRemain = remain;
        }

        if (approvedTotal is { } was && was != entity.TotalPriceAfterDiscount)
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_LockedAfterApprove", error = $"Đơn đã duyệt với giá trị {was:N0} đ nên không đổi được tổng tiền. Chỉ cập nhật được số đã thanh toán và ghi chú." });

        await db.SaveChangesAsync();
        return Ok(new { id = entity.Id, order = ToOrderPoDto(entity) });
    }

    [HttpPut("order-pos/{id:int}")]
    public Task<IActionResult> UpdateOrderPo(int id, [FromBody] OrderPoReq r)
    {
        r.Id = id;
        return SaveOrderPo(r);
    }

    /// <summary>Duyệt đơn đặt hàng (BindDataOrd_Ord_OrderPO.cshtml:137-139 — chỉ duyệt khi chưa APPROVE/CANCEL/FINISH).</summary>
    [HttpPost("order-pos/{id:int}/approve")]
    public async Task<IActionResult> ApproveOrderPo(int id)
    {
        var o = await db.OrderPos.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (o == null)
            return NotFound(new { errorCode = "Ord_Ord_OrderPO_NotFound", error = "Không tìm thấy đơn đặt hàng PO." });
        if (o.OrdStatus != "PENDING")
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidStatusTransition", error = $"Không thể duyệt đơn hàng đang ở trạng thái {o.OrdStatus}!" });

        o.OrdStatus = "APPROVE";
        o.ApprovedBy = User?.Identity?.Name ?? "admin";
        o.ApprovedDTimeUtc = DateTime.UtcNow;
        o.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { id = o.Id, order = ToOrderPoDto(o), message = $"Đã duyệt đơn {o.OrderPoNo}!" });
    }

    [HttpPost("order-pos/{id:int}/status")]
    public async Task<IActionResult> ChangeOrderPoStatus(int id, [FromBody] OrderStatusReq r)
    {
        var o = await db.OrderPos.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (o == null)
            return NotFound(new { errorCode = "Ord_Ord_OrderPO_NotFound", error = "Không tìm thấy đơn đặt hàng PO." });
        var target = (r.OrdStatus ?? "").Trim().ToUpperInvariant();
        if (!ProductCenterBiz.ValidOrderPoStatuses.Contains(target))
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidStatus", error = "Trạng thái đích không hợp lệ!" });
        if ((o.OrdStatus, target) is not (("PENDING", "APPROVE" or "CANCEL") or ("APPROVE", "DELIVERY" or "CANCEL") or ("DELIVERY", "FINISH" or "CANCEL")))
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_InvalidStatusTransition", error = $"Không thể chuyển đơn từ {o.OrdStatus} sang {target}!" });

        o.OrdStatus = target;
        if (target == "APPROVE") { o.ApprovedBy = User?.Identity?.Name ?? "admin"; o.ApprovedDTimeUtc = DateTime.UtcNow; }
        o.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { id = o.Id, order = ToOrderPoDto(o) });
    }

    [HttpDelete("order-pos/{id:int}")]
    public async Task<IActionResult> DeleteOrderPo(int id)
    {
        var o = await db.OrderPos.FirstOrDefaultAsync(x => x.Id == id);
        if (o == null)
            return NotFound(new { errorCode = "Ord_Ord_OrderPO_NotFound", error = "Không tìm thấy đơn đặt hàng PO." });
        if (o.OrdStatus is "APPROVE" or "DELIVERY" or "FINISH")
            return BadRequest(new { errorCode = "Ord_Ord_OrderPO_CannotDeleteApproved", error = $"Không thể xóa đơn hàng đã duyệt/giao/hoàn thành ({o.OrdStatus})!" });
        db.OrderPos.Remove(o);
        await db.SaveChangesAsync();
        return Ok(new { deleted = 1 });
    }

    // ==================== Projection DTOs ====================

    private static object ToAreaDto(MstAreaNode n) => new
    {
        n.Area.Id,
        n.Area.AreaCode,
        n.Area.AreaCodeUser,
        n.Area.AreaCodeParent,
        n.Area.AreaBUCode,
        n.Area.AreaBUPattern,
        n.Area.AreaLevel,
        n.Area.AreaName,
        n.Area.AreaDesc,
        n.Area.FlagActive,
        n.HLevel,
        hlevelTitle = n.HlevelTitle,
        hlevelCode = n.HlevelCode,
        n.Area.LogLUDTimeUtc,
        n.Area.LogLUBy
    };

    private static object ToCustomerGroupDto(CustomerGroup g) => new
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
    };

    private static object ToCustomerSourceDto(CustomerSource s) => new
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
    };

    private static object ToDynamicFieldDto(CustomerDynamicField f) => new
    {
        f.Id,
        f.Code,
        f.Title,
        f.DataType,
        dataTypeName = f.DataType switch { 2 => "Int", 3 => "Double", 4 => "Bool", 5 => "DateTime", 6 => "Date", _ => "String" },
        f.ControlType,
        controlTypeName = f.ControlType switch { 0 => "Default", 3 => "Select", _ => "TextBox" },
        f.DefaultValue,
        f.FlagActive,
        f.LogLUDTimeUtc,
        f.LogLUBy
    };

    private static object ToOrderPoDto(OrderPo o) => new
    {
        o.Id,
        o.OrderPoNo,
        o.AreaCode,
        o.AreaName,
        o.DealerCode,
        o.DealerSubName,
        mdls_DealerSubName = o.DealerSubName,
        o.CustomerCode,
        o.ProductCode,
        o.ProductName,
        o.TotalValOrdActual,
        o.TotalValDiscountActual,
        o.TotalVatAmount,
        o.TotalPriceAfterDiscount,
        o.TotalValPaid,
        o.TotalValRemain,
        o.OrdStatus,
        ordStatusName = o.OrdStatus switch
        {
            "PENDING" => "Chờ duyệt",
            "APPROVE" => "Đã duyệt",
            "DELIVERY" => "Đang giao hàng",
            "FINISH" => "Hoàn thành",
            "CANCEL" => "Đã hủy",
            _ => o.OrdStatus
        },
        o.OrderDate,
        o.Remark,
        o.CreateBy,
        o.ApprovedBy,
        o.ApprovedDTimeUtc,
        o.CreatedAt,
        o.UpdatedAt,
        itemCount = o.Items.Count,
        items = o.Items.OrderBy(i => i.LineNo).Select(i => new
        {
            i.Id,
            i.LineNo,
            i.ProductCode,
            i.ProductName,
            i.UnitCode,
            i.Qty,
            i.UnitPrice,
            i.DiscountAmount,
            i.VatRate,
            i.VatAmount,
            i.LineSubtotal,
            i.LineTotal,
            i.Remark
        }).ToList()
    };
}

public class AreaReq
{
    public string? AreaCode { get; set; }
    public string? AreaCodeUser { get; set; }
    public string? AreaCodeParent { get; set; }
    public string? AreaBUCode { get; set; }
    public string AreaName { get; set; } = "";
    public string? AreaDesc { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class CustomerGroupReq
{
    public string? CustomerGrpCode { get; set; }
    public string? CustomerGrpCodeParent { get; set; }
    public string CustomerGrpName { get; set; } = "";
    public string? CustomerGrpDesc { get; set; }
    public string? AvatarImageName { get; set; }
    public string? AvatarImagePath { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class CustomerSourceReq
{
    public string? CustomerSourceCode { get; set; }
    public string? CustomerSourceCodeParent { get; set; }
    public string CustomerSourceName { get; set; } = "";
    public string? CustomerSourceDesc { get; set; }
    public string? AvatarImageName { get; set; }
    public string? AvatarImagePath { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class DynamicFieldReq
{
    public string? Code { get; set; }
    public string Title { get; set; } = "";
    public int DataType { get; set; } = 1;
    public int ControlType { get; set; } = 1;
    public string? DefaultValue { get; set; }
    public string? FlagActive { get; set; }
    public string? LogLUBy { get; set; }
}

public class OrderPoReq
{
    public int Id { get; set; }
    public string OrderPoNo { get; set; } = "";
    public string? AreaCode { get; set; }
    public string? AreaName { get; set; }
    public string? DealerCode { get; set; }
    public string? DealerSubName { get; set; }
    public string? CustomerCode { get; set; }
    public string? ProductCode { get; set; }
    public string? ProductName { get; set; }
    public decimal TotalValOrdActual { get; set; }
    public decimal TotalValDiscountActual { get; set; }
    public decimal? TotalVatAmount { get; set; }
    public decimal? HeaderDiscountAmount { get; set; }
    public decimal TotalValPaid { get; set; }
    public string? OrdStatus { get; set; }
    public string? OrderDate { get; set; }
    public string? Remark { get; set; }
    public string? CreateBy { get; set; }
    public List<OrderPoDtlReq>? Items { get; set; }
}

public class OrderPoDtlReq
{
    public string? ProductCode { get; set; }
    public string? ProductName { get; set; }
    public string? UnitCode { get; set; }
    public decimal Qty { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal VatRate { get; set; } = 10;
    public string? Remark { get; set; }
}

public class OrderStatusReq { public string OrdStatus { get; set; } = ""; }
