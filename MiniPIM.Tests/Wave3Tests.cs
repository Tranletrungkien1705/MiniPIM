using System.Text.Json;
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
/// Unit Tests Wave 3 phủ 6 màn mới + 4 tinh chỉnh từ Wave 2 Auditor:
/// - ProductIngredient (Prd_BOM, UpAmount, guard SERVICE/COMBO/Serial/LOT/duplicate/self-ref)
/// - SearchProduct (đa tiêu chí LIKE + thuộc tính + loại trừ cha)
/// - ProductOtherInformation (partial PUT không wipe giá/tồn/BOM + guard Serial/LOT/Units)
/// - Mst_Customer Create/Update (checkCharSpecial, partial PUT không wipe cột)
/// - LoadMst_Province (CRUD + guard đang dùng bởi KH/District + Districts/Wards cascading)
/// - UpdateArea cascade cấp con
/// </summary>
public class Wave3Tests
{
    private static async Task<(AppDbContext db, ApiV1Controller api1, ApiV1Wave2Controller api2, ApiV1Wave3Controller api3, SqliteConnection conn)> NewEnvAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        var svc = new ProductService(db);
        var api1 = new ApiV1Controller(svc, db, new NullCache(), tenant);
        var api2 = new ApiV1Wave2Controller(db);
        var api3 = new ApiV1Wave3Controller(db);
        return (db, api1, api2, api3, conn);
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
    public async Task BomIngredient_Formula_And_Guards()
    {
        var (db, api1, _, api3, conn) = await NewEnvAsync();
        using (conn)
        {
            // Công thức UpAmount: Qty * UPBuy, Qty * UPSell
            var (ab, asell) = ProductCenterBiz.ComputeBomAmounts(4, 130_000, 210_000);
            Assert.Equal(520_000, ab);
            Assert.Equal(840_000, asell);

            var combo = await db.Products.FirstAsync(p => p.Code == "COMBO-BD1");

            // Case âm 1: COMBO rỗng -> 400
            var badEmpty = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq { Items = [] }));
            Assert.Equal("Mst_Product_Create_InvalidCOMBO", ReadJsonProp(badEmpty.Value, "errorCode"));

