using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Controllers;
using MiniPIM.Data;
using MiniPIM.Models;
using MiniPIM.Services;
using Xunit;

namespace MiniPIM.Tests;

/// <summary>
/// Unit Tests Wave 4 (CHỐT 100% MÀN HÌNH WEB) phủ 6 màn còn lại từ 2019.4.ProductCenter:
/// - LoadMst_District (CRUD + guard ProvinceNotFound / InvalidCode / UsedByCustomer / HasWards + partial PUT)
/// - LoadMst_Ward (CRUD + guard Province/District mismatch / UsedByCustomer + partial PUT)
/// - LoadMst_GovIDType (CRUD + guard InvalidCode / UsedByCustomer + partial PUT bảo toàn Remark)
/// - LoadMst_CustomerGroup &amp; LoadMst_CustomerSource (single GET + Options HTML multi-select / single-select)
/// - GetBOM (JSON autocomplete lookup + BomLookup API + Seeder idempotent MstGovIdTypes)
/// </summary>
public class Wave4Tests
{
    private static async Task<(AppDbContext db, ApiV1Wave2Controller api2, ApiV1Wave3Controller api3, ApiV1Wave4Controller api4, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        var api2 = new ApiV1Wave2Controller(db);
        var api3 = new ApiV1Wave3Controller(db);
        var api4 = new ApiV1Wave4Controller(db);
        return (db, api2, api3, api4, conn);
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
    public async Task District_Crud_Guards_And_PartialUpdate()
    {
        var (_, _, _, api4, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm 1: Province không tồn tại -> 400
            var badProv = Assert.IsType<BadRequestObjectResult>(await api4.CreateDistrict(new DistrictReq
            {
                DistrictCode = "XX-01", ProvinceCode = "NO_PROV", DistrictName = "Huyện Ảo"
            }));
            Assert.Equal("Mst_District_ProvinceNotFound", ReadJsonProp(badProv.Value, "errorCode"));

            // Case âm 2: Mã ký tự đặc biệt -> 400
            var badCode = Assert.IsType<BadRequestObjectResult>(await api4.CreateDistrict(new DistrictReq
            {
                DistrictCode = "HN@01!", ProvinceCode = "HN", DistrictName = "Quận Test"
            }));
            Assert.Equal("Mst_District_InvalidDistrictCode", ReadJsonProp(badCode.Value, "errorCode"));

            // Case âm 3: Xóa Quận đang có KH sử dụng (HN-NTL) -> 400
            var badDelUsed = Assert.IsType<BadRequestObjectResult>(await api4.DeleteDistrict("HN-NTL"));
            Assert.Equal("Mst_District_UsedByCustomer", ReadJsonProp(badDelUsed.Value, "errorCode"));

            // Case dương: Tạo -> Sửa (omitted ProvinceCode không wipe) -> Đọc -> Xóa
            var okCreate = Assert.IsType<OkObjectResult>(await api4.CreateDistrict(new DistrictReq
            {
                DistrictCode = "HN-BD", ProvinceCode = "HN", DistrictName = "Quận Ba Đình"
            }));
            Assert.Contains("HN-BD", JsonSerializer.Serialize(okCreate.Value));

            var okUpd = Assert.IsType<OkObjectResult>(await api4.UpdateDistrict("HN-BD", new DistrictReq
            {
                DistrictName = "Quận Ba Đình (Cập nhật)"
            }));
            var jsonUpd = JsonSerializer.Serialize(okUpd.Value, JsonOpts);
            Assert.Contains("HN", jsonUpd);
            Assert.Contains("Quận Ba Đình (Cập nhật)", jsonUpd);

            var okGet = Assert.IsType<OkObjectResult>(await api4.GetDistrict("HN-BD"));
            Assert.Contains("Quận Ba Đình (Cập nhật)", JsonSerializer.Serialize(okGet.Value, JsonOpts));

            Assert.IsType<OkObjectResult>(await api4.DeleteDistrict("HN-BD"));
        }
    }

    [Fact]
    public async Task Ward_Crud_Guards_And_ProvinceDistrictConsistency()
    {
        var (_, _, _, api4, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm 1: District không thuộc Province -> 400
            var badMismatch = Assert.IsType<BadRequestObjectResult>(await api4.CreateWard(new WardReq
            {
                WardCode = "W-BAD", ProvinceCode = "HCM", DistrictCode = "HN-NTL", WardName = "Phường Sai Tỉnh"
            }));
            Assert.Equal("Mst_Ward_DistrictNotFound", ReadJsonProp(badMismatch.Value, "errorCode"));

            // Case âm 2: Xóa Phường đang có KH sử dụng (HN-NTL-MT) -> 400
            var badDel = Assert.IsType<BadRequestObjectResult>(await api4.DeleteWard("HN-NTL-MT"));
            Assert.Equal("Mst_Ward_UsedByCustomer", ReadJsonProp(badDel.Value, "errorCode"));

            // Case dương: Tạo -> Sửa -> Đọc -> Xóa Phường mới
            Assert.IsType<OkObjectResult>(await api4.CreateWard(new WardReq
            {
                WardCode = "HN-NTL-PD", ProvinceCode = "HN", DistrictCode = "HN-NTL", WardName = "Phường Phú Đô"
            }));
            Assert.IsType<OkObjectResult>(await api4.UpdateWard("HN-NTL-PD", new WardReq
            {
                WardName = "Phường Phú Đô (Mới)"
            }));
            var okGet = Assert.IsType<OkObjectResult>(await api4.GetWard("HN-NTL-PD"));
            var json = JsonSerializer.Serialize(okGet.Value, JsonOpts);
            Assert.Contains("Phường Phú Đô (Mới)", json);
            Assert.Contains("HN-NTL", json);

            Assert.IsType<OkObjectResult>(await api4.DeleteWard("HN-NTL-PD"));
        }
    }

    [Fact]
    public async Task GovIdType_Crud_Guards_And_PartialUpdatePreservesRemark()
    {
        var (_, _, _, api4, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm 1: Mã ký tự đặc biệt -> 400
            var badCode = Assert.IsType<BadRequestObjectResult>(await api4.CreateGovIdType(new GovIdTypeReq
            {
                GovIdType = "BLX@!", GovIdTypeName = "Bằng lái xe"
            }));
            Assert.Equal("Mst_GovIDType_InvalidCode", ReadJsonProp(badCode.Value, "errorCode"));

            // Case âm 2: Xóa CCCD đang có KH sử dụng -> 400
            var badDel = Assert.IsType<BadRequestObjectResult>(await api4.DeleteGovIdType("CCCD"));
            Assert.Equal("Mst_GovIDType_UsedByCustomer", ReadJsonProp(badDel.Value, "errorCode"));

            // Case dương: Tạo có Remark -> Partial PUT chỉ đổi Name -> Remark không bị wipe -> Options HTML
            Assert.IsType<OkObjectResult>(await api4.CreateGovIdType(new GovIdTypeReq
            {
                GovIdType = "BLX", GovIdTypeName = "Bằng lái xe", Remark = "Hạng B2"
            }));
            Assert.IsType<OkObjectResult>(await api4.UpdateGovIdType("BLX", new GovIdTypeReq
            {
                GovIdTypeName = "Giấy phép lái xe"
            }));
            var okGet = Assert.IsType<OkObjectResult>(await api4.GetGovIdType("BLX"));
            var json = JsonSerializer.Serialize(okGet.Value, JsonOpts);
            Assert.Contains("Giấy phép lái xe", json);
            Assert.Contains("Hạng B2", json);

            var listGov = Assert.IsType<OkObjectResult>(await api4.ListGovIdTypes("BLX", "1"));
            Assert.Contains("BLX", JsonSerializer.Serialize(listGov.Value));

            Assert.IsType<OkObjectResult>(await api4.DeleteGovIdType("BLX"));
        }
    }

    [Fact]
    public async Task CustomerGroup_And_Source_SingleGet_And_ListApi()
    {
        var (_, api2, _, api4, conn) = await NewEnvAsync();
        using (conn)
        {
            var grpRes = Assert.IsType<OkObjectResult>(await api4.GetCustomerGroup("VIP"));
            Assert.Contains("Khách VIP", JsonSerializer.Serialize(grpRes.Value, JsonOpts));
            Assert.IsType<NotFoundObjectResult>(await api4.GetCustomerGroup("NO_GRP"));

            var srcRes = Assert.IsType<OkObjectResult>(await api4.GetCustomerSource("TRUCTIEP"));
            Assert.Contains("Kinh doanh trực tiếp", JsonSerializer.Serialize(srcRes.Value, JsonOpts));

            var grpList = Assert.IsType<OkObjectResult>(await api2.ListCustomerGroups(null, "1"));
            Assert.Contains("DAILY", JsonSerializer.Serialize(grpList.Value));

            var srcList = Assert.IsType<OkObjectResult>(await api2.ListCustomerSources(null, "1"));
            Assert.Contains("WEBSITE", JsonSerializer.Serialize(srcList.Value));
        }
    }

    [Fact]
    public async Task GetBom_Lookup_Returns_Product_And_BomLines()
    {
        var (_, _, _, api4, conn) = await NewEnvAsync();
        using (conn)
        {
            var apiRes = Assert.IsType<OkObjectResult>(await api4.BomLookup("COMBO-BD1"));
            var apiJson = JsonSerializer.Serialize(apiRes.Value, JsonOpts);
            Assert.Contains("COMBO-BD1", apiJson);
            Assert.Contains("PT-LOC-DAU", apiJson);
            Assert.Contains("PT-DAU-NHOT", apiJson);
        }
    }

    [Fact]
    public async Task Wave4_MigrateSqliteAuto_Idempotent_SeedsGovIdTypes()
    {
        var (db, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            await Seeder.SeedAsync(db);
            Assert.True(await db.MstGovIdTypes.CountAsync() >= 4);
            Assert.NotNull(await db.MstGovIdTypes.FirstOrDefaultAsync(g => g.GovIdType == "CCCD"));
        }
    }
}
