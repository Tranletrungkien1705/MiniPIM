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

internal sealed class NullCache : ICache
{
    public bool Enabled => false;
    public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
    public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
    public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
}

/// <summary>
/// Unit Tests phủ đầy đủ các guard, công thức và lỗi đã vá của Wave 1 Audit + Wave 2 (5 màn).
/// </summary>
public class Wave1AndWave2Tests
{
    private static async Task<(AppDbContext db, ApiV1Controller api1, ApiV1Wave2Controller api2, SqliteConnection conn)> NewEnvAsync()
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
        return (db, api1, api2, conn);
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

    // ==================== WAVE 1 AUDIT FIX TESTS ====================

    [Fact]
    public void InvoiceAutoFill_MapsCanonicalFieldsCorrectly()
    {
        var c = new Customer
        {
            CustomerName = "Công ty ABC",
            CustomerAddress = "100 Láng Hạ",
            ContactName = "Nguyễn Văn A",
            ContactEmail = "a@abc.vn"
        };
        ProductCenterBiz.ApplyInvoiceAutoFill(c);
        Assert.Equal("Nguyễn Văn A", c.InvoiceCustomerName);
        Assert.Equal("Công ty ABC", c.InvoiceOrgName);
        Assert.Equal("100 Láng Hạ", c.InvoiceCustomerAddress);
        Assert.Equal("a@abc.vn", c.InvoiceEmailSend);
    }

    [Fact]
    public async Task CustomerUpdate_PreservesDynamicFields_WhenClientOmitsField()
    {
        var (db, api1, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var createRes = await api1.SaveCustomer(new CustomerReq
            {
                CustomerCode = "KH-DYN-01",
                CustomerName = "Garage Bảo Toàn",
                ContactName = "Trần B",
                ContactEmail = "b@baotoan.vn",
                CustomerAddress = "Hà Nội",
                ListOfCustDynamicFieldValue = "{\"BIENSO\":\"30H-12345\"}"
            });
            var okCreate = Assert.IsType<OkObjectResult>(createRes);
            var id = int.Parse(ReadJsonProp(okCreate.Value, "id")!);

            // Cập nhật bỏ trống ListOfCustDynamicFieldValue (null) -> phải bảo toàn giá trị cũ
            var updRes = await api1.UpdateCustomer(id, new CustomerReq
            {
                CustomerCode = "KH-DYN-01",
                CustomerName = "Garage Bảo Toàn Updated",
                ContactName = "Trần B",
                ContactEmail = "b@baotoan.vn",
                CustomerAddress = "Hà Nội",
                ListOfCustDynamicFieldValue = null
            });
            Assert.IsType<OkObjectResult>(updRes);

            var saved = await db.Customers.FirstAsync(x => x.Id == id);
            Assert.Equal("{\"BIENSO\":\"30H-12345\"}", saved.ListOfCustDynamicFieldValue);
            Assert.Equal("Trần B", saved.InvoiceCustomerName);
            Assert.Equal("Garage Bảo Toàn Updated", saved.InvoiceOrgName);
            Assert.Equal("b@baotoan.vn", saved.InvoiceEmailSend);
        }
    }

    [Fact]
    public async Task ProductSave_RejectsSerialAndLotTogether_AndMissingCodeOrGroup()
    {
        var (_, api1, _, conn) = await NewEnvAsync();
        using (conn)
        {
            // Thiếu mã hàng
            var rNoCode = await api1.Save(new ProductReq { Name = "SP Thiếu Mã", ProductGrpCode = "BDG" });
            var badNoCode = Assert.IsType<BadRequestObjectResult>(rNoCode);
            Assert.Equal("Mst_Product_InvalidProductCodeUser", ReadJsonProp(badNoCode.Value, "errorCode"));

            // Thiếu nhóm hàng
            var rNoGrp = await api1.Save(new ProductReq { Code = "PT-NOGRP", ProductCodeUser = "PT-NOGRP", Name = "SP Thiếu Nhóm" });
            var badNoGrp = Assert.IsType<BadRequestObjectResult>(rNoGrp);
            Assert.Equal("Mst_Product_InvalidProductGrpCode", ReadJsonProp(badNoGrp.Value, "errorCode"));

            // Bật cả FlagSerial và FlagLot
            var rBoth = await api1.Save(new ProductReq
            {
                Code = "PT-SL-BOTH", ProductCodeUser = "PT-SL-BOTH", Name = "SP Serial+Lot",
                ProductGrpCode = "BDG", FlagSerial = "1", FlagLot = "1"
            });
            var badBoth = Assert.IsType<BadRequestObjectResult>(rBoth);
            Assert.Equal("Mst_Product_SerialAndLotMutuallyExclusive", ReadJsonProp(badBoth.Value, "errorCode"));
        }
    }

