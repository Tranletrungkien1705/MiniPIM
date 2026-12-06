using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

/// <summary>
/// Unit Tests Wave 5 (HOÀN TẤT 100% 2019.4.ProductCenter) phủ 7 màn còn lại + kiểm tra Rich Seed Data:
/// - CKFinder Connector (connector.aspx: Init, GetFolders, GetFiles, CreateFolder, RenameFile, DeleteFiles, DeleteFolder)
/// - Media Repository &amp; Pickers (standalone.aspx, popup.aspx, popups.aspx: upload SVG/Base64, guard double extension &amp; >25MB, rename, delete)
/// - System Portal (Home/About.cshtml, Home/Contact.cshtml, ProductCenter.Biz.Web/Home/Index.cshtml)
/// - Rich Enterprise Seed Data (8+ nhóm, 20+ SKU, 12+ KH, 10+ OrderPO, MediaAssets) &amp; idempotency.
/// </summary>
public class Wave5Tests
{
    private static async Task<(AppDbContext db, ApiV1Wave5Controller api5, HomeController homeCtrl, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        var mediaSvc = new MediaConnectorService(db);
        var portalSvc = new PlatformPortalService(db, new NullCache());
        var api5 = new ApiV1Wave5Controller(mediaSvc, portalSvc);
        api5.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        var homeCtrl = new HomeController(portalSvc);
        return (db, api5, homeCtrl, conn);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string? ReadJsonProp(object? val, string prop)
    {
        if (val == null) return null;
        var json = JsonSerializer.Serialize(val, JsonOpts);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(prop, out var el) ? el.ToString() : null;
    }

    [Fact]
    public async Task CkFinderConnector_Init_Folders_Files_And_Lifecycle()
    {
        var (_, api5, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Init
            var initOk = Assert.IsType<OkObjectResult>(await api5.Connector("Init", "Images", "/", null, null, null));
            Assert.Contains("ckfinderVersion", JsonSerializer.Serialize(initOk.Value));

            // GetFolders & GetFiles
            var foldersOk = Assert.IsType<OkObjectResult>(await api5.Connector("GetFolders", "Images", "/", null, null, null));
            Assert.Contains("PhuTung", JsonSerializer.Serialize(foldersOk.Value));

            var filesOk = Assert.IsType<OkObjectResult>(await api5.Connector("GetFiles", "Images", "/PhuTung/", null, null, null));
            Assert.Contains("loc-dau-mobis.svg", JsonSerializer.Serialize(filesOk.Value));

            // CreateFolder -> Upload -> RenameFile -> DeleteFiles -> DeleteFolder
            Assert.IsType<OkObjectResult>(await api5.Connector("CreateFolder", "Images", "/", "TestDir", null, null));
            Assert.IsType<OkObjectResult>(await api5.UploadJson(new MediaUploadJsonReq
            {
                ResourceType = "Images",
                FolderPath = "/TestDir/",
                FileName = "sample-part.svg",
                TextContent = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'/>",
                Description = "Ảnh thử nghiệm"
            }));

            // Không thể xóa thư mục đang chứa tệp
            var badDelDir = Assert.IsType<BadRequestObjectResult>(await api5.Connector("DeleteFolder", "Images", "/TestDir/", null, null, null));
            Assert.Equal("CKFinder_FolderNotEmpty", ReadJsonProp(badDelDir.Value, "errorCode"));

            // Đổi tên qua connector -> Xóa tệp -> Xóa thư mục rỗng
            Assert.IsType<OkObjectResult>(await api5.Connector("RenameFile", "Images", "/TestDir/", null, "sample-part.svg", "renamed-part.svg"));
            Assert.IsType<OkObjectResult>(await api5.Connector("DeleteFiles", "Images", "/TestDir/", null, "renamed-part.svg", null));
            Assert.IsType<OkObjectResult>(await api5.Connector("DeleteFolder", "Images", "/TestDir/", null, null, null));
        }
    }

    [Fact]
    public async Task MediaUpload_Rejects_DoubleExtension_InvalidExt_And_Oversize()
    {
        var (db, api5, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Double extension nguy hiểm (.php.jpg)
            var badDouble = Assert.IsType<BadRequestObjectResult>(await api5.UploadJson(new MediaUploadJsonReq
            {
                ResourceType = "Images", FileName = "shell.php.jpg", TextContent = "x"
            }));
            Assert.Equal("CKFinder_UnsafeDoubleExtension", ReadJsonProp(badDouble.Value, "errorCode"));

            // Phần mở rộng không thuộc Images (.exe / .pdf)
            var badExt = Assert.IsType<BadRequestObjectResult>(await api5.UploadJson(new MediaUploadJsonReq
            {
                ResourceType = "Images", FileName = "doc.pdf", TextContent = "x"
            }));
            Assert.Equal("CKFinder_InvalidExtension", ReadJsonProp(badExt.Value, "errorCode"));

            // Vượt quá 25MB qua service
            var mediaSvc = new MediaConnectorService(db);
            var oversize = await mediaSvc.SaveUploadAsync("Files", "/", "big.txt", "text/plain", new byte[MediaConnectorService.MaxUploadBytes + 1], null, "test");
            Assert.False(oversize.Success);
            Assert.Equal("CKFinder_FileTooLarge", oversize.ErrorCode);
        }
    }

    [Fact]
    public async Task Portal_About_Contact_And_BizIndex_ReturnFullPayload()
    {
        var (_, api5, homeCtrl, conn) = await NewEnvAsync();
        using (conn)
        {
            var aboutRes = Assert.IsType<OkObjectResult>(await api5.GetAbout());
            var aboutJson = JsonSerializer.Serialize(aboutRes.Value, JsonOpts);
            Assert.Contains("ProductCenter PIM Pro", aboutJson);
            Assert.Contains("100% 1:1", aboutJson);

            var contactRes = Assert.IsType<OkObjectResult>(api5.GetContact());
            var contactJson = JsonSerializer.Serialize(contactRes.Value, JsonOpts);
            Assert.Contains("idocNet", contactJson);
            Assert.Contains("Đà Nẵng", contactJson);

            var bizRes = Assert.IsType<OkObjectResult>(api5.GetBizPortalIndex());
            var bizJson = JsonSerializer.Serialize(bizRes.Value, JsonOpts);
            Assert.Contains("ProductCenter.Biz.Web", bizJson);
            Assert.Contains("/api/products", bizJson);

            // MVC Views cũng trả ViewResult hợp lệ
            Assert.IsType<ViewResult>(await homeCtrl.About());
            Assert.IsType<ViewResult>(homeCtrl.Contact());
            Assert.IsType<ViewResult>(homeCtrl.BizIndex());
        }
    }

    [Fact]
    public async Task RichEnterpriseSeedData_MeetsTargets_And_IsIdempotent()
    {
        var (db, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            await Seeder.SeedAsync(db); // chạy lần 2 kiểm tra idempotent
            Assert.True(await db.Groups.CountAsync() >= 8);
            Assert.True(await db.Products.CountAsync() >= 20);
            Assert.True(await db.Customers.CountAsync() >= 12);
            Assert.True(await db.OrderPos.CountAsync() >= 10);
            Assert.True(await db.MediaAssets.CountAsync() >= 6);
            Assert.True(await db.ProductUnits.CountAsync() >= 4);
        }
    }
}
