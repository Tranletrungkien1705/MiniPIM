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

    /// <summary>Wave 3 — Màn 6: Tra cứu &amp; quản trị Tỉnh/Thành phố (port 1:1 LoadMst_Province.cshtml — Mst_Province).</summary>
    [HttpGet("LoadMst_Province")]
    public async Task<IActionResult> LoadMst_Province(string? q, string? flagActive, string? provinceCode)
    {
        var query = db.MstProvinces.AsQueryable();
        if (flagActive is "1" or "0") query = query.Where(p => p.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.ProvinceCode, pat) || EF.Functions.Like(p.ProvinceName, pat));
        }

        var items = await query.OrderBy(p => p.ProvinceCode).ToListAsync();
        var distCounts = await db.MstDistricts.GroupBy(d => d.ProvinceCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);
        var wardCounts = await db.MstWards.GroupBy(w => w.ProvinceCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);

        ViewBag.Q = q;
        ViewBag.FlagActive = flagActive;
        ViewBag.ProvinceCode = provinceCode ?? "";
        ViewBag.DistCounts = distCounts;
        ViewBag.WardCounts = wardCounts;
        return View("~/Views/LoadDataCustomer/LoadMst_Province.cshtml", items);
    }

    /// <summary>Trả mảnh HTML &lt;optgroup&gt; theo LoadMst_Province.cshtml:6-18.</summary>
    [HttpGet("LoadMst_ProvinceOptions")]
    [HttpPost("LoadMst_ProvinceOptions")]
    public async Task<IActionResult> LoadMst_ProvinceOptions(string? provinceCode)
    {
        var rows = await db.MstProvinces.Where(p => p.FlagActive == "1").OrderBy(p => p.ProvinceCode).ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        foreach (var p in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(p.ProvinceCode);
            var n = System.Net.WebUtility.HtmlEncode(p.ProvinceName);
            var sel = string.Equals(p.ProvinceCode, provinceCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        sb.Append("</optgroup><option value=\"ADDDATA\"></option>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Trả danh sách Quận/Huyện theo Tỉnh/Thành phố (JSON + HTML cascading cho Create/Update KH).</summary>
    [HttpGet("LoadMst_DistrictOptions")]
    [HttpPost("LoadMst_DistrictOptions")]
    public async Task<IActionResult> LoadMst_DistrictOptions(string? provinceCode, string? districtCode)
    {
        var q = db.MstDistricts.Where(d => d.FlagActive == "1");
        if (!string.IsNullOrWhiteSpace(provinceCode)) q = q.Where(d => d.ProvinceCode == provinceCode.Trim());
        var rows = await q.OrderBy(d => d.DistrictCode).ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        foreach (var d in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(d.DistrictCode);
            var pc = System.Net.WebUtility.HtmlEncode(d.ProvinceCode);
            var n = System.Net.WebUtility.HtmlEncode(d.DistrictName);
            var sel = string.Equals(d.DistrictCode, districtCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" provincecode=\"{pc}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        sb.Append("</optgroup>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Trả danh sách Phường/Xã theo Quận/Huyện (cascading cho Create/Update KH).</summary>
    [HttpGet("LoadMst_WardOptions")]
    [HttpPost("LoadMst_WardOptions")]
    public async Task<IActionResult> LoadMst_WardOptions(string? provinceCode, string? districtCode, string? wardCode)
    {
        var q = db.MstWards.Where(w => w.FlagActive == "1");
        if (!string.IsNullOrWhiteSpace(provinceCode)) q = q.Where(w => w.ProvinceCode == provinceCode.Trim());
        if (!string.IsNullOrWhiteSpace(districtCode)) q = q.Where(w => w.DistrictCode == districtCode.Trim());
        var rows = await q.OrderBy(w => w.WardCode).ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.Append("<option value=\"\">&nbsp;</option>");
        foreach (var w in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(w.WardCode);
            var n = System.Net.WebUtility.HtmlEncode(w.WardName);
            var sel = string.Equals(w.WardCode, wardCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }
}