            // Case âm 2: Thành phần trùng mã -> 400
            var badDup = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq
            {
                Items = [
                    new BomItemReq { ComponentCode = "PT-LOC-DAU", Quantity = 1 },
                    new BomItemReq { ComponentCode = "PT-LOC-DAU", Quantity = 2 }
                ]
            }));
            Assert.Equal("Mst_Product_DuplicateBomComponent", ReadJsonProp(badDup.Value, "errorCode"));

            // Case âm 3: Tự tham chiếu chính mình -> 400
            var badSelf = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq
            {
                Items = [new BomItemReq { ComponentCode = "COMBO-BD1", Quantity = 1 }]
            }));
            Assert.Equal("Mst_Product_BomSelfReference", ReadJsonProp(badSelf.Value, "errorCode"));

            // Case âm 4: Thành phần Serial (PT-ACQUY) vào COMBO -> 400
            var badSerial = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq
            {
                Items = [new BomItemReq { ComponentCode = "PT-ACQUY", Quantity = 1 }]
            }));
            Assert.Equal("Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", ReadJsonProp(badSerial.Value, "errorCode"));

            // Case âm 5: Qty <= 0 -> 400
            var badQty = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq
            {
                Items = [new BomItemReq { ComponentCode = "PT-LOC-DAU", Quantity = 0 }]
            }));
            Assert.Equal("Mst_Product_InvalidBomQty", ReadJsonProp(badQty.Value, "errorCode"));

            // Case âm 6: SERVICE không được có BOM -> 400
            var svcCreate = Assert.IsType<OkObjectResult>(await api1.Save(new ProductReq
            {
                Code = "DV-TEST-01", ProductCodeUser = "DV-TEST-01", Name = "Dịch vụ rửa xe",
                ProductType = "SERVICE", ProductGrpCode = "BDG"
            }));
            var svcId = int.Parse(ReadJsonProp(svcCreate.Value, "id")!);
            var badSvc = Assert.IsType<BadRequestObjectResult>(await api3.SaveProductBom(svcId, new SaveBomReq
            {
                Items = [new BomItemReq { ComponentCode = "PT-LOC-DAU", Quantity = 1 }]
            }));
            Assert.Equal("Mst_Product_ServiceCannotHaveBom", ReadJsonProp(badSvc.Value, "errorCode"));

            // Case dương: Lưu BOM hợp lệ & GET lại xác nhận đủ công thức thành tiền
            var okSave = Assert.IsType<OkObjectResult>(await api3.SaveProductBom(combo.Id, new SaveBomReq
            {
                Items = [
                    new BomItemReq { ComponentCode = "PT-LOC-DAU", Quantity = 2 },   // 2 * 85k = 170k, 2 * 150k = 300k
                    new BomItemReq { ComponentCode = "PT-BUGI", Quantity = 4 }       // 4 * 90k = 360k, 4 * 160k = 640k
                ]
            }));
            Assert.Equal("530000", ReadJsonProp(okSave.Value, "totalBuyAmount"));
            Assert.Equal("940000", ReadJsonProp(okSave.Value, "totalSellAmount"));

            var okGet = Assert.IsType<OkObjectResult>(await api3.GetProductBom(combo.Id));
            var jsonGet = JsonSerializer.Serialize(okGet.Value, JsonOpts);
            Assert.Contains("PT-BUGI", jsonGet);
            Assert.Contains("640000", jsonGet);
        }
    }

    [Fact]
    public async Task SearchProduct_MultiCriteria_FiltersOnSqlite()
    {
        var (db, _, _, api3, conn) = await NewEnvAsync();
        using (conn)
        {
            var combo = await db.Products.FirstAsync(p => p.Code == "COMBO-BD1");
            var res = Assert.IsType<OkObjectResult>(await api3.SearchIngredients("Lọc", "BDG", "1", null, null, "Mobis", combo.Id));
            var json = JsonSerializer.Serialize(res.Value, JsonOpts);
            Assert.Contains("PT-LOC-DAU", json);
            Assert.DoesNotContain("COMBO-BD1", json);
        }
    }

    [Fact]
    public async Task ProductOtherInfo_PartialUpdate_PreservesPriceStockBom()
    {
        var (db, _, _, api3, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm: FlagSerial + FlagLot đồng thời -> 400
            var locDau = await db.Products.Include(p => p.Units).FirstAsync(p => p.Code == "PT-LOC-DAU");
            var badBoth = Assert.IsType<BadRequestObjectResult>(await api3.UpdateProductOtherInfo(locDau.Id, new ProductOtherInfoReq
            {
                FlagSerial = "1", FlagLot = "1"
            }));
            Assert.Equal("Mst_Product_SerialAndLotMutuallyExclusive", ReadJsonProp(badBoth.Value, "errorCode"));

            // Case âm: Sản phẩm đã có Units (PT-LOC-DAU) bật FlagSerial='1' -> 400
            var badSerialUnit = Assert.IsType<BadRequestObjectResult>(await api3.UpdateProductOtherInfo(locDau.Id, new ProductOtherInfoReq
            {
                FlagSerial = "1", FlagLot = "0"
            }));
            Assert.Equal("Mst_Product_SerialCannotHaveUnits", ReadJsonProp(badSerialUnit.Value, "errorCode"));

            // Case âm (Audit W3 #2): SP đang là thành phần trong BOM của COMBO (PT-LOC-DAU) không được bật FlagLot='1', và COMBO không được bật Serial/LOT -> 400
            var badCompLot = Assert.IsType<BadRequestObjectResult>(await api3.UpdateProductOtherInfo(locDau.Id, new ProductOtherInfoReq
            {
                FlagSerial = "0", FlagLot = "1"
            }));
            Assert.Equal("Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", ReadJsonProp(badCompLot.Value, "errorCode"));

            var combo = await db.Products.Include(p => p.Bom).FirstAsync(p => p.Code == "COMBO-BD1");
            var badComboSerial = Assert.IsType<BadRequestObjectResult>(await api3.UpdateProductOtherInfo(combo.Id, new ProductOtherInfoReq
            {
                FlagSerial = "1"
            }));
            Assert.Equal("Mst_Product_Create_Invalid_Prd_BOM_FlagSerialOrFlagLot", ReadJsonProp(badComboSerial.Value, "errorCode"));

            // Case dương: Partial PUT cập nhật ProductOrigin & ProductIntro trên COMBO-BD1 -> không wipe Giá/BOM
            var oldCost = combo.CostPrice;
            var oldSale = combo.SalePrice;
            var oldBomCount = combo.Bom.Count;

            var ok = Assert.IsType<OkObjectResult>(await api3.UpdateProductOtherInfo(combo.Id, new ProductOtherInfoReq
            {
                ProductOrigin = "Nhật Bản / Hàn Quốc",
                ProductIntro = "Mô tả chi tiết combo Wave 3"
            }));
            Assert.NotNull(ok.Value);

            var reloaded = await db.Products.Include(p => p.Bom).FirstAsync(p => p.Id == combo.Id);
            Assert.Equal("Nhật Bản / Hàn Quốc", reloaded.ProductOrigin);
            Assert.Equal("Mô tả chi tiết combo Wave 3", reloaded.ProductIntro);
            Assert.Equal(oldCost, reloaded.CostPrice);
            Assert.Equal(oldSale, reloaded.SalePrice);
            Assert.Equal(oldBomCount, reloaded.Bom.Count);
        }
    }

    [Fact]
    public async Task CustomerPartialPut_DoesNotWipeOmittedFields()
    {
        var (db, api1, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            Assert.True(ProductCenterBiz.IsValidCodeNoSpecialChars("KH-NEW_01"));
            Assert.False(ProductCenterBiz.IsValidCodeNoSpecialChars("KH@01!"));

            var cust = await db.Customers.FirstAsync(c => c.CustomerCode == "KH-DL-001");
            var oldTax = cust.TaxCode;
            var oldBank = cust.BankName;
            var oldFlagDealer = cust.FlagDealer;

            // Partial PUT chỉ gửi CustomerCode + CustomerName
            var res = Assert.IsType<OkObjectResult>(await api1.UpdateCustomer(cust.Id, new CustomerReq
            {
                CustomerCode = cust.CustomerCode,
                CustomerName = "Garage Ô tô Thăng Long (Wave 3)"
            }));
            Assert.NotNull(res.Value);

            var after = await db.Customers.FirstAsync(c => c.Id == cust.Id);
            Assert.Equal("Garage Ô tô Thăng Long (Wave 3)", after.CustomerName);
            Assert.Equal(oldTax, after.TaxCode);
            Assert.Equal(oldBank, after.BankName);
            Assert.Equal(oldFlagDealer, after.FlagDealer);
        }
    }

    [Fact]
    public async Task Province_Crud_Guards_And_DistrictWardCascading()
    {
        var (_, _, _, api3, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm: Tên trống -> 400
            var badName = Assert.IsType<BadRequestObjectResult>(await api3.CreateProvince(new ProvinceReq { ProvinceCode = "BNI", ProvinceName = "" }));
            Assert.Equal("Mst_Province_InvalidProvinceName", ReadJsonProp(badName.Value, "errorCode"));

            // Case âm: Mã có ký tự đặc biệt -> 400
            var badCode = Assert.IsType<BadRequestObjectResult>(await api3.CreateProvince(new ProvinceReq { ProvinceCode = "BN@!", ProvinceName = "Bắc Ninh" }));
            Assert.Equal("Mst_Province_InvalidProvinceCode", ReadJsonProp(badCode.Value, "errorCode"));

            // Case âm: Xóa Tỉnh đang có KH sử dụng (HN) -> 400
            var badDel = Assert.IsType<BadRequestObjectResult>(await api3.DeleteProvince("HN"));
            Assert.Equal("Mst_Province_UsedByCustomer", ReadJsonProp(badDel.Value, "errorCode"));

            // Case dương: Tạo -> Đọc -> Sửa -> Xóa Tỉnh mới
            var okCreate = Assert.IsType<OkObjectResult>(await api3.CreateProvince(new ProvinceReq { ProvinceCode = "BNI", ProvinceName = "Bắc Ninh" }));
            Assert.Contains("BNI", JsonSerializer.Serialize(okCreate.Value));
            Assert.IsType<OkObjectResult>(await api3.UpdateProvince("BNI", new ProvinceReq { ProvinceName = "Tỉnh Bắc Ninh" }));
            var okGet = Assert.IsType<OkObjectResult>(await api3.GetProvince("BNI"));
            Assert.Contains("Tỉnh Bắc Ninh", JsonSerializer.Serialize(okGet.Value, JsonOpts));
            Assert.IsType<OkObjectResult>(await api3.DeleteProvince("BNI"));

            // Cascading Districts & Wards
            var distRes = Assert.IsType<OkObjectResult>(await api3.ListDistricts("HN", "1"));
            Assert.Contains("HN-NTL", JsonSerializer.Serialize(distRes.Value));
            var wardRes = Assert.IsType<OkObjectResult>(await api3.ListWards("HN", "HN-NTL", "1"));
            Assert.Contains("HN-NTL-MT", JsonSerializer.Serialize(wardRes.Value));

            // Audit W3 #3: LoadMst_DistrictOptions & LoadMst_WardOptions phải trả rỗng khi thiếu mã cha
            var loadCtrl = new LoadDataCustomerController(await dbForLoadAsync(conn));
            var emptyDistOpt = Assert.IsType<ContentResult>(await loadCtrl.LoadMst_DistrictOptions("", null));
            Assert.DoesNotContain("HN-NTL", emptyDistOpt.Content);
            var emptyWardOpt = Assert.IsType<ContentResult>(await loadCtrl.LoadMst_WardOptions("HN", "", null));
            Assert.DoesNotContain("HN-NTL-MT", emptyWardOpt.Content);
            var okDistOpt = Assert.IsType<ContentResult>(await loadCtrl.LoadMst_DistrictOptions("HN", "HN-NTL"));
            Assert.Contains("HN-NTL", okDistOpt.Content);
            var okWardOpt = Assert.IsType<ContentResult>(await loadCtrl.LoadMst_WardOptions("HN", "HN-NTL", "HN-NTL-MT"));
            Assert.Contains("HN-NTL-MT", okWardOpt.Content);
        }
    }

    private static Task<AppDbContext> dbForLoadAsync(SqliteConnection conn)
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        return Task.FromResult(new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId }));
    }

    [Fact]
    public async Task UpdateArea_CascadesChildrenLevelAndPattern()
    {
        var (db, _, api2, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Tạo cây MB-HN -> MB-HN-CG, rồi chuyển MB-HN sang làm con của MT (cấp 2) -> MB-HN-CG phải thành cấp 3 với pattern MT/MB-HN/MB-HN-CG
            Assert.IsType<OkObjectResult>(await api2.CreateArea(new AreaReq
            {
                AreaCode = "MB-HN-CG", AreaName = "Cầu Giấy", AreaCodeParent = "MB-HN"
            }));
            Assert.IsType<OkObjectResult>(await api2.UpdateArea("MB-HN", new AreaReq
            {
                AreaName = "Hà Nội chuyển vùng", AreaCodeParent = "MT"
            }));

            var child = await db.MstAreas.FirstAsync(a => a.AreaCode == "MB-HN-CG");
            Assert.Equal(3, child.AreaLevel);
            Assert.Equal("MT/MB-HN/MB-HN-CG", child.AreaBUPattern);
        }
    }

    [Fact]
    public async Task Wave3_MigrateSqliteAuto_IdempotentOnRestart()
    {
        var (db, _, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            await Seeder.SeedAsync(db);
            Assert.True(await db.MstProvinces.CountAsync() >= 5);
            Assert.True(await db.MstDistricts.CountAsync() >= 8);
            Assert.True(await db.MstWards.CountAsync() >= 8);
            var bom = await db.BomLines.FirstAsync(b => b.ComponentCode == "PT-LOC-DAU");
            Assert.True(bom.UpBuy > 0);
            Assert.True(bom.UpSell > 0);
        }
    }
}
