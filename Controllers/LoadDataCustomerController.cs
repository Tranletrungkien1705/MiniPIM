using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

/// <summary>
/// Port 1:1 LoadDataCustomerController từ 2019.4.ProductCenter:
/// - LoadMst_Area.cshtml: Tra cứu &amp; quản trị địa bàn/khu vực khách hàng dạng cây phân cấp (Mst_AreaExt).
/// - LoadMst_AreaOptions: Render mảnh &lt;optgroup&gt; + &lt;option value="ADDDATA"&gt; cho select AreaCode.
/// </summary>
[Route("LoadDataCustomer")]
public class LoadDataCustomerController(AppDbContext db) : Controller
{
    /// <summary>Wave 2 — Màn 5: Tra cứu địa bàn/khu vực khách hàng (port 1:1 LoadMst_Area.cshtml — Mst_Area).</summary>
    [HttpGet("LoadMst_Area")]
    [HttpGet("")]
    public async Task<IActionResult> LoadMst_Area(string? q, string? parentCode, string? flagActive, string? areaCode)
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

        var filtered = await query.ToListAsync();
        var allActive = await db.MstAreas.Where(a => a.FlagActive == "1").ToListAsync();
        var flatTree = ProductCenterBiz.BuildFlatAreaTree(filtered);
        var allTree = ProductCenterBiz.BuildFlatAreaTree(allActive);

        ViewBag.Q = q;
        ViewBag.ParentCode = parentCode;
        ViewBag.FlagActive = flagActive;
        ViewBag.AreaCode = areaCode ?? "";
        ViewBag.AllAreaTree = allTree;

        return View("~/Views/LoadDataCustomer/LoadMst_Area.cshtml", flatTree);
    }

    /// <summary>Trả mảnh HTML &lt;optgroup&gt; theo đúng LoadMst_Area.cshtml:7-25 để nạp AJAX cho dropdown AreaCode.</summary>
    [HttpGet("LoadMst_AreaOptions")]
    [HttpPost("LoadMst_AreaOptions")]
    public async Task<IActionResult> LoadMst_AreaOptions(string? areaCode)
    {
        var allActive = await db.MstAreas.Where(a => a.FlagActive == "1").ToListAsync();
        var flatTree = ProductCenterBiz.BuildFlatAreaTree(allActive);
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        foreach (var item in flatTree)
        {
            var c = System.Net.WebUtility.HtmlEncode(item.Area.AreaCode);
            var t = System.Net.WebUtility.HtmlEncode(item.HlevelTitle);
            var sel = string.Equals(item.Area.AreaCode, areaCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" area-level=\"{item.Area.AreaLevel}\" desc=\"{t}\"{sel}>{t}</option>");
        }
        sb.Append("</optgroup><option value=\"ADDDATA\">Thêm</option>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }
}
