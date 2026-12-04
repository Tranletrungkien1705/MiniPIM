using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// Port 1:1 cụm màn hình Mst_Product từ 2019.4.ProductCenter:
/// - ProductInformation.cshtml (Tạo mới hàng hóa)
/// - ProductInformation_Update.cshtml (Cập nhật hàng hóa)
/// - BindDataMst_Product.cshtml (Lưới danh sách hàng hóa)
/// </summary>
[Route("Mst_Product")]
public class Mst_ProductController(IProductService svc, AppDbContext db) : Controller
{
    private static readonly (string Code, string Name)[] ProductTypes =
    [
        ("PRODUCT", "Hàng hóa"),
        ("SERVICE", "Dịch vụ"),
        ("COMBO", "Combo")
    ];

    private static readonly (string Code, string Name)[] Brands =
    [
        ("MOBIS", "Hyundai Mobis"),
        ("CASTROL", "Castrol"),
        ("DENSO", "Denso"),
        ("GS", "GS Battery"),
        ("OSRAM", "Osram"),
        ("BREMBO", "Brembo"),
        ("GATES", "Gates"),
        ("MICHELIN", "Michelin")
    ];

    private static readonly (string Code, string Desc)[] VatRates =
    [
        ("VAT10", "VAT 10%"),
        ("VAT8", "VAT 8%"),
        ("VAT5", "VAT 5%"),
        ("VAT0", "VAT 0%"),
        ("KCT", "Không chịu thuế")
    ];

    private async Task LoadMasterViewBagAsync()
    {
        ViewBag.Groups = await svc.GroupsAsync();
        ViewBag.ProductTypes = ProductTypes;
        ViewBag.Brands = Brands;
        ViewBag.VatRates = VatRates;
    }

    /// <summary>Màn 1: Tạo mới hàng hóa (port 1:1 ProductInformation.cshtml — Mst_Product).</summary>
    [HttpGet("ProductInformation")]
    public async Task<IActionResult> ProductInformation()
    {
        await LoadMasterViewBagAsync();
        return View("~/Views/Mst_Product/ProductInformation.cshtml", new Product
        {
            ProductType = "PRODUCT",
            ProductLevelSys = "ROOTPRD",
            FlagSell = "1",
            FlagBuy = "1",
            VatRateCode = "VAT10",
            ValConvert = 1
        });
    }

    /// <summary>Màn 2: Cập nhật hàng hóa (port 1:1 ProductInformation_Update.cshtml — Mst_Product).</summary>
    [HttpGet("ProductInformation_Update/{id:int?}")]
    public async Task<IActionResult> ProductInformation_Update(int? id)
    {
        await LoadMasterViewBagAsync();
        Product? model = id.HasValue
            ? await svc.GetAsync(id.Value)
            : await db.Products.Include(p => p.Group).Include(p => p.Attributes).Include(p => p.Bom).Include(p => p.Units).OrderBy(p => p.Id).FirstOrDefaultAsync();

        if (model == null)
            return RedirectToAction(nameof(ProductInformation));

        ViewBag.SameTypeItems = await db.Products
            .Include(p => p.Group)
            .Where(p => p.Id != model.Id && p.GroupId == model.GroupId)
            .OrderBy(p => p.Code)
            .Take(20)
            .ToListAsync();

        return View("~/Views/Mst_Product/ProductInformation_Update.cshtml", model);
    }

    /// <summary>Màn 3: Danh sách hàng hóa (port 1:1 BindDataMst_Product.cshtml — Mst_Product).</summary>
    [HttpGet("BindDataMst_Product")]
    [HttpGet("")]
    public async Task<IActionResult> BindDataMst_Product(
        string? productCodeUserName,
        string? productGrpCode,
        string? ckbproduct,
        string? ckbservices,
        string? ckbcombo,
        string? flagactive,
        int page = 0,
        int recordCount = 20)
    {
        if (recordCount <= 0) recordCount = 20;
        if (page < 0) page = 0;

        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Units)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(productGrpCode))
            query = query.Where(p => p.Group != null && p.Group.Code == productGrpCode.Trim());

        var types = new List<string>();
        if (ckbproduct == "1") types.Add("PRODUCT");
        if (ckbservices == "1") types.Add("SERVICE");
        if (ckbcombo == "1") types.Add("COMBO");
        if (types.Count > 0)
            query = query.Where(p => types.Contains(p.ProductType));

        if (flagactive == "1") query = query.Where(p => p.Status == ProductStatus.Active);
        else if (flagactive == "0") query = query.Where(p => p.Status == ProductStatus.Inactive);

        if (!string.IsNullOrWhiteSpace(productCodeUserName))
        {
            var pat = $"%{productCodeUserName.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pat) ||
                EF.Functions.Like(p.Code, pat) ||
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)));
        }

        var totalItems = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalItems / (double)recordCount);
        var items = await query.OrderBy(p => p.Code).Skip(page * recordCount).Take(recordCount).ToListAsync();

        await LoadMasterViewBagAsync();
        ViewBag.PageCur = page;
        ViewBag.RecordCount = recordCount;
        ViewBag.TotalItems = totalItems;
        ViewBag.TotalPages = totalPages;
        ViewBag.Q = productCodeUserName;
        ViewBag.ProductGrpCode = productGrpCode;
        ViewBag.CkbProduct = ckbproduct;
        ViewBag.CkbServices = ckbservices;
        ViewBag.CkbCombo = ckbcombo;
        ViewBag.FlagActive = flagactive;

        return View("~/Views/Mst_Product/BindDataMst_Product.cshtml", items);
    }
}
