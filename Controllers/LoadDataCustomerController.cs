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
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        if (!string.IsNullOrWhiteSpace(provinceCode))
        {
            var rows = await db.MstDistricts
                .Where(d => d.FlagActive == "1" && d.ProvinceCode == provinceCode.Trim())
                .OrderBy(d => d.DistrictCode)
                .ToListAsync();
            foreach (var d in rows)
            {
                var c = System.Net.WebUtility.HtmlEncode(d.DistrictCode);
                var pc = System.Net.WebUtility.HtmlEncode(d.ProvinceCode);
                var n = System.Net.WebUtility.HtmlEncode(d.DistrictName);
                var sel = string.Equals(d.DistrictCode, districtCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
                sb.Append($"<option value=\"{c}\" provincecode=\"{pc}\" desc=\"{n}\"{sel}>{n}</option>");
            }
        }
        sb.Append("</optgroup>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Trả danh sách Phường/Xã theo Quận/Huyện (cascading cho Create/Update KH).</summary>
    [HttpGet("LoadMst_WardOptions")]
    [HttpPost("LoadMst_WardOptions")]
    public async Task<IActionResult> LoadMst_WardOptions(string? provinceCode, string? districtCode, string? wardCode)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<option value=\"\">&nbsp;</option>");
        if (!string.IsNullOrWhiteSpace(provinceCode) && !string.IsNullOrWhiteSpace(districtCode))
        {
            var rows = await db.MstWards
                .Where(w => w.FlagActive == "1" && w.ProvinceCode == provinceCode.Trim() && w.DistrictCode == districtCode.Trim())
                .OrderBy(w => w.WardCode)
                .ToListAsync();
            foreach (var w in rows)
            {
                var c = System.Net.WebUtility.HtmlEncode(w.WardCode);
                var n = System.Net.WebUtility.HtmlEncode(w.WardName);
                var sel = string.Equals(w.WardCode, wardCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
                sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
            }
        }
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    // ==================== Wave 4 — 5 màn LoadDataCustomer còn lại ====================

    /// <summary>Wave 4 — Màn 1: Tra cứu &amp; quản trị Nhóm khách hàng (port 1:1 LoadMst_CustomerGroup.cshtml — Mst_CustomerGroup).</summary>
    [HttpGet("LoadMst_CustomerGroup")]
    public async Task<IActionResult> LoadMst_CustomerGroup(string? q, string? flagActive, string? customerGrpCode)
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

        var items = await query.OrderBy(g => g.CustomerGrpCode).ToListAsync();
        var custGrpCsvs = await db.Customers.Where(c => c.CustomerGrpCode != null && c.CustomerGrpCode != "")
            .Select(c => c.CustomerGrpCode!).ToListAsync();
        var custCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var csv in custGrpCsvs)
        {
            foreach (var code in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase))
                custCounts[code] = custCounts.GetValueOrDefault(code, 0) + 1;
        }

        ViewBag.Q = q;
        ViewBag.FlagActive = flagActive;
        ViewBag.CustomerGrpCode = customerGrpCode ?? "";
        ViewBag.CustCounts = custCounts;
        ViewBag.AllGroups = await db.CustomerGroups.Where(g => g.FlagActive == "1").OrderBy(g => g.CustomerGrpCode).ToListAsync();
        return View("~/Views/LoadDataCustomer/LoadMst_CustomerGroup.cshtml", items);
    }

    /// <summary>Trả mảnh HTML &lt;optgroup&gt; theo LoadMst_CustomerGroup.cshtml:7-33 (hỗ trợ multi-select CSV).</summary>
    [HttpGet("LoadMst_CustomerGroupOptions")]
    [HttpPost("LoadMst_CustomerGroupOptions")]
    public async Task<IActionResult> LoadMst_CustomerGroupOptions(string? customerGrpCode)
    {
        var rows = await db.CustomerGroups.Where(g => g.FlagActive == "1").OrderBy(g => g.CustomerGrpCode).ToListAsync();
        var selectedSet = new HashSet<string>(
            (customerGrpCode ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);

        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\">");
        foreach (var g in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(g.CustomerGrpCode);
            var n = System.Net.WebUtility.HtmlEncode(g.CustomerGrpName);
            var sel = selectedSet.Contains(g.CustomerGrpCode) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        sb.Append("</optgroup><option value=\"ADDDATA\">Thêm</option>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Wave 4 — Màn 2: Tra cứu &amp; quản trị Nguồn khách hàng (port 1:1 LoadMst_CustomerSource.cshtml — Mst_CustomerSource).</summary>
    [HttpGet("LoadMst_CustomerSource")]
    public async Task<IActionResult> LoadMst_CustomerSource(string? q, string? flagActive, string? customerSourceCode)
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

        var items = await query.OrderBy(s => s.CustomerSourceCode).ToListAsync();
        var custCounts = await db.Customers
            .Where(c => c.CustomerSourceCode != null && c.CustomerSourceCode != "")
            .GroupBy(c => c.CustomerSourceCode!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);

        ViewBag.Q = q;
        ViewBag.FlagActive = flagActive;
        ViewBag.CustomerSourceCode = customerSourceCode ?? "";
        ViewBag.CustCounts = custCounts;
        return View("~/Views/LoadDataCustomer/LoadMst_CustomerSource.cshtml", items);
    }

    /// <summary>Trả mảnh HTML &lt;optgroup&gt; theo LoadMst_CustomerSource.cshtml:7-20.</summary>
    [HttpGet("LoadMst_CustomerSourceOptions")]
    [HttpPost("LoadMst_CustomerSourceOptions")]
    public async Task<IActionResult> LoadMst_CustomerSourceOptions(string? customerSourceCode)
    {
        var rows = await db.CustomerSources.Where(s => s.FlagActive == "1").OrderBy(s => s.CustomerSourceCode).ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        foreach (var s in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(s.CustomerSourceCode);
            var n = System.Net.WebUtility.HtmlEncode(s.CustomerSourceName);
            var sel = string.Equals(s.CustomerSourceCode, customerSourceCode, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        sb.Append("</optgroup><option value=\"ADDDATA\">Thêm</option>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Wave 4 — Màn 3: Tra cứu &amp; quản trị Quận/Huyện (port 1:1 LoadMst_District.cshtml — Mst_District).</summary>
    [HttpGet("LoadMst_District")]
    public async Task<IActionResult> LoadMst_District(string? q, string? provinceCode, string? flagActive, string? districtCode)
    {
        var query = db.MstDistricts.AsQueryable();
        if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(d => d.ProvinceCode == provinceCode.Trim());
        if (flagActive is "1" or "0") query = query.Where(d => d.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(d =>
                EF.Functions.Like(d.DistrictCode, pat) ||
                EF.Functions.Like(d.DistrictName, pat) ||
                EF.Functions.Like(d.ProvinceCode, pat));
        }

        var items = await query.OrderBy(d => d.ProvinceCode).ThenBy(d => d.DistrictCode).ToListAsync();
        var provinces = await db.MstProvinces.OrderBy(p => p.ProvinceCode).ToListAsync();
        var wardCounts = await db.MstWards.GroupBy(w => w.DistrictCode)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);

        ViewBag.Q = q;
        ViewBag.ProvinceCode = provinceCode ?? "";
        ViewBag.FlagActive = flagActive;
        ViewBag.DistrictCode = districtCode ?? "";
        ViewBag.Provinces = provinces;
        ViewBag.ProvinceNames = provinces.ToDictionary(p => p.ProvinceCode, p => p.ProvinceName, StringComparer.OrdinalIgnoreCase);
        ViewBag.WardCounts = wardCounts;
        return View("~/Views/LoadDataCustomer/LoadMst_District.cshtml", items);
    }

    /// <summary>Wave 4 — Màn 4: Tra cứu &amp; quản trị Loại giấy tờ (port 1:1 LoadMst_GovIDType.cshtml — Mst_GovIDType).</summary>
    [HttpGet("LoadMst_GovIDType")]
    public async Task<IActionResult> LoadMst_GovIDType(string? q, string? flagActive, string? govIdType)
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

        var items = await query.OrderBy(g => g.GovIdType).ToListAsync();
        var custCounts = await db.Customers
            .Where(c => c.GovIdType != null && c.GovIdType != "")
            .GroupBy(c => c.GovIdType!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Code, x => x.Count, StringComparer.OrdinalIgnoreCase);

        ViewBag.Q = q;
        ViewBag.FlagActive = flagActive;
        ViewBag.GovIdType = govIdType ?? "";
        ViewBag.CustCounts = custCounts;
        return View("~/Views/LoadDataCustomer/LoadMst_GovIDType.cshtml", items);
    }

    /// <summary>Trả mảnh HTML &lt;optgroup&gt; theo LoadMst_GovIDType.cshtml:7-19.</summary>
    [HttpGet("LoadMst_GovIDTypeOptions")]
    [HttpPost("LoadMst_GovIDTypeOptions")]
    public async Task<IActionResult> LoadMst_GovIDTypeOptions(string? govIdType)
    {
        var rows = await db.MstGovIdTypes.Where(g => g.FlagActive == "1").OrderBy(g => g.GovIdType).ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.Append("<optgroup label=\"\"><option value=\"\">&nbsp;</option>");
        foreach (var g in rows)
        {
            var c = System.Net.WebUtility.HtmlEncode(g.GovIdType);
            var n = System.Net.WebUtility.HtmlEncode(g.GovIdTypeName);
            var sel = string.Equals(g.GovIdType, govIdType, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
            sb.Append($"<option value=\"{c}\" desc=\"{n}\"{sel}>{n}</option>");
        }
        sb.Append("</optgroup><option value=\"ADDDATA\"></option>");
        return Content(sb.ToString(), "text/html; charset=utf-8");
    }

    /// <summary>Wave 4 — Màn 5: Tra cứu &amp; quản trị Phường/Xã (port 1:1 LoadMst_Ward.cshtml — Mst_Ward).</summary>
    [HttpGet("LoadMst_Ward")]
    public async Task<IActionResult> LoadMst_Ward(string? q, string? provinceCode, string? districtCode, string? flagActive, string? wardCode)
    {
        var query = db.MstWards.AsQueryable();
        if (!string.IsNullOrWhiteSpace(provinceCode)) query = query.Where(w => w.ProvinceCode == provinceCode.Trim());
        if (!string.IsNullOrWhiteSpace(districtCode)) query = query.Where(w => w.DistrictCode == districtCode.Trim());
        if (flagActive is "1" or "0") query = query.Where(w => w.FlagActive == flagActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(w =>
                EF.Functions.Like(w.WardCode, pat) ||
                EF.Functions.Like(w.WardName, pat) ||
                EF.Functions.Like(w.DistrictCode, pat) ||
                EF.Functions.Like(w.ProvinceCode, pat));
        }

        var items = await query.OrderBy(w => w.ProvinceCode).ThenBy(w => w.DistrictCode).ThenBy(w => w.WardCode).ToListAsync();
        var provinces = await db.MstProvinces.OrderBy(p => p.ProvinceCode).ToListAsync();
        var districts = await db.MstDistricts.OrderBy(d => d.DistrictCode).ToListAsync();

        ViewBag.Q = q;
        ViewBag.ProvinceCode = provinceCode ?? "";
        ViewBag.DistrictCode = districtCode ?? "";
        ViewBag.FlagActive = flagActive;
        ViewBag.WardCode = wardCode ?? "";
        ViewBag.Provinces = provinces;
        ViewBag.Districts = districts;
        ViewBag.ProvinceNames = provinces.ToDictionary(p => p.ProvinceCode, p => p.ProvinceName, StringComparer.OrdinalIgnoreCase);
        ViewBag.DistrictNames = districts.ToDictionary(d => d.DistrictCode, d => d.DistrictName, StringComparer.OrdinalIgnoreCase);
        return View("~/Views/LoadDataCustomer/LoadMst_Ward.cshtml", items);
    }
}
