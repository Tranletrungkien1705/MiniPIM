using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// Port 1:1 cụm màn hình Mst_Customer từ 2019.4.ProductCenter:
/// - MainInformation.cshtml (Thông tin chính khách hàng — Tạo / Sửa)
/// - BindDataMst_Customer.cshtml (Lưới danh sách khách hàng 33 cột)
/// - AdditionalInformation.cshtml (Thông tin bổ sung, đại diện, hóa đơn &amp; trường động)
/// - Modals.cshtml (Cụm modal thêm/sửa nhanh Nhóm KH, Nguồn KH, Khu vực, Trường động, Cảnh báo, Trùng KH)
/// </summary>
[Route("Mst_Customer")]
public class Mst_CustomerController(AppDbContext db) : Controller
{
    private static readonly (string Code, string Name)[] CustomerTypes =
    [
        ("CANHAN", "Cá nhân"),
        ("TOCHUC", "Tổ chức")
    ];

    private static readonly (string Code, string Name)[] Provinces =
    [
        ("HN", "Hà Nội"),
        ("HCM", "TP. Hồ Chí Minh"),
        ("DN", "Đà Nẵng"),
        ("HP", "Hải Phòng"),
        ("CT", "Cần Thơ")
    ];

    private static readonly (string Code, string ProvinceCode, string Name)[] Districts =
    [
        ("HN-NTL", "HN", "Quận Nam Từ Liêm"),
        ("HN-CG", "HN", "Quận Cầu Giấy"),
        ("HN-HK", "HN", "Quận Hoàn Kiếm"),
        ("HCM-Q1", "HCM", "Quận 1"),
        ("HCM-Q7", "HCM", "Quận 7"),
        ("DN-HC", "DN", "Quận Hải Châu"),
        ("HP-NQ", "HP", "Quận Ngô Quyền"),
        ("CT-NK", "CT", "Quận Ninh Kiều")
    ];

    private static readonly (string Code, string DistrictCode, string Name)[] Wards =
    [
        ("HN-NTL-MT", "HN-NTL", "Phường Mỹ Đình 1"),
        ("HN-CG-DV", "HN-CG", "Phường Dịch Vọng"),
        ("HN-HK-CN", "HN-HK", "Phường Cửa Nam"),
        ("HCM-Q1-BN", "HCM-Q1", "Phường Bến Nghé"),
        ("HCM-Q7-TP", "HCM-Q7", "Phường Tân Phong"),
        ("DN-HC-HT", "DN-HC", "Phường Hòa Thuận Tây"),
        ("HP-NQ-MT", "HP-NQ", "Phường Máy Tơ"),
        ("CT-NK-TK", "CT-NK", "Phường Tân An")
    ];

    private static readonly (string Code, string Name)[] GovIdTypes =
    [
        ("CCCD", "Căn cước công dân"),
        ("CMND", "Chứng minh nhân dân"),
        ("DKKD", "Giấy ĐKKD"),
        ("HC", "Hộ chiếu")
    ];

    private async Task LoadMasterViewBagAsync()
    {
        var dbGroups = await db.CustomerGroups.Where(g => g.FlagActive == "1").OrderBy(g => g.CustomerGrpCode).ToListAsync();
        var dbSources = await db.CustomerSources.Where(s => s.FlagActive == "1").OrderBy(s => s.CustomerSourceCode).ToListAsync();
        var dbAreas = await db.MstAreas.Where(a => a.FlagActive == "1").ToListAsync();
        var flatAreas = ProductCenterBiz.BuildFlatAreaTree(dbAreas);
        var dynFields = await db.CustomerDynamicFields.Where(f => f.FlagActive == "1").OrderBy(f => f.Code).ToListAsync();
        var dbProvinces = await db.MstProvinces.Where(p => p.FlagActive == "1").OrderBy(p => p.ProvinceCode).ToListAsync();
        var dbDistricts = await db.MstDistricts.Where(d => d.FlagActive == "1").OrderBy(d => d.DistrictCode).ToListAsync();
        var dbWards = await db.MstWards.Where(w => w.FlagActive == "1").OrderBy(w => w.WardCode).ToListAsync();
        var dbGovIdTypes = await db.MstGovIdTypes.Where(g => g.FlagActive == "1").OrderBy(g => g.GovIdType).ToListAsync();

        ViewBag.CustomerTypes = CustomerTypes;
        ViewBag.CustomerGroups = dbGroups.Select(g => (g.CustomerGrpCode, g.CustomerGrpName)).ToArray();
        ViewBag.CustomerSources = dbSources.Select(s => (s.CustomerSourceCode, s.CustomerSourceName)).ToArray();
        ViewBag.Areas = flatAreas.Select(a => (a.Area.AreaCode, a.HlevelTitle)).ToArray();
        ViewBag.AreaTree = flatAreas;
        ViewBag.DynamicFields = dynFields;
        ViewBag.Provinces = dbProvinces.Count > 0 ? dbProvinces.Select(p => (p.ProvinceCode, p.ProvinceName)).ToArray() : Provinces;
        ViewBag.Districts = dbDistricts.Count > 0 ? dbDistricts.Select(d => (d.DistrictCode, d.ProvinceCode, d.DistrictName)).ToArray() : Districts;
        ViewBag.Wards = dbWards.Count > 0 ? dbWards.Select(w => (w.WardCode, w.DistrictCode, w.WardName)).ToArray() : Wards;
        ViewBag.GovIdTypes = dbGovIdTypes.Count > 0 ? dbGovIdTypes.Select(g => (g.GovIdType, g.GovIdTypeName)).ToArray() : GovIdTypes;
    }

