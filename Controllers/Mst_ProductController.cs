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
/// - LoadData.cshtml (Tải cây hàng hóa Base + L2PRD theo ProductCodeRoot)
/// - BindDataOrd_Ord_OrderPO.cshtml (Lưới đơn đặt hàng đại lý Ord_Ord_OrderPO)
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

        // Audit #4: Tab 4 Hàng hóa cùng loại lọc theo ProductCodeRoot (ProductInformation_Update.cshtml:775-788)
        var rootCode = string.IsNullOrWhiteSpace(model.ProductCodeRoot) ? model.Code : model.ProductCodeRoot;
        ViewBag.SameTypeItems = await db.Products
            .Include(p => p.Group)
            .Where(p => p.Id != model.Id && (p.ProductCodeRoot == rootCode || p.Code == rootCode))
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
        string? lstattribute,
        int page = 0,
        int recordCount = 20)
    {
        if (recordCount <= 0) recordCount = 20;
        if (page < 0) page = 0;

        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Units)
            .Include(p => p.Attributes)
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
        ViewBag.LstAttribute = lstattribute;

        return View("~/Views/Mst_Product/BindDataMst_Product.cshtml", items);
    }

    /// <summary>Wave 2 — Màn 1: Cây hàng hóa Base &amp; ĐVT L2PRD (port 1:1 LoadData.cshtml — Mst_Product).</summary>
    [HttpGet("LoadData/{prcode?}")]
    [HttpPost("LoadData")]
    public async Task<IActionResult> LoadData(string? prcode, string? idx = "0")
    {
        var all = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Units)
            .Include(p => p.Attributes)
            .OrderBy(p => p.Code)
            .ToListAsync();

        var selectedCode = prcode?.Trim();
        List<Product> baseItems;
        if (!string.IsNullOrWhiteSpace(selectedCode))
        {
            var hit = all.FirstOrDefault(p => p.Code == selectedCode || p.ProductCodeUser == selectedCode);
            var rootCode = hit?.ProductCodeRoot ?? selectedCode;
            baseItems = all.Where(p => p.Code == rootCode || p.ProductCodeRoot == rootCode).ToList();
        }
        else
        {
            baseItems = all;
        }

        ViewBag.Idx = string.IsNullOrWhiteSpace(idx) ? "0" : idx;
        ViewBag.SelectedPrCode = selectedCode ?? "";
        ViewBag.AllRootProducts = all.Where(p => p.ProductLevelSys == "ROOTPRD" || p.Code == p.ProductCodeRoot).ToList();
        return View("~/Views/Mst_Product/LoadData.cshtml", baseItems);
    }

    /// <summary>Wave 2 — Màn 4: Danh sách đơn đặt hàng PO (port 1:1 BindDataOrd_Ord_OrderPO.cshtml — Ord_Ord_OrderPO).</summary>
    [HttpGet("BindDataOrd_Ord_OrderPO")]
    public async Task<IActionResult> BindDataOrd_Ord_OrderPO(
        string? q,
        string? areaCode,
        string? ordStatus,
        int page = 0,
        int recordCount = 20)
    {
        if (recordCount <= 0) recordCount = 20;
        if (page < 0) page = 0;

        var query = db.OrderPos.AsQueryable();
        if (!string.IsNullOrWhiteSpace(areaCode))
            query = query.Where(o => o.AreaCode == areaCode.Trim());
        if (!string.IsNullOrWhiteSpace(ordStatus))
            query = query.Where(o => o.OrdStatus == ordStatus.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(o =>
                EF.Functions.Like(o.OrderPoNo, pat) ||
                (o.DealerSubName != null && EF.Functions.Like(o.DealerSubName, pat)) ||
                (o.AreaName != null && EF.Functions.Like(o.AreaName, pat)) ||
                (o.ProductName != null && EF.Functions.Like(o.ProductName, pat)));
        }

        var totalItems = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalItems / (double)recordCount);
        var items = await query.OrderByDescending(o => o.Id).Skip(page * recordCount).Take(recordCount).ToListAsync();

        var areas = ProductCenterBiz.BuildFlatAreaTree(await db.MstAreas.Where(a => a.FlagActive == "1").ToListAsync());
        ViewBag.Areas = areas;
        ViewBag.Dealers = await db.Customers.Where(c => c.FlagActive == "1").OrderBy(c => c.CustomerCode).ToListAsync();
        ViewBag.Products = await db.Products.OrderBy(p => p.Code).Take(50).ToListAsync();
        ViewBag.PageCur = page;
        ViewBag.RecordCount = recordCount;
        ViewBag.TotalItems = totalItems;
        ViewBag.TotalPages = totalPages;
        ViewBag.Q = q;
        ViewBag.AreaCode = areaCode;
        ViewBag.OrdStatus = ordStatus;

        return View("~/Views/Mst_Product/BindDataOrd_Ord_OrderPO.cshtml", items);
    }

    /// <summary>Wave 3 — Màn 1: Thành phần hàng hóa / Định mức BOM (port 1:1 ProductIngredient.cshtml — Prd_BOM).</summary>
    [HttpGet("ProductIngredient/{id:int?}")]
    public async Task<IActionResult> ProductIngredient(int? id)
    {
        await LoadMasterViewBagAsync();
        var allProducts = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Bom)
            .Include(p => p.Attributes)
            .OrderBy(p => p.Code)
            .ToListAsync();

        Product? model = id.HasValue && id.Value > 0
            ? allProducts.FirstOrDefault(p => p.Id == id.Value)
            : allProducts.FirstOrDefault(p => p.ProductType == "COMBO") ?? allProducts.FirstOrDefault();

        if (id.HasValue && id.Value > 0 && model == null)
            return NotFound();

        model ??= new Product { Code = "", Name = "", ProductType = "COMBO" };

        // Bảo đảm mỗi dòng BOM có đơn giá & tên hiển thị từ bảng Products nếu chưa lưu
        var prodMap = allProducts.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var b in model.Bom)
        {
            if (prodMap.TryGetValue(b.ComponentCode, out var cp))
            {
                if (string.IsNullOrWhiteSpace(b.ComponentCodeUser)) b.ComponentCodeUser = cp.ProductCodeUser ?? cp.Code;
                if (string.IsNullOrWhiteSpace(b.ComponentName)) b.ComponentName = cp.Name;
                if (b.UpBuy == 0) b.UpBuy = cp.CostPrice;
                if (b.UpSell == 0) b.UpSell = cp.SalePrice;
            }
        }

        ViewBag.AllProducts = allProducts;
        ViewBag.AttrNames = await db.Attributes.Select(a => a.Name).Distinct().OrderBy(n => n).ToListAsync();
        return View("~/Views/Mst_Product/ProductIngredient.cshtml", model);
    }

    /// <summary>Wave 3 — Màn 4: Tìm kiếm hàng hóa thành phần (port 1:1 SearchProduct.cshtml — Mst_Product).</summary>
    [HttpGet("SearchProduct")]
    public async Task<IActionResult> SearchProduct(
        string? productCodeUserName,
        string? productGrpCode,
        string? ckbproduct,
        string? ckbservices,
        string? ckbcombo,
        string? lstattribute,
        int? targetProductId)
    {
        var query = db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Where(p => p.Status == ProductStatus.Active)
            .AsQueryable();

        if (targetProductId.HasValue && targetProductId.Value > 0)
            query = query.Where(p => p.Id != targetProductId.Value);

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

        if (!string.IsNullOrWhiteSpace(productCodeUserName))
        {
            var pat = $"%{productCodeUserName.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pat) ||
                EF.Functions.Like(p.Code, pat) ||
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)));
        }

        var items = await query.OrderBy(p => p.Code).Take(100).ToListAsync();
        await LoadMasterViewBagAsync();
        ViewBag.Q = productCodeUserName;
        ViewBag.ProductGrpCode = productGrpCode;
        ViewBag.CkbProduct = ckbproduct;
        ViewBag.CkbServices = ckbservices;
        ViewBag.CkbCombo = ckbcombo;
        ViewBag.LstAttribute = lstattribute;
        ViewBag.TargetProductId = targetProductId;
        ViewBag.AttrNames = await db.Attributes.Select(a => a.Name).Distinct().OrderBy(n => n).ToListAsync();
        return View("~/Views/Mst_Product/SearchProduct.cshtml", items);
    }

    /// <summary>Wave 3 — Màn 5: Thông tin khác &amp; mô tả chi tiết sản phẩm (port 1:1 ProductOtherInformation.cshtml — Mst_Product).</summary>
    [HttpGet("ProductOtherInformation/{id:int?}")]
    public async Task<IActionResult> ProductOtherInformation(int? id)
    {
        await LoadMasterViewBagAsync();
        var allProducts = await db.Products.Include(p => p.Group).Include(p => p.Units).OrderBy(p => p.Code).ToListAsync();
        Product? model = id.HasValue && id.Value > 0
            ? allProducts.FirstOrDefault(p => p.Id == id.Value)
            : allProducts.FirstOrDefault();

        if (id.HasValue && id.Value > 0 && model == null)
            return NotFound();

        model ??= new Product { Code = "", Name = "" };
        ViewBag.AllProducts = allProducts;
        return View("~/Views/Mst_Product/ProductOtherInformation.cshtml", model);
    }

    /// <summary>
    /// Wave 4 — Màn 6: Tra cứu thành phần BOM khi autocomplete (port 1:1 GetBOM.cshtml / Mst_ProductController.GetBOM:1068).
    /// - GET HTML: hiển thị giao diện tra cứu BOM (có nhãn port 1:1 GetBOM.cshtml — Prd_BOM).
    /// - POST / GET ?format=json: trả JSON { Data = [...] } khớp hành vi nguồn ProductCenter.
    /// </summary>
    [HttpGet("GetBOM")]
    public async Task<IActionResult> GetBOM(string? prdid, int? id, string? format)
    {
        var kw = (prdid ?? "").Trim();
        var allProducts = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .ToListAsync();

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase)
            || Request.Headers["X-Requested-With"] == "XMLHttpRequest")
        {
            return Json(new { Data = BuildGetBomPayload(allProducts, kw, id) });
        }

        Product? model = null;
        if (id.HasValue && id.Value > 0)
            model = allProducts.FirstOrDefault(p => p.Id == id.Value);
        else if (!string.IsNullOrWhiteSpace(kw))
            model = allProducts.FirstOrDefault(p =>
                p.Code.Equals(kw, StringComparison.OrdinalIgnoreCase) ||
                (p.ProductCodeUser != null && p.ProductCodeUser.Equals(kw, StringComparison.OrdinalIgnoreCase)) ||
                p.Name.Contains(kw, StringComparison.OrdinalIgnoreCase));
        else
            model = allProducts.FirstOrDefault(p => p.Bom.Count > 0) ?? allProducts.FirstOrDefault();

        model ??= new Product { Code = "", Name = "", ProductType = "COMBO" };
        var prodMap = allProducts.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        foreach (var b in model.Bom)
        {
            if (prodMap.TryGetValue(b.ComponentCode, out var cp))
            {
                if (string.IsNullOrWhiteSpace(b.ComponentCodeUser)) b.ComponentCodeUser = cp.ProductCodeUser ?? cp.Code;
                if (string.IsNullOrWhiteSpace(b.ComponentName)) b.ComponentName = cp.Name;
                if (b.UpBuy == 0) b.UpBuy = cp.CostPrice;
                if (b.UpSell == 0) b.UpSell = cp.SalePrice;
            }
        }

        ViewBag.PrdId = kw;
        ViewBag.AllProducts = allProducts;
        return View("~/Views/Mst_Product/GetBOM.cshtml", model);
    }

    [HttpPost("GetBOM")]
    public async Task<IActionResult> GetBOMPost([FromForm] string prdid = "", [FromQuery] int? id = null)
    {
        var allProducts = await db.Products
            .Include(p => p.Group)
            .Include(p => p.Bom)
            .OrderBy(p => p.Code)
            .ToListAsync();
        return Json(new { Data = BuildGetBomPayload(allProducts, (prdid ?? "").Trim(), id) });
    }

    private static object BuildGetBomPayload(List<Product> allProducts, string kw, int? id)
    {
        var prodMap = allProducts.ToDictionary(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
        IEnumerable<Product> matched = allProducts.Where(p => p.Status == ProductStatus.Active);
        if (id.HasValue && id.Value > 0)
            matched = matched.Where(p => p.Id == id.Value);
        else if (!string.IsNullOrWhiteSpace(kw))
            matched = matched.Where(p =>
                p.Code.Equals(kw, StringComparison.OrdinalIgnoreCase) ||
                (p.ProductCodeUser != null && p.ProductCodeUser.Equals(kw, StringComparison.OrdinalIgnoreCase)) ||
                p.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (p.ProductCodeUser != null && p.ProductCodeUser.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                p.Name.Contains(kw, StringComparison.OrdinalIgnoreCase));

        return matched.Take(20).Select(p =>
        {
            var lstBom = p.Bom.Select(b =>
            {
                prodMap.TryGetValue(b.ComponentCode, out var cp);
                var upBuy = b.UpBuy > 0 ? b.UpBuy : (cp?.CostPrice ?? 0);
                var upSell = b.UpSell > 0 ? b.UpSell : (cp?.SalePrice ?? 0);
                var (ab, asell) = ProductCenterBiz.ComputeBomAmounts(b.Quantity, upBuy, upSell);
                return new
                {
                    ProductCode = b.ComponentCode,
                    ProductCodeUser = b.ComponentCodeUser ?? cp?.ProductCodeUser ?? b.ComponentCode,
                    ProductName = string.IsNullOrWhiteSpace(b.ComponentName) ? (cp?.Name ?? b.ComponentCode) : b.ComponentName,
                    Qty = b.Quantity,
                    UnitCode = b.Uom,
                    UPBuy = upBuy,
                    AmountBuy = ab,
                    UPSell = upSell,
                    AmountSell = asell,
                    ProductCodeParent = b.ProductCodeParent ?? p.Code,
                    b.FlagActive
                };
            }).ToList();

            return new
            {
                p.Id,
                ProductCode = p.Code,
                ProductCodeUser = p.ProductCodeUser ?? p.Code,
                ProductName = p.Name,
                p.ProductType,
                UnitCode = p.Uom,
                UPBuy = p.CostPrice,
                UPSell = p.SalePrice,
                QtyEffSt = p.QtyEffSt > 0 ? p.QtyEffSt : 1,
                Lst_Prd_BOM = lstBom
            };
        }).ToList();
    }
}
