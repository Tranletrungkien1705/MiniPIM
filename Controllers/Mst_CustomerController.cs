using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;

namespace MiniPIM.Controllers;

/// <summary>
/// Port 1:1 cụm màn hình Mst_Customer từ 2019.4.ProductCenter:
/// - MainInformation.cshtml (Thông tin chính khách hàng — Tạo / Sửa)
/// - BindDataMst_Customer.cshtml (Lưới danh sách khách hàng 33 cột)
/// </summary>
[Route("Mst_Customer")]
public class Mst_CustomerController(AppDbContext db) : Controller
{
    private static readonly (string Code, string Name)[] CustomerTypes =
    [
        ("CANHAN", "Cá nhân"),
        ("TOCHUC", "Tổ chức")
    ];

    private static readonly (string Code, string Name)[] CustomerGroups =
    [
        ("VIP", "Khách VIP"),
        ("DAILY", "Đại lý cấp 1"),
        ("NCC", "Nhà cung cấp chính hãng"),
        ("LE", "Khách hàng lẻ"),
        ("DOITAC", "Đối tác vận chuyển"),
        ("BAOHIEM", "Đối tác Bảo hiểm")
    ];

    private static readonly (string Code, string Name)[] CustomerSources =
    [
        ("TRUCTIEP", "Kinh doanh trực tiếp"),
        ("DOITAC", "Đối tác chiến lược"),
        ("WEBSITE", "Website / Online"),
        ("GIOITHIEU", "Giới thiệu"),
        ("HOTLINE", "Tổng đài / Hotline")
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

    private static readonly (string Code, string Name)[] Areas =
    [
        ("MB", "Miền Bắc"),
        ("MT", "Miền Trung"),
        ("MN", "Miền Nam")
    ];

    private static readonly (string Code, string Name)[] GovIdTypes =
    [
        ("CCCD", "Căn cước công dân"),
        ("CMND", "Chứng minh nhân dân"),
        ("DKKD", "Giấy ĐKKD"),
        ("HC", "Hộ chiếu")
    ];

    private void LoadMasterViewBag()
    {
        ViewBag.CustomerTypes = CustomerTypes;
        ViewBag.CustomerGroups = CustomerGroups;
        ViewBag.CustomerSources = CustomerSources;
        ViewBag.Provinces = Provinces;
        ViewBag.Districts = Districts;
        ViewBag.Wards = Wards;
        ViewBag.Areas = Areas;
        ViewBag.GovIdTypes = GovIdTypes;
    }

    /// <summary>Màn 4: Thông tin chính khách hàng (port 1:1 MainInformation.cshtml — Mst_Customer).</summary>
    [HttpGet("MainInformation/{id:int?}")]
    public async Task<IActionResult> MainInformation(int? id)
    {
        LoadMasterViewBag();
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

    /// <summary>Màn 5: Danh sách khách hàng (port 1:1 BindDataMst_Customer.cshtml — Mst_Customer).</summary>
    [HttpGet("BindDataMst_Customer")]
    [HttpGet("")]
    public async Task<IActionResult> BindDataMst_Customer(
        string? customerName,
        string? customerType,
        string? customerGrpCode,
        string? customerSourceCode,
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

        var query = db.Customers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(customerName))
        {
            var pat = $"%{customerName.Trim()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.CustomerName, pat) ||
                EF.Functions.Like(c.CustomerCode, pat));
        }
        if (!string.IsNullOrWhiteSpace(customerType))
            query = query.Where(c => c.CustomerType == customerType.Trim());
        if (!string.IsNullOrWhiteSpace(customerGrpCode))
        {
            var gpat = $"%{customerGrpCode.Trim()}%";
            query = query.Where(c => c.CustomerGrpCode != null && EF.Functions.Like(c.CustomerGrpCode, gpat));
        }
        if (!string.IsNullOrWhiteSpace(customerSourceCode))
            query = query.Where(c => c.CustomerSourceCode == customerSourceCode.Trim());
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

        var totalItems = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalItems / (double)recordCount);
        var items = await query.OrderBy(c => c.CustomerCode).Skip(page * recordCount).Take(recordCount).ToListAsync();

        LoadMasterViewBag();
        ViewBag.PageCur = page;
        ViewBag.RecordCount = recordCount;
        ViewBag.TotalItems = totalItems;
        ViewBag.TotalPages = totalPages;
        ViewBag.CustomerName = customerName;
        ViewBag.CustomerType = customerType;
        ViewBag.CustomerGrpCode = customerGrpCode;
        ViewBag.CustomerSourceCode = customerSourceCode;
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
}