    /// <summary>Wave 1 — Màn 4: Thông tin chính khách hàng (port 1:1 MainInformation.cshtml — Mst_Customer).</summary>
    [HttpGet("MainInformation/{id:int?}")]
    public async Task<IActionResult> MainInformation(int? id)
    {
        await LoadMasterViewBagAsync();
        Customer model;
        if (id.HasValue && id.Value > 0)
        {
            var found = await db.Customers.FirstOrDefaultAsync(c => c.Id == id.Value);
            if (found == null) return NotFound();
            model = found;
            ViewBag.ViewMode = "update";
        }
        else
        {
            model = new Customer
            {
                CustomerType = "CANHAN",
                CustomerGender = "MALE",
                FlagEndUser = "1",
                FlagActive = "1",
                NetworkNntFullName = "Demo PIM"
            };
            ViewBag.ViewMode = "create";
        }
        return View("~/Views/Mst_Customer/MainInformation.cshtml", model);
    }

    /// <summary>Wave 1 — Màn 5: Danh sách khách hàng (port 1:1 BindDataMst_Customer.cshtml — Mst_Customer).</summary>
    [HttpGet("BindDataMst_Customer")]
    [HttpGet("")]
    public async Task<IActionResult> BindDataMst_Customer(
        string[]? customerType,
        string? customerName,
        string[]? customerGrpCode,
        string[]? customerSourceCode,
        string? customerMobilePhone,
        string? contactEmail,
        string? flagDealer,
        string? flagSupplier,
        string? flagShipper,
        string? flagEndUser,
        string? flagBank,
        string? flagInsurrance,
        int page = 0,
        int recordCount = 20)
    {
        if (recordCount <= 0) recordCount = 20;
        if (page < 0) page = 0;

        var ctJoined = customerType is { Length: > 0 } ? string.Join(",", customerType.Where(s => !string.IsNullOrWhiteSpace(s))) : null;
        var grpJoined = customerGrpCode is { Length: > 0 } ? string.Join(",", customerGrpCode.Where(s => !string.IsNullOrWhiteSpace(s))) : null;
        var srcJoined = customerSourceCode is { Length: > 0 } ? string.Join(",", customerSourceCode.Where(s => !string.IsNullOrWhiteSpace(s))) : null;

        var query = db.Customers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(customerName))
        {
            var pat = $"%{customerName.Trim()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.CustomerName, pat) ||
                EF.Functions.Like(c.CustomerCode, pat));
        }
        if (!string.IsNullOrWhiteSpace(ctJoined))
        {
            var cts = ctJoined.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cts.Length > 0) query = query.Where(c => cts.Contains(c.CustomerType));
        }
        if (!string.IsNullOrWhiteSpace(srcJoined))
        {
            var srcs = srcJoined.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        if (flagDealer == "1") query = query.Where(c => c.FlagDealer == "1");
        if (flagSupplier == "1") query = query.Where(c => c.FlagSupplier == "1");
        if (flagShipper == "1") query = query.Where(c => c.FlagShipper == "1");
        if (flagEndUser == "1") query = query.Where(c => c.FlagEndUser == "1");
        if (flagBank == "1") query = query.Where(c => c.FlagBank == "1");
        if (flagInsurrance == "1") query = query.Where(c => c.FlagInsurrance == "1");

        List<Customer> filtered;
        if (!string.IsNullOrWhiteSpace(grpJoined))
        {
            var grps = grpJoined.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (grps.Length == 1)
            {
                var gpat = $"%{grps[0]}%";
                filtered = await query.Where(c => c.CustomerGrpCode != null && EF.Functions.Like(c.CustomerGrpCode, gpat))
                    .OrderBy(c => c.CustomerCode).ToListAsync();
            }
            else
            {
                var allRows = await query.OrderBy(c => c.CustomerCode).ToListAsync();
                filtered = allRows.Where(c => !string.IsNullOrWhiteSpace(c.CustomerGrpCode) &&
                    grps.Any(g => c.CustomerGrpCode!.Contains(g, StringComparison.OrdinalIgnoreCase))).ToList();
            }
        }
        else
        {
            filtered = await query.OrderBy(c => c.CustomerCode).ToListAsync();
        }

        var totalItems = filtered.Count;
        var totalPages = (int)Math.Ceiling(totalItems / (double)recordCount);
        var items = filtered.Skip(page * recordCount).Take(recordCount).ToList();

        await LoadMasterViewBagAsync();
        ViewBag.PageCur = page;
        ViewBag.RecordCount = recordCount;
        ViewBag.TotalItems = totalItems;
        ViewBag.TotalPages = totalPages;
        ViewBag.CustomerName = customerName;
        ViewBag.CustomerType = ctJoined;
        ViewBag.CustomerGrpCode = grpJoined;
        ViewBag.CustomerSourceCode = srcJoined;
        ViewBag.CustomerMobilePhone = customerMobilePhone;
        ViewBag.ContactEmail = contactEmail;
        ViewBag.FlagDealer = flagDealer;
        ViewBag.FlagSupplier = flagSupplier;
        ViewBag.FlagShipper = flagShipper;
        ViewBag.FlagEndUser = flagEndUser;
        ViewBag.FlagBank = flagBank;
        ViewBag.FlagInsurrance = flagInsurrance;

        return View("~/Views/Mst_Customer/BindDataMst_Customer.cshtml", items);
    }

    /// <summary>Wave 2 — Màn 2: Thông tin bổ sung khách hàng (port 1:1 AdditionalInformation.cshtml — Mst_Customer).</summary>
    [HttpGet("AdditionalInformation/{id:int?}")]
    public async Task<IActionResult> AdditionalInformation(int? id)
    {
        await LoadMasterViewBagAsync();
        var allCustomers = await db.Customers.OrderBy(c => c.CustomerCode).ToListAsync();
        ViewBag.AllCustomers = allCustomers;

        Customer model;
        if (id.HasValue && id.Value > 0)
        {
            var found = allCustomers.FirstOrDefault(c => c.Id == id.Value);
            if (found == null) return NotFound();
            model = found;
        }
        else
        {
            model = allCustomers.FirstOrDefault() ?? new Customer { CustomerType = "TOCHUC", FlagActive = "1" };
        }
        return View("~/Views/Mst_Customer/AdditionalInformation.cshtml", model);
    }

    /// <summary>Wave 2 — Màn 3: Trung tâm Modal danh mục &amp; kiểm tra khách hàng (port 1:1 Modals.cshtml — Mst_Customer).</summary>
    [HttpGet("Modals")]
    public async Task<IActionResult> Modals()
    {
        await LoadMasterViewBagAsync();
        ViewBag.DbCustomerGroups = await db.CustomerGroups.OrderBy(g => g.CustomerGrpCode).ToListAsync();
        ViewBag.DbCustomerSources = await db.CustomerSources.OrderBy(s => s.CustomerSourceCode).ToListAsync();
        ViewBag.DbDynamicFields = await db.CustomerDynamicFields.OrderBy(f => f.Code).ToListAsync();
        return View("~/Views/Mst_Customer/Modals.cshtml");
    }

    /// <summary>Wave 3 — Màn 2: Tạo mới khách hàng đầy đủ 2 tab + Customer_Check (port 1:1 Create.cshtml — Mst_Customer).</summary>
    [HttpGet("Create")]
    public async Task<IActionResult> Create()
    {
        await LoadMasterViewBagAsync();
        var model = new Customer
        {
            CustomerType = "CANHAN",
            CustomerGender = "MALE",
            FlagEndUser = "1",
            FlagActive = "1",
            NetworkNntFullName = "Demo PIM"
        };
        return View("~/Views/Mst_Customer/Create.cshtml", model);
    }

    /// <summary>Wave 3 — Màn 3: Cập nhật khách hàng đầy đủ 2 tab + chế độ View/Edit (port 1:1 Update.cshtml — Mst_Customer).</summary>
    [HttpGet("Update/{id:int?}")]
    public async Task<IActionResult> Update(int? id, [FromQuery] string? customercode, [FromQuery] string? flagexsist)
    {
        await LoadMasterViewBagAsync();
        var allCustomers = await db.Customers.OrderBy(c => c.CustomerCode).ToListAsync();
        ViewBag.AllCustomers = allCustomers;
        ViewBag.FlagExsist = flagexsist == "1";

        Customer? model;
        if (id.HasValue && id.Value > 0)
        {
            model = allCustomers.FirstOrDefault(c => c.Id == id.Value);
            if (model == null) return NotFound();
        }
        else if (!string.IsNullOrWhiteSpace(customercode))
        {
            model = allCustomers.FirstOrDefault(c =>
                c.CustomerCode.Equals(customercode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (model == null) return NotFound();
        }
        else
        {
            model = allCustomers.FirstOrDefault() ?? new Customer { CustomerType = "CANHAN", FlagActive = "1" };
        }

        return View("~/Views/Mst_Customer/Update.cshtml", model);
    }
}