    [Fact]
    public async Task DeleteGuards_BlockWhenDTimeUsedIsSet()
    {
        var (db, api1, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var prod = await db.Products.FirstAsync();
            prod.DTimeUsed = DateTime.UtcNow;
            var cust = await db.Customers.FirstAsync();
            cust.DTimeUsed = DateTime.UtcNow;
            await db.SaveChangesAsync();

            var delProd = await api1.DeleteProducts(new IdListReq { Ids = [prod.Id] });
            var badProd = Assert.IsType<BadRequestObjectResult>(delProd);
            Assert.Equal("Mst_Product_Delete_InvalidDTimeUsed", ReadJsonProp(badProd.Value, "errorCode"));

            var delCust = await api1.DeleteCustomer(cust.Id);
            var badCust = Assert.IsType<BadRequestObjectResult>(delCust);
            Assert.Equal("Mst_Customer_Delete_InvalidDtimeUsedNotNull", ReadJsonProp(badCust.Value, "errorCode"));
        }
    }

    [Fact]
    public async Task Filters_AttributeAndMultiSelectOr_WorkOnSqlite()
    {
        var (_, api1, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var prodRes = await api1.Products(null, null, null, null, null, null, null, null, null, "VinaCore");
            var okProd = Assert.IsType<OkObjectResult>(prodRes);
            var prodJson = JsonSerializer.Serialize(okProd.Value);
            Assert.Contains("PT-LOC-DAU", prodJson);

            var custRes = await api1.Customers(null, "CANHAN,TOCHUC", "VIP,LE", null, null, null, null, null, null, null, null, null, null);
            var okCust = Assert.IsType<OkObjectResult>(custRes);
            var custJson = JsonSerializer.Serialize(okCust.Value);
            Assert.Contains("KH-DL-001", custJson);
            Assert.Contains("KH-CN-001", custJson);
        }
    }

    // ==================== WAVE 2 TESTS (5 SCREENS) ====================

    [Fact]
    public async Task AreaTree_And_Guards_WorkEndToEnd()
    {
        var (_, _, api2, conn) = await NewEnvAsync();
        using (conn)
        {
            // Case âm: Tên khu vực trống
            var badName = Assert.IsType<BadRequestObjectResult>(await api2.CreateArea(new AreaReq { AreaName = "" }));
            Assert.Equal("Mst_Area_Create_InvalidAreaName", ReadJsonProp(badName.Value, "errorCode"));

            // Case âm: Xóa khu vực đang được KH sử dụng (MB có KH-DL-001)
            var badUsed = Assert.IsType<BadRequestObjectResult>(await api2.DeleteArea("MB"));
            Assert.Equal("Mst_Area_Check_CustomerUsedArea", ReadJsonProp(badUsed.Value, "errorCode"));

            // Case dương: Tạo khu vực con cấp 3 dưới MB-HN -> kiểm tra HlevelTitle có "|--|--"
            var okCreate = Assert.IsType<OkObjectResult>(await api2.CreateArea(new AreaReq
            {
                AreaCode = "MB-HN-CG", AreaName = "Cầu Giấy", AreaCodeParent = "MB-HN", AreaDesc = "Quận Cầu Giấy"
            }));
            Assert.NotNull(okCreate.Value);

            var listOk = Assert.IsType<OkObjectResult>(await api2.ListAreas(null, null, "1"));
            var json = JsonSerializer.Serialize(listOk.Value, JsonOpts);
            Assert.Contains("|--|--Cầu Giấy", json);

            // Xóa khu vực vừa tạo thành công
            Assert.IsType<OkObjectResult>(await api2.DeleteArea("MB-HN-CG"));
        }
    }

