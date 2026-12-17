using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniPIM.Services;

namespace MiniPIM.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/export")]
public class ExportController(IPimExportService svc) : ControllerBase
{
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PdfMime = "application/pdf";

    [HttpGet("pim.xlsx")]
    public async Task<IActionResult> ExportPimExcel()
    {
        var bytes = await svc.ExportPimExcelAsync();
        return File(bytes, XlsxMime, $"MiniPIM-Catalog-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet("pim.pdf")]
    public async Task<IActionResult> ExportPimPdf()
    {
        var bytes = await svc.ExportPimPdfAsync();
        return File(bytes, PdfMime, $"MiniPIM-Catalog-{DateTime.Now:yyyyMMdd}.pdf");
    }

    [HttpGet("products/{id:int}/spec.pdf")]
    public async Task<IActionResult> ExportProductSpecPdf(int id)
    {
        var bytes = await svc.ExportProductSpecPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy sản phẩm." });
        return File(bytes, PdfMime, $"MiniPIM-Spec-{id}.pdf");
    }

    [HttpPost("table.xlsx")]
    public IActionResult ExportTableExcel([FromBody] TableExportRequest req)
    {
        if (req.Headers == null || req.Headers.Count == 0)
            return BadRequest(new { error = "Cần danh sách cột Headers." });
        var bytes = svc.ExportTableExcel(req);
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "minipim-export.xlsx" : EnsureExt(req.FileName, ".xlsx");
        return File(bytes, XlsxMime, fname);
    }

    [HttpPost("table.pdf")]
    public IActionResult ExportTablePdf([FromBody] TableExportRequest req)
    {
        if (req.Headers == null || req.Headers.Count == 0)
            return BadRequest(new { error = "Cần danh sách cột Headers." });
        var bytes = svc.ExportTablePdf(req);
        var fname = string.IsNullOrWhiteSpace(req.FileName) ? "minipim-export.pdf" : EnsureExt(req.FileName, ".pdf");
        return File(bytes, PdfMime, fname);
    }

    [HttpGet("masters/{entity}.xlsx")]
    public async Task<IActionResult> ExportMasterExcel(string entity)
    {
        var res = await svc.ExportMasterExcelAsync(entity);
        if (res == null) return NotFound(new { error = $"Không hỗ trợ xuất danh mục \"{entity}\"." });
        return File(res.Value.Bytes, XlsxMime, res.Value.FileName);
    }

    [HttpGet("masters/{entity}.pdf")]
    public async Task<IActionResult> ExportMasterPdf(string entity)
    {
        var res = await svc.ExportMasterPdfAsync(entity);
        if (res == null) return NotFound(new { error = $"Không hỗ trợ xuất danh mục \"{entity}\"." });
        return File(res.Value.Bytes, PdfMime, res.Value.FileName);
    }

    private static string EnsureExt(string name, string ext)
        => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? name : name + ext;
}
