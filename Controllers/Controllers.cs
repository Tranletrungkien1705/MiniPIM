using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

public class HomeController(IPlatformPortalService portalSvc) : Controller
{
    /// <summary>Phục vụ trực tiếp giao diện SPA React chính tại "/" (HTTP 200, không redirect /index.html).</summary>
    public IActionResult Index([FromServices] IWebHostEnvironment env)
        => PhysicalFile(Path.Combine(env.WebRootPath, "index.html"), "text/html; charset=utf-8");   // SPA React ở "/"

    /// <summary>Trang giới thiệu hệ thống (port 1:1 Views/Home/About.cshtml).</summary>
    public async Task<IActionResult> About() => View(await portalSvc.GetAboutAsync());

    /// <summary>Trang thông tin liên hệ &amp; hỗ trợ (port 1:1 Views/Home/Contact.cshtml).</summary>
    public IActionResult Contact() => View(portalSvc.GetContact());

    /// <summary>Cổng tra cứu Web API nghiệp vụ (port 1:1 ProductCenter.Biz.Web/Views/Home/Index.cshtml).</summary>
    public IActionResult BizIndex() => View(portalSvc.GetBizPortalIndex());
}

public class LegacyController(IProductService svc) : Controller
{
    public async Task<IActionResult> Index() { ViewBag.Dash = await svc.DashboardAsync(); return View("~/Views/Home/Index.cshtml"); }
}

public class ProductController(IProductService svc) : Controller
{
    public async Task<IActionResult> Index(string? q, int? groupId)
    {
        ViewBag.Q = q; ViewBag.GroupId = groupId; ViewBag.Groups = await svc.GroupsAsync();
        return View(await svc.ProductsAsync(q, groupId));
    }

    public async Task<IActionResult> Edit(int? id)
    {
        ViewBag.Groups = await svc.GroupsAsync();
        var p = id.HasValue ? await svc.GetAsync(id.Value) : new Product();
        if (p == null) return NotFound();
        return View(p);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string code, string name, int? groupId, string uom, string? barcode,
        decimal costPrice, decimal salePrice, string? description, ProductStatus status,
        string[]? attrName, string[]? attrValue, string[]? bomCode, string[]? bomName, decimal[]? bomQty, string[]? bomUom)
    {
        if (string.IsNullOrWhiteSpace(name)) { TempData["Error"] = "Cần tên sản phẩm."; return RedirectToAction(nameof(Edit), new { id = id > 0 ? id : (int?)null }); }
        var p = new Product { Id = id, Code = code ?? "", Name = name.Trim(), GroupId = groupId, Uom = string.IsNullOrWhiteSpace(uom) ? "cái" : uom,
            Barcode = barcode, CostPrice = costPrice, SalePrice = salePrice, Description = description, Status = status };
        var attrs = new List<ProductAttribute>();
        for (int i = 0; attrName != null && i < attrName.Length; i++)
            attrs.Add(new ProductAttribute { Name = attrName[i], Value = i < (attrValue?.Length ?? 0) ? attrValue![i] : "" });
        var bom = new List<BomLine>();
        for (int i = 0; bomName != null && i < bomName.Length; i++)
            bom.Add(new BomLine { ComponentCode = i < (bomCode?.Length ?? 0) ? bomCode![i] : "", ComponentName = bomName[i],
                Quantity = i < (bomQty?.Length ?? 0) ? bomQty![i] : 1, Uom = i < (bomUom?.Length ?? 0) ? bomUom![i] : "cái" });
        var newId = await svc.SaveProductAsync(p, attrs, bom);
        TempData["Success"] = "Đã lưu sản phẩm.";
        return RedirectToAction(nameof(Edit), new { id = newId });
    }
}

public class GroupController(IProductService svc) : Controller
{
    public async Task<IActionResult> Index() => View(await svc.GroupsAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string name, string? code)
    {
        if (string.IsNullOrWhiteSpace(name)) { TempData["Error"] = "Cần tên nhóm."; return RedirectToAction(nameof(Index)); }
        await svc.CreateGroupAsync(new ProductGroup { Name = name.Trim(), Code = code ?? "" });
        TempData["Success"] = "Đã tạo nhóm.";
        return RedirectToAction(nameof(Index));
    }
}

public class OrgController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var orgs = await db.Orgs.IgnoreQueryFilters().OrderBy(o => o.CreatedAt).ToListAsync();
        Request.Cookies.TryGetValue(TenantContext.CookieName, out var curKey);
        ViewBag.CurrentKey = curKey ?? TenantContext.DefaultApiKey;
        return View(orgs);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) { TempData["Error"] = "Cần tên tổ chức."; return RedirectToAction(nameof(Index)); }
        var org = new Org { Name = name.Trim(), ApiKey = "pim_" + Guid.NewGuid().ToString("N") };
        db.Orgs.Add(org); await db.SaveChangesAsync();
        SetCookies(org.ApiKey, org.Name);
        TempData["Success"] = $"Đã tạo & chuyển sang \"{org.Name}\".";
        return RedirectToAction("Index", "Home");
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Switch(string apiKey)
    {
        var org = await db.Orgs.IgnoreQueryFilters().FirstOrDefaultAsync(o => o.ApiKey == apiKey);
        if (org == null) { TempData["Error"] = "Không tìm thấy."; return RedirectToAction(nameof(Index)); }
        SetCookies(org.ApiKey, org.Name);
        return RedirectToAction("Index", "Home");
    }
    public IActionResult Reset()
    {
        Response.Cookies.Delete(TenantContext.CookieName); Response.Cookies.Delete("org_name");
        return RedirectToAction("Index", "Home");
    }
    private void SetCookies(string k, string n)
    {
        var o = new CookieOptions { IsEssential = true, Expires = DateTimeOffset.UtcNow.AddDays(30) };
        Response.Cookies.Append(TenantContext.CookieName, k, o); Response.Cookies.Append("org_name", n, o);
    }
}