    [Fact]
    public async Task Modals_CustomerGroup_Source_DynamicField_Guards()
    {
        var (_, _, api2, conn) = await NewEnvAsync();
        using (conn)
        {
            // Nhóm KH đang có khách dùng (VIP) -> chặn xóa
            var badDelGrp = Assert.IsType<BadRequestObjectResult>(await api2.DeleteCustomerGroup("VIP"));
            Assert.Equal("Mst_CustomerGroup_Delete_Invalid_CustomerBelongCustomerGroup", ReadJsonProp(badDelGrp.Value, "errorCode"));

            // Nguồn KH đang có khách dùng (TRUCTIEP) -> chặn xóa
            var badDelSrc = Assert.IsType<BadRequestObjectResult>(await api2.DeleteCustomerSource("TRUCTIEP"));
            Assert.Equal("Mst_CustomerSource_Delete_Invalid_CustomerUsedSource", ReadJsonProp(badDelSrc.Value, "errorCode"));

            // Trường động trùng mã -> chặn
            var badDupDf = Assert.IsType<BadRequestObjectResult>(await api2.CreateDynamicField(new DynamicFieldReq { Code = "BIENSO", Title = "Biển số trùng" }));
            Assert.Equal("Customer_DynamicField_DuplicateCode", ReadJsonProp(badDupDf.Value, "errorCode"));

            // Tạo mới + sửa + xóa trường động thành công
            var okDf = Assert.IsType<OkObjectResult>(await api2.CreateDynamicField(new DynamicFieldReq { Code = "HANG_TV", Title = "Hạng thành viên", DataType = 1, ControlType = 1 }));
            Assert.Contains("HANG_TV", JsonSerializer.Serialize(okDf.Value));
            Assert.IsType<OkObjectResult>(await api2.UpdateDynamicField("HANG_TV", new DynamicFieldReq { Title = "Hạng VIP" }));
            Assert.IsType<OkObjectResult>(await api2.DeleteDynamicField("HANG_TV"));
        }
    }

    [Fact]
    public async Task OrderPo_Formula_Approve_And_Guards()
    {
        var (db, _, api2, conn) = await NewEnvAsync();
        using (conn)
        {
            // Công thức chuẩn BindDataOrd_Ord_OrderPO.cshtml:99,104
            var (after, remain) = ProductCenterBiz.ComputeOrderPoAmounts(10_000_000, 1_500_000, 3_000_000);
            Assert.Equal(8_500_000, after);
            Assert.Equal(5_500_000, remain);

            // Case âm: Chiết khấu > Tổng tiền
            var badDisc = Assert.IsType<BadRequestObjectResult>(await api2.SaveOrderPo(new OrderPoReq
            {
                OrderPoNo = "PO-BAD-01", TotalValOrdActual = 1_000_000, TotalValDiscountActual = 2_000_000
            }));
            Assert.Equal("Ord_Ord_OrderPO_DiscountExceedsTotal", ReadJsonProp(badDisc.Value, "errorCode"));

            // Case dương: Tạo đơn PENDING -> kiểm tra tính đúng afterDiscount & remain -> duyệt -> chặn duyệt lại & chặn xóa
            var okSave = Assert.IsType<OkObjectResult>(await api2.SaveOrderPo(new OrderPoReq
            {
                OrderPoNo = "PO-TEST-99", AreaCode = "MB-HN", DealerCode = "KH-DL-001", DealerSubName = "Garage Test",
                TotalValOrdActual = 20_000_000, TotalValDiscountActual = 2_000_000, TotalValPaid = 5_000_000, OrdStatus = "PENDING"
            }));
            var id = int.Parse(ReadJsonProp(okSave.Value, "id")!);
            var saveJson = JsonSerializer.Serialize(okSave.Value);
            Assert.Contains("18000000", saveJson);
            Assert.Contains("13000000", saveJson);

            Assert.IsType<OkObjectResult>(await api2.ApproveOrderPo(id));

            // Lưu đơn không được tự đổi trạng thái, cũng không đổi được tổng tiền sau khi duyệt; tiền đã trả thì cập nhật được
            OrderPoReq Edit(decimal total, decimal paid, string? st) => new() { Id = id, OrderPoNo = "PO-TEST-99", TotalValOrdActual = total, TotalValDiscountActual = 2_000_000, TotalValPaid = paid, OrdStatus = st };
            Assert.Equal("Ord_Ord_OrderPO_InvalidStatusTransition", ReadJsonProp(Assert.IsType<BadRequestObjectResult>(await api2.SaveOrderPo(Edit(20_000_000, 0, "FINISH"))).Value, "errorCode"));
            Assert.Equal("Ord_Ord_OrderPO_LockedAfterApprove", ReadJsonProp(Assert.IsType<BadRequestObjectResult>(await api2.SaveOrderPo(Edit(90_000_000, 0, null))).Value, "errorCode"));
            db.ChangeTracker.Clear();
            Assert.IsType<OkObjectResult>(await api2.SaveOrderPo(Edit(20_000_000, 18_000_000, null)));
            var paid = await db.OrderPos.AsNoTracking().FirstAsync(o => o.Id == id);
            Assert.Equal(("APPROVE", 0m), (paid.OrdStatus, paid.TotalValRemain));
            Assert.IsType<BadRequestObjectResult>(await api2.ChangeOrderPoStatus(id, new OrderStatusReq { OrdStatus = "FINISH" }));

            // Duyệt lần 2 -> 400
            var badReApprove = Assert.IsType<BadRequestObjectResult>(await api2.ApproveOrderPo(id));
            Assert.Equal("Ord_Ord_OrderPO_InvalidStatusTransition", ReadJsonProp(badReApprove.Value, "errorCode"));

            // Xóa đơn đã duyệt -> 400
            var badDel = Assert.IsType<BadRequestObjectResult>(await api2.DeleteOrderPo(id));
            Assert.Equal("Ord_Ord_OrderPO_CannotDeleteApproved", ReadJsonProp(badDel.Value, "errorCode"));
        }
    }

