using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// Unified CRUD + Search + Pagination API for all ProductCenter Master entities under /api/v1/masters/{entity}.
/// Supports: mst_customer, mst_product, mst_area, mst_customergroup, mst_customersource,
/// mst_province, mst_district, mst_ward, mst_govidtype.
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1/masters")]
[Produces("application/json")]
public class MastersController(
    AppDbContext db,
    IProductService productSvc,
    ICache cache,
    ITenantContext tenant) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static string NormalizeEntity(string entity) => (entity ?? "").Trim().ToLowerInvariant() switch
    {
        "mst_customer" or "customers" or "customer" => "mst_customer",
        "mst_product" or "products" or "product" => "mst_product",
        "mst_area" or "areas" or "area" => "mst_area",
        "mst_customergroup" or "customer-groups" or "customergroups" => "mst_customergroup",
        "mst_customersource" or "customer-sources" or "customersources" => "mst_customersource",
        "mst_province" or "provinces" or "province" => "mst_province",
        "mst_district" or "districts" or "district" => "mst_district",
        "mst_ward" or "wards" or "ward" => "mst_ward",
        "mst_govidtype" or "gov-id-types" or "govidtypes" => "mst_govidtype",
        _ => ""
    };

    [HttpGet("{entity}")]
    public async Task<IActionResult> List(
        string entity,
        [FromQuery] string? q,
        [FromQuery] string? flagActive,
        [FromQuery] string? provinceCode,
        [FromQuery] string? districtCode,
        [FromQuery] string? areaCode,
        [FromQuery] string? customerType,
        [FromQuery] string? productType,
        [FromQuery] string? productGrpCode,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var kind = NormalizeEntity(entity);
        if (string.IsNullOrEmpty(kind))
            return NotFound(new { errorCode = "Master_EntityNotSupported", error = $"Danh mục \"{entity}\" không tồn tại." });

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        switch (kind)
        {
            case "mst_customer":
            {
                var query = db.Customers.AsQueryable();
                if (flagActive is "1" or "0") query = query.Where(c => c.FlagActive == flagActive);
                if (!string.IsNullOrWhiteSpace(customerType)) query = query.Where(c => c.CustomerType == customerType.Trim().ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(areaCode)) query = query.Where(c => c.AreaCode == areaCode.Trim());
                if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(c => c.ProvinceCode == provinceCode.Trim());
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pat = $"%{q.Trim()}%";
                    query = query.Where(c =>
                        EF.Functions.Like(c.CustomerCode, pat) ||
                        EF.Functions.Like(c.CustomerName, pat) ||
                        (c.CustomerMobilePhone != null && EF.Functions.Like(c.CustomerMobilePhone, pat)) ||
                        (c.CustomerEmail != null && EF.Functions.Like(c.CustomerEmail, pat)) ||
                        (c.TaxCode != null && EF.Functions.Like(c.TaxCode, pat)));
                }
                var total = await query.CountAsync();
                var rows = await query.OrderBy(c => c.CustomerCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                var items = rows.Select(c => new
                {
                    c.Id,
                    c.CustomerCodeSys,
                    c.CustomerCode,
                    c.CustomerName,
                    c.CustomerType,
                    phone = c.CustomerMobilePhone ?? c.CustomerPhoneNo ?? "",
                    c.CustomerPhoneNo,
                    c.CustomerMobilePhone,
                    email = c.CustomerEmail ?? c.ContactEmail ?? "",
                    c.CustomerEmail,
                    c.ContactEmail,
                    address = c.CustomerAddress ?? "",
                    c.CustomerAddress,
                    c.TaxCode,
                    c.Mst,
                    c.GovIdType,
                    c.GovIdTypeName,
                    govIdNo = c.GovIdCardNo ?? "",
                    c.GovIdCardNo,
                    customerGroupCode = c.CustomerGrpCode ?? "",
                    c.CustomerGrpCode,
                    c.CustomerGrpName,
                    c.CustomerSourceCode,
                    c.CustomerSourceName,
                    c.AreaCode,
                    c.AreaName,
                    c.ProvinceCode,
                    c.ProvinceName,
                    c.DistrictCode,
                    c.DistrictName,
                    c.WardCode,
                    c.WardName,
                    c.ContactName,
                    c.ContactPhone,
                    c.RepresentName,
                    c.RepresentPosition,
                    c.FlagDealer,
                    c.FlagSupplier,
                    c.FlagShipper,
                    c.FlagEndUser,
                    c.FlagBank,
                    c.FlagInsurrance,
                    c.FlagActive,
                    c.UpdatedAt
                });
                return Ok(PagedResult(kind, items, total, page, pageSize));
            }
            case "mst_product":
            {
                var query = db.Products.Include(p => p.Group).Include(p => p.Bom).Include(p => p.Units).AsQueryable();
                if (flagActive == "1") query = query.Where(p => p.Status == ProductStatus.Active);
                else if (flagActive == "0") query = query.Where(p => p.Status == ProductStatus.Inactive);
                if (!string.IsNullOrWhiteSpace(productType)) query = query.Where(p => p.ProductType == productType.Trim().ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(productGrpCode)) query = query.Where(p => p.Group != null && p.Group.Code == productGrpCode.Trim());
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pat = $"%{q.Trim()}%";
                    query = query.Where(p =>
                        EF.Functions.Like(p.Code, pat) ||
                        EF.Functions.Like(p.Name, pat) ||
                        (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)) ||
                        (p.Barcode != null && EF.Functions.Like(p.Barcode, pat)));
                }
                var total = await query.CountAsync();
                var rows = await query.OrderBy(p => p.Code).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                var items = rows.Select(p => new
                {
                    p.Id,
                    p.Code,
                    p.ProductCodeUser,
                    p.Name,
                    p.ProductNameEn,
                    p.ProductType,
                    p.ProductLevelSys,
                    p.GroupId,
                    productGrpCode = p.Group?.Code,
                    group = p.Group?.Name,
                    p.BrandCode,
                    p.BrandName,
                    p.Uom,
                    p.ValConvert,
                    p.CostPrice,
                    p.SalePrice,
                    p.VatRateCode,
                    p.Barcode,
                    p.FlagSerial,
                    p.FlagLot,
                    bomCount = p.Bom.Count,
                    unitCount = p.Units.Count,
                    flagActive = p.Status == ProductStatus.Active ? "1" : "0",
                    status = (int)p.Status,
                    p.UpdatedAt
                });
                return Ok(PagedResult(kind, items, total, page, pageSize));
            }
            case "mst_area":
            {
                var query = db.MstAreas.AsQueryable();
                if (flagActive is "1" or "0") query = query.Where(a => a.FlagActive == flagActive);
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pat = $"%{q.Trim()}%";
                    query = query.Where(a =>
                        EF.Functions.Like(a.AreaCode, pat) ||
                        EF.Functions.Like(a.AreaName, pat) ||
                        (a.AreaDesc != null && EF.Functions.Like(a.AreaDesc, pat)));
                }
                var all = await query.AsNoTracking().ToListAsync();
                var tree = ProductCenterBiz.BuildFlatAreaTree(all);
                var total = tree.Count;
                var items = tree.Skip((page - 1) * pageSize).Take(pageSize).Select(n => new
                {
                    n.Area.Id,
                    n.Area.AreaCode,
                    n.Area.AreaCodeUser,
                    n.Area.AreaCodeParent,
                    n.Area.AreaLevel,
                    n.Area.AreaName,
                    n.Area.AreaDesc,
                    n.Area.FlagActive,
                    n.HLevel,
                    hlevelTitle = n.HlevelTitle,
                    n.Area.LogLUDTimeUtc
                });
                return Ok(PagedResult(kind, items, total, page, pageSize));
            }
            case "mst_customergroup":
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
                var total = await query.CountAsync();
                var rows = await query.OrderBy(g => g.CustomerGrpCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                return Ok(PagedResult(kind, rows, total, page, pageSize));
            }
            case "mst_customersource":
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
                var total = await query.CountAsync();
                var rows = await query.OrderBy(s => s.CustomerSourceCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                return Ok(PagedResult(kind, rows, total, page, pageSize));
            }
            case "mst_province":
            {
                var query = db.MstProvinces.AsQueryable();
                if (flagActive is "1" or "0") query = query.Where(p => p.FlagActive == flagActive);
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pat = $"%{q.Trim()}%";
                    query = query.Where(p => EF.Functions.Like(p.ProvinceCode, pat) || EF.Functions.Like(p.ProvinceName, pat));
                }
                var total = await query.CountAsync();
                var rows = await query.OrderBy(p => p.ProvinceCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                var distCounts = await db.MstDistricts.GroupBy(d => d.ProvinceCode)
                    .ToDictionaryAsync(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
                var items = rows.Select(p => new
                {
                    p.Id,
                    p.ProvinceCode,
                    p.ProvinceName,
                    p.FlagActive,
                    districtCount = distCounts.GetValueOrDefault(p.ProvinceCode, 0),
                    p.LogLUDTimeUtc,
                    p.LogLUBy
                });
                return Ok(PagedResult(kind, items, total, page, pageSize));
            }
            case "mst_district":
            {
                var query = db.MstDistricts.AsQueryable();
                if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(d => d.ProvinceCode == provinceCode.Trim());
                if (flagActive is "1" or "0") query = query.Where(d => d.FlagActive == flagActive);
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var pat = $"%{q.Trim()}%";
                    query = query.Where(d => EF.Functions.Like(d.DistrictCode, pat) || EF.Functions.Like(d.DistrictName, pat));
                }
                var total = await query.CountAsync();
                var rows = await query.OrderBy(d => d.ProvinceCode).ThenBy(d => d.DistrictCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                var wardCounts = await db.MstWards.GroupBy(w => w.DistrictCode)
                    .ToDictionaryAsync(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
                var items = rows.Select(d => new
                {
                    d.Id,
                    d.DistrictCode,
                    d.ProvinceCode,
                    d.DistrictName,
                    d.FlagActive,
                    wardCount = wardCounts.GetValueOrDefault(d.DistrictCode, 0),
                    d.LogLUDTimeUtc,
                    d.LogLUBy
                });
                return Ok(PagedResult(kind, items, total, page, pageSize));
            }
            case "mst_ward":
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
                var total = await query.CountAsync();
                var rows = await query.OrderBy(w => w.ProvinceCode).ThenBy(w => w.DistrictCode).ThenBy(w => w.WardCode).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                return Ok(PagedResult(kind, rows, total, page, pageSize));
            }
            case "mst_govidtype":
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
                var total = await query.CountAsync();
                var rows = await query.OrderBy(g => g.GovIdType).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync();
                return Ok(PagedResult(kind, rows, total, page, pageSize));
            }
            default:
                return NotFound();
        }
    }

    [HttpGet("{entity}/{key}")]
    public async Task<IActionResult> GetOne(string entity, string key)
    {
        var kind = NormalizeEntity(entity);
        if (string.IsNullOrEmpty(kind))
            return NotFound(new { errorCode = "Master_EntityNotSupported", error = $"Danh mục \"{entity}\" không tồn tại." });

        switch (kind)
        {
            case "mst_customer":
            {
                Customer? c = int.TryParse(key, out var id)
                    ? await db.Customers.FirstOrDefaultAsync(x => x.Id == id)
                    : await db.Customers.FirstOrDefaultAsync(x => x.CustomerCode == key);
                if (c == null) return NotFound(new { error = "Không tìm thấy khách hàng." });
                return await NewV1().CustomerById(c.Id);
            }
            case "mst_product":
            {
                Product? p = int.TryParse(key, out var id)
                    ? await db.Products.FirstOrDefaultAsync(x => x.Id == id)
                    : await db.Products.FirstOrDefaultAsync(x => x.Code == key);
                if (p == null) return NotFound(new { error = "Không tìm thấy hàng hóa." });
                return await NewV1().Product(p.Id);
            }
            case "mst_area": return await NewWave2().GetArea(key);
            case "mst_customergroup": return await NewWave4().GetCustomerGroup(key);
            case "mst_customersource": return await NewWave4().GetCustomerSource(key);
            case "mst_province": return await NewWave3().GetProvince(key);
            case "mst_district": return await NewWave4().GetDistrict(key);
            case "mst_ward": return await NewWave4().GetWard(key);
            case "mst_govidtype": return await NewWave4().GetGovIdType(key);
            default: return NotFound();
        }
    }

    [HttpPost("{entity}")]
    public async Task<IActionResult> Create(string entity, [FromBody] JsonElement body)
    {
        var kind = NormalizeEntity(entity);
        if (string.IsNullOrEmpty(kind))
            return NotFound(new { errorCode = "Master_EntityNotSupported", error = $"Danh mục \"{entity}\" không tồn tại." });

        switch (kind)
        {
            case "mst_customer":
            {
                var req = ParseCustomerReq(body);
                return await NewV1().SaveCustomer(req);
            }
            case "mst_product":
            {
                var req = body.Deserialize<ProductReq>(JsonOpts) ?? new ProductReq();
                return await NewV1().Save(req);
            }
            case "mst_area":
                return await NewWave2().CreateArea(body.Deserialize<AreaReq>(JsonOpts) ?? new AreaReq());
            case "mst_customergroup":
                return await NewWave2().CreateCustomerGroup(body.Deserialize<CustomerGroupReq>(JsonOpts) ?? new CustomerGroupReq());
            case "mst_customersource":
                return await NewWave2().CreateCustomerSource(body.Deserialize<CustomerSourceReq>(JsonOpts) ?? new CustomerSourceReq());
            case "mst_province":
                return await NewWave3().CreateProvince(body.Deserialize<ProvinceReq>(JsonOpts) ?? new ProvinceReq());
            case "mst_district":
                return await NewWave4().CreateDistrict(body.Deserialize<DistrictReq>(JsonOpts) ?? new DistrictReq());
            case "mst_ward":
                return await NewWave4().CreateWard(body.Deserialize<WardReq>(JsonOpts) ?? new WardReq());
            case "mst_govidtype":
                return await NewWave4().CreateGovIdType(body.Deserialize<GovIdTypeReq>(JsonOpts) ?? new GovIdTypeReq());
            default:
                return NotFound();
        }
    }

    [HttpPut("{entity}/{key}")]
    public async Task<IActionResult> Update(string entity, string key, [FromBody] JsonElement body)
    {
        var kind = NormalizeEntity(entity);
        if (string.IsNullOrEmpty(kind))
            return NotFound(new { errorCode = "Master_EntityNotSupported", error = $"Danh mục \"{entity}\" không tồn tại." });

        switch (kind)
        {
            case "mst_customer":
            {
                var req = ParseCustomerReq(body);
                if (!int.TryParse(key, out var id))
                {
                    var found = await db.Customers.FirstOrDefaultAsync(c => c.CustomerCode == key);
                    if (found == null) return NotFound(new { error = "Không tìm thấy khách hàng." });
                    id = found.Id;
                }
                req.Id = id;
                if (string.IsNullOrWhiteSpace(req.CustomerCode))
                {
                    var cur = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
                    if (cur != null) req.CustomerCode = cur.CustomerCode;
                }
                return await NewV1().UpdateCustomer(id, req);
            }
            case "mst_product":
            {
                var req = body.Deserialize<ProductReq>(JsonOpts) ?? new ProductReq();
                if (!int.TryParse(key, out var id))
                {
                    var found = await db.Products.FirstOrDefaultAsync(p => p.Code == key);
                    if (found == null) return NotFound(new { error = "Không tìm thấy hàng hóa." });
                    id = found.Id;
                }
                return await NewV1().UpdateProduct(id, req);
            }
            case "mst_area":
                return await NewWave2().UpdateArea(key, body.Deserialize<AreaReq>(JsonOpts) ?? new AreaReq());
            case "mst_customergroup":
                return await NewWave2().UpdateCustomerGroup(key, body.Deserialize<CustomerGroupReq>(JsonOpts) ?? new CustomerGroupReq());
            case "mst_customersource":
                return await NewWave2().UpdateCustomerSource(key, body.Deserialize<CustomerSourceReq>(JsonOpts) ?? new CustomerSourceReq());
            case "mst_province":
                return await NewWave3().UpdateProvince(key, body.Deserialize<ProvinceReq>(JsonOpts) ?? new ProvinceReq());
            case "mst_district":
                return await NewWave4().UpdateDistrict(key, body.Deserialize<DistrictReq>(JsonOpts) ?? new DistrictReq());
            case "mst_ward":
                return await NewWave4().UpdateWard(key, body.Deserialize<WardReq>(JsonOpts) ?? new WardReq());
            case "mst_govidtype":
                return await NewWave4().UpdateGovIdType(key, body.Deserialize<GovIdTypeReq>(JsonOpts) ?? new GovIdTypeReq());
            default:
                return NotFound();
        }
    }

    [HttpDelete("{entity}/{key}")]
    public async Task<IActionResult> Delete(string entity, string key)
    {
        var kind = NormalizeEntity(entity);
        if (string.IsNullOrEmpty(kind))
            return NotFound(new { errorCode = "Master_EntityNotSupported", error = $"Danh mục \"{entity}\" không tồn tại." });

        switch (kind)
        {
            case "mst_customer":
            {
                if (!int.TryParse(key, out var id))
                {
                    var found = await db.Customers.FirstOrDefaultAsync(c => c.CustomerCode == key);
                    if (found == null) return NotFound(new { error = "Không tìm thấy khách hàng." });
                    id = found.Id;
                }
                return await NewV1().DeleteCustomer(id);
            }
            case "mst_product":
            {
                if (!int.TryParse(key, out var id))
                {
                    var found = await db.Products.FirstOrDefaultAsync(p => p.Code == key);
                    if (found == null) return NotFound(new { error = "Không tìm thấy hàng hóa." });
                    id = found.Id;
                }
                return await NewV1().DeleteProducts(new IdListReq { Ids = [id] });
            }
            case "mst_area": return await NewWave2().DeleteArea(key);
            case "mst_customergroup": return await NewWave2().DeleteCustomerGroup(key);
            case "mst_customersource": return await NewWave2().DeleteCustomerSource(key);
            case "mst_province": return await NewWave3().DeleteProvince(key);
            case "mst_district": return await NewWave4().DeleteDistrict(key);
            case "mst_ward": return await NewWave4().DeleteWard(key);
            case "mst_govidtype": return await NewWave4().DeleteGovIdType(key);
            default: return NotFound();
        }
    }

    private ApiV1Controller NewV1() => new(productSvc, db, cache, tenant) { ControllerContext = ControllerContext };
    private ApiV1Wave2Controller NewWave2() => new(db) { ControllerContext = ControllerContext };
    private ApiV1Wave3Controller NewWave3() => new(db) { ControllerContext = ControllerContext };
    private ApiV1Wave4Controller NewWave4() => new(db) { ControllerContext = ControllerContext };

    private static object PagedResult(string entity, object items, int total, int page, int pageSize) => new
    {
        entity,
        items,
        total,
        page,
        pageSize,
        totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize))
    };

    private static CustomerReq ParseCustomerReq(JsonElement body)
    {
        var req = body.Deserialize<CustomerReq>(JsonOpts) ?? new CustomerReq();
        static string? TryStr(JsonElement el, params string[] names)
        {
            if (el.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in el.EnumerateObject())
                foreach (var n in names)
                    if (p.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString();
            return null;
        }
        if (string.IsNullOrWhiteSpace(req.CustomerMobilePhone))
            req.CustomerMobilePhone = TryStr(body, "Phone", "MobilePhone");
        if (string.IsNullOrWhiteSpace(req.CustomerEmail))
            req.CustomerEmail = TryStr(body, "Email");
        if (string.IsNullOrWhiteSpace(req.ContactEmail))
            req.ContactEmail = req.CustomerEmail;
        if (string.IsNullOrWhiteSpace(req.CustomerAddress))
            req.CustomerAddress = TryStr(body, "Address");
        if (string.IsNullOrWhiteSpace(req.GovIdCardNo))
            req.GovIdCardNo = TryStr(body, "GovIDNo", "GovIdNo");
        if (string.IsNullOrWhiteSpace(req.CustomerGrpCode))
            req.CustomerGrpCode = TryStr(body, "CustomerGroupCode");
        return req;
    }
}