    [Fact]
    public async Task Delete_BlockedWhenUsedInOrder_AndSeedNeverRevivesOrRepaints()
    {
        var (db, api1, api2, conn) = await NewEnvAsync();
        using (conn)
        {
            var sku = await db.Products.FirstAsync(p => p.Code == "PT-GAT-MUA-24");
            var cust = await db.Customers.FirstAsync(c => c.DTimeUsed == null);
            var po = Assert.IsType<OkObjectResult>(await api2.SaveOrderPo(new OrderPoReq { OrderPoNo = "PO-DEL-1", CustomerCode = cust.CustomerCode, Items = [new() { ProductCode = sku.Code, Qty = 1, UnitPrice = 100_000 }] }));
            Assert.Equal("Mst_Product_Delete_UsedInOrder", ReadJsonProp(Assert.IsType<BadRequestObjectResult>(await api1.DeleteProducts(new IdListReq { Ids = [sku.Id] })).Value, "errorCode"));
            Assert.Equal("Mst_Customer_Delete_UsedInOrder", ReadJsonProp(Assert.IsType<BadRequestObjectResult>(await api1.DeleteCustomer(cust.Id)).Value, "errorCode"));

            // Khởi động lại: hàng mẫu đã xóa không quay lại, ảnh người dùng tải lên và ô ảnh trống giữ nguyên
            Assert.IsType<OkObjectResult>(await api2.DeleteOrderPo(int.Parse(ReadJsonProp(po.Value, "id")!)));
            db.OrderPos.RemoveRange(db.OrderPos.Where(x => x.ProductCode == sku.Code || x.Items.Any(i => i.ProductCode == sku.Code)));
            db.BomLines.RemoveRange(db.BomLines.Where(x => x.ComponentCode == sku.Code));
            await db.SaveChangesAsync();
            Assert.IsType<OkObjectResult>(await api1.DeleteProducts(new IdListReq { Ids = [sku.Id] }));
            var two = await db.Products.OrderBy(p => p.Id).Take(2).ToListAsync();
            two[0].ImageUrl = "/api/v1/media/123"; two[1].ImageUrl = null;
            await db.SaveChangesAsync();
            await Seeder.SeedAsync(db);
            db.ChangeTracker.Clear();
            Assert.False(await db.Products.AnyAsync(p => p.Code == "PT-GAT-MUA-24"));
            Assert.Equal("/api/v1/media/123", (await db.Products.FirstAsync(p => p.Id == two[0].Id)).ImageUrl);
            Assert.Null((await db.Products.FirstAsync(p => p.Id == two[1].Id)).ImageUrl);
        }
    }

    [Fact]
    public async Task LoadData_Hierarchy_And_QuickAddUnit_Guards()
    {
        var (db, api1, _, conn) = await NewEnvAsync();
        using (conn)
        {
            var loadOk = Assert.IsType<OkObjectResult>(await api1.LoadProductHierarchy("PT-LOC-DAU"));
            var json = JsonSerializer.Serialize(loadOk.Value);
            Assert.Contains("PT-LOC-DAU", json);
            Assert.Contains("PT-LOC-DAU-OEM", json);
            Assert.Contains("ROOTBASEPRD", json);
            Assert.Contains("BASEPRD", json);

            // SP có FlagSerial = '1' (PT-ACQUY) -> chặn thêm ĐVT quy đổi
            var serialProd = await db.Products.FirstAsync(p => p.Code == "PT-ACQUY");
            var badUnit = Assert.IsType<BadRequestObjectResult>(await api1.AddProductUnit(serialProd.Id, new ProductUnitReq { UnitCode = "thùng", ValConvert = 5 }));
            Assert.Equal("Mst_Product_SerialCannotHaveUnits", ReadJsonProp(badUnit.Value, "errorCode"));
        }
    }

    [Fact]
    public async Task MigrateSqliteAuto_IsIdempotentOnRestart()
    {
        var (db, _, _, conn) = await NewEnvAsync();
        using (conn)
        {
            await Seeder.SeedAsync(db); // chạy lần 2 trên cùng DB -> không lỗi schema/duplicate
            Assert.True(await db.MstAreas.CountAsync() >= 8);
            Assert.True(await db.OrderPos.CountAsync() >= 5);
        }
    }
}
