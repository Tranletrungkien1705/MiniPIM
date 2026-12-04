using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Models;

namespace MiniPIM.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Demo PIM", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
        }
        if (!await db.Groups.AnyAsync())
        {
            // Danh mục chuẩn phụ tùng ô tô — nguồn master cấp cho MiniWMS/MiniDMS/MiniStamp.
            db.Groups.AddRange(
                new ProductGroup { Code = "BDG", Name = "Bảo dưỡng" },
                new ProductGroup { Code = "PHANH", Name = "Hệ thống phanh" },
                new ProductGroup { Code = "DIEN", Name = "Hệ thống điện" },
                new ProductGroup { Code = "DONGCO", Name = "Động cơ" },
                new ProductGroup { Code = "LOP", Name = "Lốp & vành" });
            await db.SaveChangesAsync();
        }
        if (!await db.Products.AnyAsync())
        {
            var groups = await db.Groups.ToListAsync();
            int GId(string c) => groups.First(g => g.Code == c).Id;
            var items = new (string code, string name, string nameEn, string grp, string brandCode, string brandName, string uom, decimal cost, decimal sale, string origin, (string k, string v)[] attrs)[]
            {
                ("PT-LOC-DAU", "Lọc dầu động cơ", "Engine Oil Filter", "BDG", "MOBIS", "Hyundai Mobis", "cái", 85_000, 150_000, "Hàn Quốc", new[]{("Hãng","Hyundai Mobis"),("Mã OEM","26300-35505"),("Xuất xứ","Hàn Quốc")}),
                ("PT-LOC-GIO", "Lọc gió động cơ", "Engine Air Filter", "BDG", "MOBIS", "Hyundai Mobis", "cái", 120_000, 220_000, "Hàn Quốc", new[]{("Hãng","Hyundai Mobis"),("Mã OEM","28113-2S000")}),
                ("PT-DAU-NHOT", "Dầu nhớt 5W-30 (1L)", "Engine Oil 5W-30 1L", "BDG", "CASTROL", "Castrol", "lít", 130_000, 210_000, "Singapore", new[]{("Cấp","API SN"),("Độ nhớt","5W-30")}),
                ("PT-BUGI", "Bugi đánh lửa", "Iridium Spark Plug", "DIEN", "DENSO", "Denso", "cái", 90_000, 160_000, "Nhật Bản", new[]{("Loại","Iridium"),("Khe hở","1.0mm")}),
                ("PT-ACQUY", "Ắc quy 12V-60Ah", "Battery 12V-60Ah", "DIEN", "GS", "GS Battery", "cái", 1_350_000, 1_950_000, "Việt Nam", new[]{("Điện áp","12V"),("Dung lượng","60Ah")}),
                ("PT-BONG-DEN", "Bóng đèn pha H4", "Headlight Bulb H4", "DIEN", "OSRAM", "Osram", "cái", 110_000, 200_000, "Đức", new[]{("Chuẩn","H4"),("Công suất","60/55W")}),
                ("PT-MA-PHANH-TR", "Má phanh trước", "Front Brake Pad Set", "PHANH", "BREMBO", "Brembo", "bộ", 480_000, 780_000, "Ý", new[]{("Vị trí","Trước"),("Chất liệu","Ceramic")}),
                ("PT-DIA-PHANH", "Đĩa phanh trước", "Front Brake Disc", "PHANH", "BREMBO", "Brembo", "cái", 950_000, 1_450_000, "Ý", new[]{("Đường kính","305mm")}),
                ("PT-DAY-CUROA", "Dây curoa tổng", "Serpentine Belt 6PK", "DONGCO", "GATES", "Gates", "cái", 380_000, 620_000, "Mỹ", new[]{("Số rãnh","6PK")}),
                ("PT-LOP", "Lốp 215/60R17", "Tire 215/60R17", "LOP", "MICHELIN", "Michelin", "cái", 1_850_000, 2_650_000, "Thái Lan", new[]{("Kích thước","215/60R17"),("Hãng","Michelin")}),
            };
            foreach (var it in items)
            {
                var p = new Product
                {
                    Code = it.code, ProductCodeUser = it.code, ProductCodeRoot = it.code, ProductCodeBase = it.code,
                    ProductType = "PRODUCT", ProductLevelSys = "ROOTPRD",
                    Name = it.name, ProductNameEn = it.nameEn, GroupId = GId(it.grp),
                    BrandCode = it.brandCode, BrandName = it.brandName,
                    Uom = it.uom, ValConvert = 1, VatRateCode = "VAT10",
                    CostPrice = it.cost, SalePrice = it.sale,
                    FlagSell = "1", FlagBuy = "1",
                    QtyMinSt = 5, QtyEffSt = 20, QtyMaxSt = 100,
                    FlagSerial = it.code == "PT-ACQUY" ? "1" : "0", FlagLot = it.code == "PT-DAY-CUROA" ? "1" : "0",
                    ProductOrigin = it.origin, ProductStd = "OEM-ISO9001", ProductExpiry = "36 tháng",
                    Barcode = "893" + Math.Abs(it.code.GetHashCode()).ToString().PadLeft(10, '0')[..10],
                    Description = $"Phụ tùng chính hãng — {it.name}",
                    CodeGuid = Guid.NewGuid().ToString("N"),
                    CreateBy = "system", LuBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                    Attributes = it.attrs.Select(a => new ProductAttribute { Name = a.k, Value = a.v }).ToList()
                };
                if (it.code == "PT-DAU-NHOT")
                {
                    p.Units.Add(new ProductUnit { UnitCode = "can 4L", ValConvert = 4, UpBuy = 500_000, UpSell = 800_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
                    p.Units.Add(new ProductUnit { UnitCode = "thùng 12L", ValConvert = 12, UpBuy = 1_450_000, UpSell = 2_300_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
                }
                else if (it.code == "PT-LOC-DAU")
                {
                    p.Units.Add(new ProductUnit { UnitCode = "hộp 10 cái", ValConvert = 10, UpBuy = 820_000, UpSell = 1_420_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
                }
                db.Products.Add(p);
            }
            // 1 sản phẩm cấp BASEPRD cùng nhóm gốc PT-LOC-DAU (phục vụ LoadData.cshtml & Tab Hàng hóa cùng loại theo ProductCodeRoot).
            db.Products.Add(new Product
            {
                Code = "PT-LOC-DAU-OEM", ProductCodeUser = "PT-LOC-DAU-OEM",
                ProductCodeRoot = "PT-LOC-DAU", ProductCodeBase = "PT-LOC-DAU-OEM",
                ProductType = "PRODUCT", ProductLevelSys = "BASEPRD",
                Name = "Lọc dầu động cơ (bản OEM hộp giấy)", ProductNameEn = "Engine Oil Filter OEM Box",
                GroupId = GId("BDG"), BrandCode = "MOBIS", BrandName = "Hyundai Mobis",
                Uom = "cái", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 78_000, SalePrice = 138_000,
                FlagSell = "1", FlagBuy = "1", QtyMinSt = 5, QtyEffSt = 15, QtyMaxSt = 80,
                ProductOrigin = "Hàn Quốc", ProductStd = "OEM-ISO9001", ProductExpiry = "36 tháng",
                CodeGuid = Guid.NewGuid().ToString("N"),
                Description = "Biến thể BASEPRD cùng dòng Lọc dầu động cơ",
                CreateBy = "system", LuBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Attributes = [new() { Name = "Phiên bản", Value = "OEM" }],
                Units = [new() { UnitCode = "thùng 20 cái", ValConvert = 20, UpBuy = 1_500_000, UpSell = 2_600_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" }]
            });
            // 1 sản phẩm có BOM (bộ bảo dưỡng cấp 1 = gói combo).
            db.Products.Add(new Product
            {
                Code = "COMBO-BD1", ProductCodeUser = "COMBO-BD1", ProductCodeRoot = "COMBO-BD1", ProductCodeBase = "COMBO-BD1",
                ProductType = "COMBO", ProductLevelSys = "ROOTPRD",
                Name = "Gói bảo dưỡng cấp 1", ProductNameEn = "Level 1 Maintenance Combo", GroupId = GId("BDG"),
                BrandCode = "MOBIS", BrandName = "Hyundai Mobis",
                Uom = "gói", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 300_000, SalePrice = 520_000,
                FlagSell = "1", FlagBuy = "0",
                QtyMinSt = 0, QtyEffSt = 1, QtyMaxSt = 50,
                Description = "Gói combo bảo dưỡng định kỳ 5.000km",
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Bom =
                [
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-LOC-DAU", ComponentCodeUser = "PT-LOC-DAU", ComponentName = "Lọc dầu động cơ", Quantity = 1, Uom = "cái", UpBuy = 85_000, UpSell = 150_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-DAU-NHOT", ComponentCodeUser = "PT-DAU-NHOT", ComponentName = "Dầu nhớt 5W-30", Quantity = 4, Uom = "lít", UpBuy = 130_000, UpSell = 210_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-LOC-GIO", ComponentCodeUser = "PT-LOC-GIO", ComponentName = "Lọc gió động cơ", Quantity = 1, Uom = "cái", UpBuy = 120_000, UpSell = 220_000, FlagActive = "1", LogLUBy = "system" },
                ]
            });
            await db.SaveChangesAsync();
        }
        else
        {
            // Bổ sung giá trị mặc định cho sản phẩm đã seed từ DB cũ (chưa có ProductCodeUser/ProductType/ProductLevelSys).
            var legacy = await db.Products.Where(p => p.ProductCodeUser == null || p.ProductCodeUser == "").ToListAsync();
            if (legacy.Count > 0)
            {
                foreach (var p in legacy)
                {
                    p.ProductCodeUser = p.Code;
                    p.ProductCodeRoot ??= p.Code;
                    p.ProductCodeBase ??= p.Code;
                    if (string.IsNullOrWhiteSpace(p.ProductType)) p.ProductType = p.Code.StartsWith("COMBO") ? "COMBO" : "PRODUCT";
                    if (string.IsNullOrWhiteSpace(p.ProductLevelSys)) p.ProductLevelSys = "ROOTPRD";
                    if (p.ValConvert <= 0) p.ValConvert = 1;
                }
                await db.SaveChangesAsync();
            }

            // Bổ sung đơn giá UpBuy/UpSell và ComponentCodeUser cho các dòng BomLines cũ nếu chưa có.
            var legacyBom = await db.BomLines.Include(b => b.Product)
                .Where(b => b.ComponentCode != "" && (b.UpBuy == 0 && b.UpSell == 0 || b.ComponentCodeUser == null))
                .ToListAsync();
            if (legacyBom.Count > 0)
            {
                var allProds = await db.Products.ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
                foreach (var b in legacyBom)
                {
                    b.ProductCodeParent ??= b.Product?.Code;
                    b.ComponentCodeUser ??= b.ComponentCode;
                    if (allProds.TryGetValue(b.ComponentCode, out var cp))
                    {
                        if (b.UpBuy == 0) b.UpBuy = cp.CostPrice;
                        if (b.UpSell == 0) b.UpSell = cp.SalePrice;
                        b.ComponentCodeUser = cp.ProductCodeUser ?? cp.Code;
                    }
                }
                await db.SaveChangesAsync();
            }
        }

        if (!await db.Customers.AnyAsync())
        {
            db.Customers.AddRange(
                new Customer
                {
                    CustomerCodeSys = "CTMSYS0001", CustomerCode = "KH-DL-001", CustomerType = "TOCHUC",
                    CustomerName = "Công ty TNHH Garage Ô tô Thăng Long", CustomerNameEn = "Thang Long Auto Garage Co., Ltd",
                    CustomerGrpCode = "VIP,DAILY", CustomerGrpName = "Khách VIP, Đại lý cấp 1",
                    CustomerSourceCode = "TRUCTIEP", CustomerSourceName = "Kinh doanh trực tiếp",
                    CustomerGender = "OTHER", CustomerPhoneNo = "02437891234", CustomerMobilePhone = "0912345678",
                    CustomerEmail = "sales@thanglongauto.vn", CustomerAddress = "Số 88 Phạm Hùng, Nam Từ Liêm",
                    ProvinceCode = "HN", ProvinceName = "Hà Nội", DistrictCode = "HN-NTL", DistrictName = "Quận Nam Từ Liêm",
                    WardCode = "HN-NTL-MT", WardName = "Phường Mỹ Đình 1", AreaCode = "MB", AreaName = "Miền Bắc",
                    GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0108123456",
                    TaxCode = "0108123456", Mst = "0108123456",
                    BankCode = "VCB", BankName = "Vietcombank Chi nhánh Thăng Long", BankAccountNo = "0491000123456",
                    RepresentName = "Nguyễn Văn Hùng", RepresentPosition = "Giám đốc", UserCodeOwner = "kien",
                    ContactName = "Trần Minh Tuấn", ContactPhone = "0912345679", ContactEmail = "tuan.tm@thanglongauto.vn",
                    Fax = "02437891235", CustomerDateOfBirth = "2018-05-10", Facebook = "fb.com/thanglongauto",
                    InvoiceCustomerName = "Nguyễn Văn Hùng", InvoiceOrgName = "Công ty TNHH Garage Ô tô Thăng Long",
                    InvoiceCustomerAddress = "Số 88 Phạm Hùng, Mỹ Đình 1, Nam Từ Liêm, Hà Nội", InvoiceEmailSend = "ketoan@thanglongauto.vn",
                    FlagDealer = "1", FlagSupplier = "0", FlagShipper = "0", FlagEndUser = "0", FlagBank = "0", FlagInsurrance = "0",
                    FlagActive = "1", NetworkNntFullName = "Chi nhánh Hà Nội", Remark = "Đại lý trọng điểm khu vực Hà Nội"
                },
                new Customer
                {
                    CustomerCodeSys = "CTMSYS0002", CustomerCode = "KH-NCC-001", CustomerType = "TOCHUC",
                    CustomerName = "Công ty CP Phụ tùng Hyundai Thành Công", CustomerNameEn = "HTC Auto Parts JSC",
                    CustomerGrpCode = "NCC", CustomerGrpName = "Nhà cung cấp chính hãng",
                    CustomerSourceCode = "DOITAC", CustomerSourceName = "Đối tác chiến lược",
                    CustomerGender = "OTHER", CustomerPhoneNo = "02439998888", CustomerMobilePhone = "0988776655",
                    CustomerEmail = "supply@htcparts.vn", CustomerAddress = "Tầng 12, Tòa nhà Thành Công, Cầu Giấy",
                    ProvinceCode = "HN", ProvinceName = "Hà Nội", DistrictCode = "HN-CG", DistrictName = "Quận Cầu Giấy",
                    WardCode = "HN-CG-DV", WardName = "Phường Dịch Vọng", AreaCode = "MB", AreaName = "Miền Bắc",
                    GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0104567890",
                    TaxCode = "0104567890", Mst = "0104567890",
                    BankCode = "BIDV", BankName = "BIDV Cầu Giấy", BankAccountNo = "2151000987654",
                    RepresentName = "Lê Hoàng Nam", RepresentPosition = "Phó Tổng Giám đốc", UserCodeOwner = "admin",
                    ContactName = "Phạm Thị Hoa", ContactPhone = "0988776600", ContactEmail = "hoa.pt@htcparts.vn",
                    CustomerDateOfBirth = "2012-03-15",
                    InvoiceCustomerName = "Phạm Thị Hoa", InvoiceOrgName = "Công ty CP Phụ tùng Hyundai Thành Công",
                    InvoiceCustomerAddress = "Cầu Giấy, Hà Nội", InvoiceEmailSend = "hoadon@htcparts.vn",
                    FlagDealer = "0", FlagSupplier = "1", FlagShipper = "0", FlagEndUser = "0", FlagBank = "0", FlagInsurrance = "0",
                    FlagActive = "1", NetworkNntFullName = "Trụ sở chính", Remark = "Nhà cung cấp phụ tùng Mobis"
                },
                new Customer
                {
                    CustomerCodeSys = "CTMSYS0003", CustomerCode = "KH-CN-001", CustomerType = "CANHAN",
                    CustomerName = "Phạm Quốc Khánh", CustomerNameEn = "Pham Quoc Khanh",
                    CustomerGrpCode = "LE", CustomerGrpName = "Khách hàng lẻ",
                    CustomerSourceCode = "WEBSITE", CustomerSourceName = "Website / Online",
                    CustomerGender = "MALE", CustomerPhoneNo = "", CustomerMobilePhone = "0904112233",
                    CustomerEmail = "khanh.pq@gmail.com", CustomerAddress = "125 Nguyễn Văn Linh, Quận 7",
                    ProvinceCode = "HCM", ProvinceName = "TP. Hồ Chí Minh", DistrictCode = "HCM-Q7", DistrictName = "Quận 7",
                    WardCode = "HCM-Q7-TP", WardName = "Phường Tân Phong", AreaCode = "MN", AreaName = "Miền Nam",
                    GovIdType = "CCCD", GovIdTypeName = "Căn cước công dân", GovIdCardNo = "079091002345",
                    CustomerDateOfBirth = "1991-09-02", UserCodeOwner = "kien",
                    ContactName = "Phạm Quốc Khánh", ContactPhone = "0904112233", ContactEmail = "khanh.pq@gmail.com",
                    FlagDealer = "0", FlagSupplier = "0", FlagShipper = "0", FlagEndUser = "1", FlagBank = "0", FlagInsurrance = "0",
                    FlagActive = "1", NetworkNntFullName = "Chi nhánh TP.HCM", Remark = "Chủ xe SantaFe 2022"
                },
                new Customer
                {
                    CustomerCodeSys = "CTMSYS0004", CustomerCode = "KH-GH-001", CustomerType = "TOCHUC",
                    CustomerName = "Công ty Vận tải Nhanh Miền Trung", CustomerNameEn = "Central Express Logistics",
                    CustomerGrpCode = "DOITAC", CustomerGrpName = "Đối tác vận chuyển",
                    CustomerSourceCode = "GIOITHIEU", CustomerSourceName = "Giới thiệu",
                    CustomerGender = "OTHER", CustomerPhoneNo = "02363888999", CustomerMobilePhone = "0935224466",
                    CustomerEmail = "ops@centralexpress.vn", CustomerAddress = "45 Nguyễn Hữu Thọ, Hải Châu",
                    ProvinceCode = "DN", ProvinceName = "Đà Nẵng", DistrictCode = "DN-HC", DistrictName = "Quận Hải Châu",
                    WardCode = "DN-HC-HT", WardName = "Phường Hòa Thuận Tây", AreaCode = "MT", AreaName = "Miền Trung",
                    GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0401987654",
                    TaxCode = "0401987654", Mst = "0401987654",
                    BankCode = "TCB", BankName = "Techcombank Đà Nẵng", BankAccountNo = "19034567890011",
                    RepresentName = "Võ Thanh Bình", RepresentPosition = "Giám đốc vận hành", UserCodeOwner = "admin",
                    ContactName = "Ngô Thị Lan", ContactPhone = "0935224477", ContactEmail = "lan.nt@centralexpress.vn",
                    FlagDealer = "0", FlagSupplier = "0", FlagShipper = "1", FlagEndUser = "0", FlagBank = "0", FlagInsurrance = "0",
                    FlagActive = "1", NetworkNntFullName = "Chi nhánh Đà Nẵng", Remark = "Giao vận tuyến Bắc - Trung - Nam"
                },
                new Customer
                {
                    CustomerCodeSys = "CTMSYS0005", CustomerCode = "KH-BH-001", CustomerType = "TOCHUC",
                    CustomerName = "Tổng Công ty Bảo hiểm Bảo Việt - CN Hà Nội", CustomerNameEn = "Bao Viet Insurance Hanoi",
                    CustomerGrpCode = "BAOHIEM", CustomerGrpName = "Đối tác Bảo hiểm",
                    CustomerSourceCode = "DOITAC", CustomerSourceName = "Đối tác chiến lược",
                    CustomerGender = "OTHER", CustomerPhoneNo = "02438262626", CustomerMobilePhone = "0966554433",
                    CustomerEmail = "claim@baoviet.vn", CustomerAddress = "104 Trần Hưng Đạo, Hoàn Kiếm",
                    ProvinceCode = "HN", ProvinceName = "Hà Nội", DistrictCode = "HN-HK", DistrictName = "Quận Hoàn Kiếm",
                    WardCode = "HN-HK-CN", WardName = "Phường Cửa Nam", AreaCode = "MB", AreaName = "Miền Bắc",
                    TaxCode = "0100111761", Mst = "0100111761",
                    RepresentName = "Đặng Thu Hà", RepresentPosition = "Trưởng phòng bồi thường", UserCodeOwner = "kien",
                    ContactName = "Đặng Thu Hà", ContactPhone = "0966554433", ContactEmail = "ha.dt@baoviet.vn",
                    FlagDealer = "0", FlagSupplier = "0", FlagShipper = "0", FlagEndUser = "0", FlagBank = "0", FlagInsurrance = "1",
                    FlagActive = "1", NetworkNntFullName = "Chi nhánh Hà Nội", Remark = "Bảo hiểm vật chất xe liên kết",
                    ListOfCustDynamicFieldValue = "{\"KENH_ZALO\":\"baoviet_claim_hn\"}", CreateBy = "system", LuBy = "system"
                });
            await db.SaveChangesAsync();
        }

        if (!await db.MstAreas.AnyAsync())
        {
            db.MstAreas.AddRange(
                new MstArea { AreaCode = "MB", AreaCodeUser = "MB", AreaCodeParent = "", AreaBUCode = "MB", AreaBUPattern = "MB", AreaLevel = 1, AreaName = "Miền Bắc", AreaDesc = "Khu vực thị trường Miền Bắc", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MB-HN", AreaCodeUser = "MB-HN", AreaCodeParent = "MB", AreaBUCode = "MB-HN", AreaBUPattern = "MB/MB-HN", AreaLevel = 2, AreaName = "Hà Nội & Lân cận", AreaDesc = "Vùng Hà Nội, Bắc Ninh, Hưng Yên", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MB-HP", AreaCodeUser = "MB-HP", AreaCodeParent = "MB", AreaBUCode = "MB-HP", AreaBUPattern = "MB/MB-HP", AreaLevel = 2, AreaName = "Duyên hải Bắc Bộ", AreaDesc = "Hải Phòng, Quảng Ninh", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MT", AreaCodeUser = "MT", AreaCodeParent = "", AreaBUCode = "MT", AreaBUPattern = "MT", AreaLevel = 1, AreaName = "Miền Trung", AreaDesc = "Khu vực thị trường Miền Trung", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MT-DN", AreaCodeUser = "MT-DN", AreaCodeParent = "MT", AreaBUCode = "MT-DN", AreaBUPattern = "MT/MT-DN", AreaLevel = 2, AreaName = "Đà Nẵng - Quảng Nam", AreaDesc = "Trung tâm Miền Trung", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MN", AreaCodeUser = "MN", AreaCodeParent = "", AreaBUCode = "MN", AreaBUPattern = "MN", AreaLevel = 1, AreaName = "Miền Nam", AreaDesc = "Khu vực thị trường Miền Nam", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MN-HCM", AreaCodeUser = "MN-HCM", AreaCodeParent = "MN", AreaBUCode = "MN-HCM", AreaBUPattern = "MN/MN-HCM", AreaLevel = 2, AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ", AreaDesc = "TP.HCM, Bình Dương, Đồng Nai", FlagActive = "1", LogLUBy = "system" },
                new MstArea { AreaCode = "MN-CT", AreaCodeUser = "MN-CT", AreaCodeParent = "MN", AreaBUCode = "MN-CT", AreaBUPattern = "MN/MN-CT", AreaLevel = 2, AreaName = "Tây Nam Bộ", AreaDesc = "Cần Thơ và các tỉnh ĐBSCL", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.CustomerGroups.AnyAsync())
        {
            db.CustomerGroups.AddRange(
                new CustomerGroup { CustomerGrpCode = "VIP", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "VIP", CustomerGrpBUPattern = "ALL/VIP", CustomerGrpLevel = 1, CustomerGrpName = "Khách VIP", CustomerGrpDesc = "Khách hàng doanh số cao", FlagActive = "1", LogLUBy = "system" },
                new CustomerGroup { CustomerGrpCode = "DAILY", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "DAILY", CustomerGrpBUPattern = "ALL/DAILY", CustomerGrpLevel = 1, CustomerGrpName = "Đại lý cấp 1", CustomerGrpDesc = "Hệ thống đại lý phân phối phụ tùng", FlagActive = "1", LogLUBy = "system" },
                new CustomerGroup { CustomerGrpCode = "NCC", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "NCC", CustomerGrpBUPattern = "ALL/NCC", CustomerGrpLevel = 1, CustomerGrpName = "Nhà cung cấp chính hãng", CustomerGrpDesc = "Đối tác cung ứng OEM/Mobis", FlagActive = "1", LogLUBy = "system" },
                new CustomerGroup { CustomerGrpCode = "LE", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "LE", CustomerGrpBUPattern = "ALL/LE", CustomerGrpLevel = 1, CustomerGrpName = "Khách hàng lẻ", CustomerGrpDesc = "Chủ xe mua trực tiếp", FlagActive = "1", LogLUBy = "system" },
                new CustomerGroup { CustomerGrpCode = "DOITAC", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "DOITAC", CustomerGrpBUPattern = "ALL/DOITAC", CustomerGrpLevel = 1, CustomerGrpName = "Đối tác vận chuyển", CustomerGrpDesc = "Đơn vị logistics & giao nhận", FlagActive = "1", LogLUBy = "system" },
                new CustomerGroup { CustomerGrpCode = "BAOHIEM", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "BAOHIEM", CustomerGrpBUPattern = "ALL/BAOHIEM", CustomerGrpLevel = 1, CustomerGrpName = "Đối tác Bảo hiểm", CustomerGrpDesc = "Công ty bảo hiểm xe cơ giới", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.CustomerSources.AnyAsync())
        {
            db.CustomerSources.AddRange(
                new CustomerSource { CustomerSourceCode = "TRUCTIEP", CustomerSourceCodeParent = "ALL", CustomerSourceBUCode = "TRUCTIEP", CustomerSourceBUPattern = "ALL/TRUCTIEP", CustomerSourceLevel = 1, CustomerSourceName = "Kinh doanh trực tiếp", CustomerSourceDesc = "Đội ngũ sale tiếp cận trực tiếp", FlagActive = "1", LogLUBy = "system" },
                new CustomerSource { CustomerSourceCode = "DOITAC", CustomerSourceCodeParent = "ALL", CustomerSourceBUCode = "DOITAC", CustomerSourceBUPattern = "ALL/DOITAC", CustomerSourceLevel = 1, CustomerSourceName = "Đối tác chiến lược", CustomerSourceDesc = "Nguồn từ đối tác hãng/đại lý", FlagActive = "1", LogLUBy = "system" },
                new CustomerSource { CustomerSourceCode = "WEBSITE", CustomerSourceCodeParent = "ALL", CustomerSourceBUCode = "WEBSITE", CustomerSourceBUPattern = "ALL/WEBSITE", CustomerSourceLevel = 1, CustomerSourceName = "Website / Online", CustomerSourceDesc = "Đăng ký qua cổng thương mại điện tử", FlagActive = "1", LogLUBy = "system" },
                new CustomerSource { CustomerSourceCode = "GIOITHIEU", CustomerSourceCodeParent = "ALL", CustomerSourceBUCode = "GIOITHIEU", CustomerSourceBUPattern = "ALL/GIOITHIEU", CustomerSourceLevel = 1, CustomerSourceName = "Giới thiệu", CustomerSourceDesc = "Khách cũ giới thiệu", FlagActive = "1", LogLUBy = "system" },
                new CustomerSource { CustomerSourceCode = "HOTLINE", CustomerSourceCodeParent = "ALL", CustomerSourceBUCode = "HOTLINE", CustomerSourceBUPattern = "ALL/HOTLINE", CustomerSourceLevel = 1, CustomerSourceName = "Tổng đài / Hotline", CustomerSourceDesc = "Liên hệ qua tổng đài CSKH", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.CustomerDynamicFields.AnyAsync())
        {
            db.CustomerDynamicFields.AddRange(
                new CustomerDynamicField { Code = "BIENSO", Title = "Biển số xe", DataType = 1, ControlType = 1, DefaultValue = "", FlagActive = "1", LogLUBy = "system" },
                new CustomerDynamicField { Code = "DONGXE", Title = "Dòng xe sở hữu", DataType = 1, ControlType = 1, DefaultValue = "Hyundai SantaFe", FlagActive = "1", LogLUBy = "system" },
                new CustomerDynamicField { Code = "HANMUC_CN", Title = "Hạn mức công nợ (VNĐ)", DataType = 3, ControlType = 1, DefaultValue = "50000000", FlagActive = "1", LogLUBy = "system" },
                new CustomerDynamicField { Code = "KENH_ZALO", Title = "Kênh Zalo OA", DataType = 1, ControlType = 1, DefaultValue = "", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.OrderPos.AnyAsync())
        {
            db.OrderPos.AddRange(
                new OrderPo
                {
                    OrderPoNo = "PO-2026-0001", AreaCode = "MB-HN", AreaName = "Hà Nội & Lân cận",
                    DealerCode = "KH-DL-001", DealerSubName = "Garage Ô tô Thăng Long - Nam Từ Liêm", CustomerCode = "KH-DL-001",
                    ProductCode = "PT-LOC-DAU", ProductName = "Lọc dầu động cơ + Dầu nhớt 5W-30",
                    TotalValOrdActual = 45_000_000, TotalValDiscountActual = 2_250_000,
                    TotalPriceAfterDiscount = 42_750_000, TotalValPaid = 20_000_000, TotalValRemain = 22_750_000,
                    OrdStatus = "PENDING", OrderDate = "2026-04-01", Remark = "Đơn bổ sung tồn kho tháng 4", CreateBy = "kien"
                },
                new OrderPo
                {
                    OrderPoNo = "PO-2026-0002", AreaCode = "MB-HP", AreaName = "Duyên hải Bắc Bộ",
                    DealerCode = "DL-HP-01", DealerSubName = "Đại lý Phụ tùng Đất Cảng Hải Phòng", CustomerCode = "KH-DL-001",
                    ProductCode = "PT-ACQUY", ProductName = "Ắc quy 12V-60Ah (lô 30 bình)",
                    TotalValOrdActual = 58_500_000, TotalValDiscountActual = 3_500_000,
                    TotalPriceAfterDiscount = 55_000_000, TotalValPaid = 55_000_000, TotalValRemain = 0,
                    OrdStatus = "APPROVE", OrderDate = "2026-04-02", Remark = "Đã thanh toán 100% trước khi giao", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-2)
                },
                new OrderPo
                {
                    OrderPoNo = "PO-2026-0003", AreaCode = "MT-DN", AreaName = "Đà Nẵng - Quảng Nam",
                    DealerCode = "KH-GH-001", DealerSubName = "Trung tâm Dịch vụ Ô tô Miền Trung Đà Nẵng", CustomerCode = "KH-GH-001",
                    ProductCode = "PT-MA-PHANH-TR", ProductName = "Má phanh trước & Đĩa phanh Brembo",
                    TotalValOrdActual = 32_000_000, TotalValDiscountActual = 1_600_000,
                    TotalPriceAfterDiscount = 30_400_000, TotalValPaid = 15_000_000, TotalValRemain = 15_400_000,
                    OrdStatus = "DELIVERY", OrderDate = "2026-04-03", Remark = "Đang vận chuyển tuyến Bắc - Trung", CreateBy = "admin", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-1)
                },
                new OrderPo
                {
                    OrderPoNo = "PO-2026-0004", AreaCode = "MN-HCM", AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ",
                    DealerCode = "DL-HCM-07", DealerSubName = "Showroom Phụ tùng Sài Gòn Quận 7", CustomerCode = "KH-CN-001",
                    ProductCode = "COMBO-BD1", ProductName = "Gói bảo dưỡng cấp 1 (50 bộ)",
                    TotalValOrdActual = 26_000_000, TotalValDiscountActual = 1_000_000,
                    TotalPriceAfterDiscount = 25_000_000, TotalValPaid = 25_000_000, TotalValRemain = 0,
                    OrdStatus = "FINISH", OrderDate = "2026-03-28", Remark = "Đã nghiệm thu và quyết toán", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-5)
                },
                new OrderPo
                {
                    OrderPoNo = "PO-2026-0005", AreaCode = "MN-CT", AreaName = "Tây Nam Bộ",
                    DealerCode = "DL-CT-02", DealerSubName = "Garage Tây Đô Cần Thơ", CustomerCode = "KH-CN-001",
                    ProductCode = "PT-LOP", ProductName = "Lốp Michelin 215/60R17",
                    TotalValOrdActual = 21_200_000, TotalValDiscountActual = 0,
                    TotalPriceAfterDiscount = 21_200_000, TotalValPaid = 0, TotalValRemain = 21_200_000,
                    OrdStatus = "CANCEL", OrderDate = "2026-03-25", Remark = "Đại lý đổi quy cách lốp", CreateBy = "kien"
                });
            await db.SaveChangesAsync();
        }

        if (!await db.MstProvinces.AnyAsync())
        {
            db.MstProvinces.AddRange(
                new MstProvince { ProvinceCode = "HN", ProvinceName = "Hà Nội", FlagActive = "1", LogLUBy = "system" },
                new MstProvince { ProvinceCode = "HCM", ProvinceName = "TP. Hồ Chí Minh", FlagActive = "1", LogLUBy = "system" },
                new MstProvince { ProvinceCode = "DN", ProvinceName = "Đà Nẵng", FlagActive = "1", LogLUBy = "system" },
                new MstProvince { ProvinceCode = "HP", ProvinceName = "Hải Phòng", FlagActive = "1", LogLUBy = "system" },
                new MstProvince { ProvinceCode = "CT", ProvinceName = "Cần Thơ", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.MstDistricts.AnyAsync())
        {
            db.MstDistricts.AddRange(
                new MstDistrict { DistrictCode = "HN-NTL", ProvinceCode = "HN", DistrictName = "Quận Nam Từ Liêm", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "HN-CG", ProvinceCode = "HN", DistrictName = "Quận Cầu Giấy", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "HN-HK", ProvinceCode = "HN", DistrictName = "Quận Hoàn Kiếm", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "HCM-Q1", ProvinceCode = "HCM", DistrictName = "Quận 1", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "HCM-Q7", ProvinceCode = "HCM", DistrictName = "Quận 7", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "DN-HC", ProvinceCode = "DN", DistrictName = "Quận Hải Châu", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "HP-NQ", ProvinceCode = "HP", DistrictName = "Quận Ngô Quyền", FlagActive = "1", LogLUBy = "system" },
                new MstDistrict { DistrictCode = "CT-NK", ProvinceCode = "CT", DistrictName = "Quận Ninh Kiều", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.MstWards.AnyAsync())
        {
            db.MstWards.AddRange(
                new MstWard { WardCode = "HN-NTL-MT", ProvinceCode = "HN", DistrictCode = "HN-NTL", WardName = "Phường Mỹ Đình 1", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "HN-CG-DV", ProvinceCode = "HN", DistrictCode = "HN-CG", WardName = "Phường Dịch Vọng", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "HN-HK-CN", ProvinceCode = "HN", DistrictCode = "HN-HK", WardName = "Phường Cửa Nam", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "HCM-Q1-BN", ProvinceCode = "HCM", DistrictCode = "HCM-Q1", WardName = "Phường Bến Nghé", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "HCM-Q7-TP", ProvinceCode = "HCM", DistrictCode = "HCM-Q7", WardName = "Phường Tân Phong", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "DN-HC-HT", ProvinceCode = "DN", DistrictCode = "DN-HC", WardName = "Phường Hòa Thuận Tây", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "HP-NQ-MT", ProvinceCode = "HP", DistrictCode = "HP-NQ", WardName = "Phường Máy Tơ", FlagActive = "1", LogLUBy = "system" },
                new MstWard { WardCode = "CT-NK-TK", ProvinceCode = "CT", DistrictCode = "CT-NK", WardName = "Phường Tân An", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }

        if (!await db.MstGovIdTypes.AnyAsync())
        {
            db.MstGovIdTypes.AddRange(
                new MstGovIdType { GovIdType = "CCCD", GovIdTypeName = "Căn cước công dân", Remark = "Căn cước công dân gắn chip", FlagActive = "1", LogLUBy = "system" },
                new MstGovIdType { GovIdType = "CMND", GovIdTypeName = "Chứng minh nhân dân", Remark = "CMND 9/12 số", FlagActive = "1", LogLUBy = "system" },
                new MstGovIdType { GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", Remark = "Giấy chứng nhận đăng ký doanh nghiệp", FlagActive = "1", LogLUBy = "system" },
                new MstGovIdType { GovIdType = "HC", GovIdTypeName = "Hộ chiếu", Remark = "Hộ chiếu phổ thông", FlagActive = "1", LogLUBy = "system" });
            await db.SaveChangesAsync();
        }
    }

    /// <summary>
    /// Bẫy #28: EnsureCreated() là NO-OP khi file SQLite cũ đã tồn tại.
    /// Tự động tạo bảng mới (ProductUnits, Customers) và bổ sung cột mới cho Products/Customers theo kiểu idempotent.
    /// </summary>
    public static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;

        var createTables = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS "ProductUnits" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ProductUnits" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProductId" INTEGER NOT NULL,
                "UnitCode" TEXT NOT NULL DEFAULT '',
                "ValConvert" TEXT NOT NULL DEFAULT '1',
                "UpBuy" TEXT NOT NULL DEFAULT '0',
                "UpSell" TEXT NOT NULL DEFAULT '0',
                "FlagSell" TEXT NOT NULL DEFAULT '1',
                "FlagBuy" TEXT NOT NULL DEFAULT '1',
                "ProductLevelSys" TEXT NOT NULL DEFAULT 'L2PRD',
                CONSTRAINT "FK_ProductUnits_Products_ProductId" FOREIGN KEY ("ProductId") REFERENCES "Products" ("Id") ON DELETE CASCADE
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS "Customers" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Customers" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "CustomerCodeSys" TEXT NOT NULL DEFAULT '',
                "CustomerCode" TEXT NOT NULL DEFAULT '',
                "CustomerType" TEXT NOT NULL DEFAULT 'CANHAN',
                "CustomerGrpCode" TEXT NULL,
                "CustomerGrpName" TEXT NULL,
                "CustomerSourceCode" TEXT NULL,
                "CustomerSourceName" TEXT NULL,
                "CustomerName" TEXT NOT NULL DEFAULT '',
                "CustomerNameEn" TEXT NULL,
                "CustomerGender" TEXT NOT NULL DEFAULT 'MALE',
                "NetworkNntFullName" TEXT NULL,
                "CustomerPhoneNo" TEXT NULL,
                "CustomerMobilePhone" TEXT NULL,
                "CustomerEmail" TEXT NULL,
                "CustomerAddress" TEXT NULL,
                "ProvinceCode" TEXT NULL,
                "ProvinceName" TEXT NULL,
                "DistrictCode" TEXT NULL,
                "DistrictName" TEXT NULL,
                "WardCode" TEXT NULL,
                "WardName" TEXT NULL,
                "AreaCode" TEXT NULL,
                "AreaName" TEXT NULL,
                "CustomerAvatarName" TEXT NULL,
                "CustomerAvatarPath" TEXT NULL,
                "FlagCustomerAvatarPath" TEXT NOT NULL DEFAULT '0',
                "CustomerDateOfBirth" TEXT NULL,
                "GovIdType" TEXT NULL,
                "GovIdTypeName" TEXT NULL,
                "GovIdCardNo" TEXT NULL,
                "GovIdCardDate" TEXT NULL,
                "GovIdCardPlace" TEXT NULL,
                "TaxCode" TEXT NULL,
                "BankCode" TEXT NULL,
                "BankName" TEXT NULL,
                "BankAccountNo" TEXT NULL,
                "RepresentName" TEXT NULL,
                "RepresentPosition" TEXT NULL,
                "UserCodeOwner" TEXT NULL,
                "ContactName" TEXT NULL,
                "ContactPhone" TEXT NULL,
                "ContactEmail" TEXT NULL,
                "Fax" TEXT NULL,
                "Facebook" TEXT NULL,
                "InvoiceCustomerName" TEXT NULL,
                "InvoiceOrgName" TEXT NULL,
                "InvoiceCustomerAddress" TEXT NULL,
                "InvoiceEmailSend" TEXT NULL,
                "Mst" TEXT NULL,
                "FlagDealer" TEXT NOT NULL DEFAULT '0',
                "FlagSupplier" TEXT NOT NULL DEFAULT '0',
                "FlagShipper" TEXT NOT NULL DEFAULT '0',
                "FlagEndUser" TEXT NOT NULL DEFAULT '1',
                "FlagBank" TEXT NOT NULL DEFAULT '0',
                "FlagInsurrance" TEXT NOT NULL DEFAULT '0',
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "ListOfCustDynamicFieldValue" TEXT NULL,
                "Remark" TEXT NULL,
                "Gln" TEXT NULL,
                "Coordinates" TEXT NULL,
                "CreatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "UpdatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Customers_OrgId_CustomerCode" ON "Customers" ("OrgId", "CustomerCode")""",
            """CREATE INDEX IF NOT EXISTS "IX_ProductUnits_ProductId" ON "ProductUnits" ("ProductId")""",
            """
            CREATE TABLE IF NOT EXISTS "MstAreas" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstAreas" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "AreaCode" TEXT NOT NULL DEFAULT '',
                "AreaCodeUser" TEXT NULL,
                "AreaCodeParent" TEXT NULL,
                "AreaBUCode" TEXT NULL,
                "AreaBUPattern" TEXT NULL,
                "AreaLevel" INTEGER NOT NULL DEFAULT 1,
                "AreaName" TEXT NOT NULL DEFAULT '',
                "AreaDesc" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstAreas_OrgId_AreaCode" ON "MstAreas" ("OrgId", "AreaCode")""",
            """
            CREATE TABLE IF NOT EXISTS "CustomerGroups" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomerGroups" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "CustomerGrpCode" TEXT NOT NULL DEFAULT '',
                "CustomerGrpCodeParent" TEXT NULL,
                "CustomerGrpBUCode" TEXT NULL,
                "CustomerGrpBUPattern" TEXT NULL,
                "CustomerGrpLevel" INTEGER NOT NULL DEFAULT 1,
                "CustomerGrpName" TEXT NOT NULL DEFAULT '',
                "CustomerGrpDesc" TEXT NULL,
                "AvatarImageName" TEXT NULL,
                "AvatarImagePath" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_CustomerGroups_OrgId_CustomerGrpCode" ON "CustomerGroups" ("OrgId", "CustomerGrpCode")""",
            """
            CREATE TABLE IF NOT EXISTS "CustomerSources" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomerSources" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "CustomerSourceCode" TEXT NOT NULL DEFAULT '',
                "CustomerSourceCodeParent" TEXT NULL,
                "CustomerSourceBUCode" TEXT NULL,
                "CustomerSourceBUPattern" TEXT NULL,
                "CustomerSourceLevel" INTEGER NOT NULL DEFAULT 1,
                "CustomerSourceName" TEXT NOT NULL DEFAULT '',
                "CustomerSourceDesc" TEXT NULL,
                "AvatarImageName" TEXT NULL,
                "AvatarImagePath" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_CustomerSources_OrgId_CustomerSourceCode" ON "CustomerSources" ("OrgId", "CustomerSourceCode")""",
            """
            CREATE TABLE IF NOT EXISTS "CustomerDynamicFields" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomerDynamicFields" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "Code" TEXT NOT NULL DEFAULT '',
                "Title" TEXT NOT NULL DEFAULT '',
                "DataType" INTEGER NOT NULL DEFAULT 1,
                "ControlType" INTEGER NOT NULL DEFAULT 1,
                "DefaultValue" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_CustomerDynamicFields_OrgId_Code" ON "CustomerDynamicFields" ("OrgId", "Code")""",
            """
            CREATE TABLE IF NOT EXISTS "OrderPos" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_OrderPos" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "OrderPoNo" TEXT NOT NULL DEFAULT '',
                "AreaCode" TEXT NULL,
                "AreaName" TEXT NULL,
                "DealerCode" TEXT NULL,
                "DealerSubName" TEXT NULL,
                "CustomerCode" TEXT NULL,
                "ProductCode" TEXT NULL,
                "ProductName" TEXT NULL,
                "TotalValOrdActual" TEXT NOT NULL DEFAULT '0',
                "TotalValDiscountActual" TEXT NOT NULL DEFAULT '0',
                "TotalPriceAfterDiscount" TEXT NOT NULL DEFAULT '0',
                "TotalValPaid" TEXT NOT NULL DEFAULT '0',
                "TotalValRemain" TEXT NOT NULL DEFAULT '0',
                "OrdStatus" TEXT NOT NULL DEFAULT 'PENDING',
                "OrderDate" TEXT NULL,
                "Remark" TEXT NULL,
                "CreateBy" TEXT NULL,
                "ApprovedBy" TEXT NULL,
                "ApprovedDTimeUtc" TEXT NULL,
                "CreatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "UpdatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_OrderPos_OrgId_OrderPoNo" ON "OrderPos" ("OrgId", "OrderPoNo")""",
            """
            CREATE TABLE IF NOT EXISTS "MstProvinces" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstProvinces" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProvinceCode" TEXT NOT NULL DEFAULT '',
                "ProvinceName" TEXT NOT NULL DEFAULT '',
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstProvinces_OrgId_ProvinceCode" ON "MstProvinces" ("OrgId", "ProvinceCode")""",
            """
            CREATE TABLE IF NOT EXISTS "MstDistricts" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstDistricts" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "DistrictCode" TEXT NOT NULL DEFAULT '',
                "ProvinceCode" TEXT NOT NULL DEFAULT '',
                "DistrictName" TEXT NOT NULL DEFAULT '',
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstDistricts_OrgId_DistrictCode" ON "MstDistricts" ("OrgId", "DistrictCode")""",
            """
            CREATE TABLE IF NOT EXISTS "MstWards" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstWards" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "WardCode" TEXT NOT NULL DEFAULT '',
                "ProvinceCode" TEXT NOT NULL DEFAULT '',
                "DistrictCode" TEXT NOT NULL DEFAULT '',
                "WardName" TEXT NOT NULL DEFAULT '',
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstWards_OrgId_WardCode" ON "MstWards" ("OrgId", "WardCode")""",
            """
            CREATE TABLE IF NOT EXISTS "MstGovIdTypes" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstGovIdTypes" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "GovIdType" TEXT NOT NULL DEFAULT '',
                "GovIdTypeName" TEXT NOT NULL DEFAULT '',
                "Remark" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstGovIdTypes_OrgId_GovIdType" ON "MstGovIdTypes" ("OrgId", "GovIdType")"""
        };
        foreach (var s in createTables)
            await db.Database.ExecuteSqlRawAsync(s);

        var prodCols = await GetSqliteColumnsAsync(db, "Products");
        var addProdCols = new (string col, string def)[]
        {
            ("ProductCodeUser", "TEXT NULL"),
            ("ProductType", "TEXT NOT NULL DEFAULT 'PRODUCT'"),
            ("ProductLevelSys", "TEXT NOT NULL DEFAULT 'ROOTPRD'"),
            ("ProductCodeBase", "TEXT NULL"),
            ("ProductCodeRoot", "TEXT NULL"),
            ("ProductCodeNetwork", "TEXT NULL"),
            ("ProductDelType", "TEXT NULL"),
            ("ProductNameEn", "TEXT NULL"),
            ("BrandCode", "TEXT NULL"),
            ("BrandName", "TEXT NULL"),
            ("ValConvert", "TEXT NOT NULL DEFAULT '1'"),
            ("VatRateCode", "TEXT NULL"),
            ("Gtin", "TEXT NULL"),
            ("SsccType", "TEXT NULL"),
            ("FlagSell", "TEXT NOT NULL DEFAULT '1'"),
            ("FlagBuy", "TEXT NOT NULL DEFAULT '1'"),
            ("QtyMinSt", "TEXT NOT NULL DEFAULT '0'"),
            ("QtyEffSt", "TEXT NOT NULL DEFAULT '0'"),
            ("QtyMaxSt", "TEXT NOT NULL DEFAULT '0'"),
            ("FlagSerial", "TEXT NOT NULL DEFAULT '0'"),
            ("FlagLot", "TEXT NOT NULL DEFAULT '0'"),
            ("FlagFg", "TEXT NOT NULL DEFAULT '0'"),
            ("ProductStd", "TEXT NULL"),
            ("ProductExpiry", "TEXT NULL"),
            ("ProductQuyCach", "TEXT NULL"),
            ("ProductMnfUrl", "TEXT NULL"),
            ("ProductIntro", "TEXT NULL"),
            ("ProductUserGuide", "TEXT NULL"),
            ("ProductDrawing", "TEXT NULL"),
            ("ProductOrigin", "TEXT NULL"),
            ("ProductImagePathList", "TEXT NULL"),
            ("ProductFilePathList", "TEXT NULL"),
            ("ListOfPrdDynamicFieldValue", "TEXT NULL"),
            ("DTimeUsed", "TEXT NULL"),
            ("CustomField1", "TEXT NULL"),
            ("CustomField2", "TEXT NULL"),
            ("CustomField3", "TEXT NULL"),
            ("CustomField4", "TEXT NULL"),
            ("CustomField5", "TEXT NULL"),
            ("CodeGuid", "TEXT NULL"),
            ("CreateBy", "TEXT NULL"),
            ("CreateDTimeUtc", "TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'"),
            ("LuBy", "TEXT NULL")
        };
        foreach (var (col, def) in addProdCols)
        {
            if (!prodCols.Contains(col))
            {
                var alterSql = "ALTER TABLE \"Products\" ADD COLUMN \"" + col + "\" " + def;
                await db.Database.ExecuteSqlRawAsync(alterSql);
            }
        }

        var custCols = await GetSqliteColumnsAsync(db, "Customers");
        var addCustCols = new (string col, string def)[]
        {
            ("CustomerAvatarSpec", "TEXT NULL"),
            ("DTimeUsed", "TEXT NULL"),
            ("CreateBy", "TEXT NULL"),
            ("LuBy", "TEXT NULL"),
            ("OrgIdCtmInvoice", "TEXT NULL"),
            ("CtmCodeSysInvoice", "TEXT NULL")
        };
        foreach (var (col, def) in addCustCols)
        {
            if (!custCols.Contains(col))
            {
                var alterSql = "ALTER TABLE \"Customers\" ADD COLUMN \"" + col + "\" " + def;
                await db.Database.ExecuteSqlRawAsync(alterSql);
            }
        }

        var bomCols = await GetSqliteColumnsAsync(db, "BomLines");
        var addBomCols = new (string col, string def)[]
        {
            ("OrgIdParent", "TEXT NULL"),
            ("ProductCodeParent", "TEXT NULL"),
            ("ComponentCodeUser", "TEXT NULL"),
            ("UpBuy", "TEXT NOT NULL DEFAULT '0'"),
            ("UpSell", "TEXT NOT NULL DEFAULT '0'"),
            ("FlagActive", "TEXT NOT NULL DEFAULT '1'"),
            ("LogLUDTimeUtc", "TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'"),
            ("LogLUBy", "TEXT NULL")
        };
        foreach (var (col, def) in addBomCols)
        {
            if (!bomCols.Contains(col))
            {
                var alterSql = "ALTER TABLE \"BomLines\" ADD COLUMN \"" + col + "\" " + def;
                await db.Database.ExecuteSqlRawAsync(alterSql);
            }
        }
    }

    private static async Task<HashSet<string>> GetSqliteColumnsAsync(AppDbContext db, string tableName)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            await using DbCommand cmd = conn.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info(\"{tableName}\")";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                cols.Add(reader.GetString(1));
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
        return cols;
    }

    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var tables = new[] { "Groups", "Products", "Attributes", "BomLines", "ProductUnits", "Customers", "MstAreas", "CustomerGroups", "CustomerSources", "CustomerDynamicFields", "OrderPos", "MstProvinces", "MstDistricts", "MstWards", "MstGovIdTypes" };
        var sql = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS minipim.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON minipim.\"Orgs\" (\"ApiKey\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"ProductUnits\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ProductId\" int NOT NULL REFERENCES minipim.\"Products\"(\"Id\") ON DELETE CASCADE, \"UnitCode\" text NOT NULL DEFAULT '', \"ValConvert\" numeric(18,4) NOT NULL DEFAULT 1, \"UpBuy\" numeric(18,2) NOT NULL DEFAULT 0, \"UpSell\" numeric(18,2) NOT NULL DEFAULT 0, \"FlagSell\" text NOT NULL DEFAULT '1', \"FlagBuy\" text NOT NULL DEFAULT '1', \"ProductLevelSys\" text NOT NULL DEFAULT 'L2PRD')",
            "CREATE TABLE IF NOT EXISTS minipim.\"Customers\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"CustomerCodeSys\" text NOT NULL DEFAULT '', \"CustomerCode\" text NOT NULL DEFAULT '', \"CustomerType\" text NOT NULL DEFAULT 'CANHAN', \"CustomerGrpCode\" text NULL, \"CustomerGrpName\" text NULL, \"CustomerSourceCode\" text NULL, \"CustomerSourceName\" text NULL, \"CustomerName\" text NOT NULL DEFAULT '', \"CustomerNameEn\" text NULL, \"CustomerGender\" text NOT NULL DEFAULT 'MALE', \"NetworkNntFullName\" text NULL, \"CustomerPhoneNo\" text NULL, \"CustomerMobilePhone\" text NULL, \"CustomerEmail\" text NULL, \"CustomerAddress\" text NULL, \"ProvinceCode\" text NULL, \"ProvinceName\" text NULL, \"DistrictCode\" text NULL, \"DistrictName\" text NULL, \"WardCode\" text NULL, \"WardName\" text NULL, \"AreaCode\" text NULL, \"AreaName\" text NULL, \"CustomerAvatarName\" text NULL, \"CustomerAvatarPath\" text NULL, \"CustomerAvatarSpec\" text NULL, \"FlagCustomerAvatarPath\" text NOT NULL DEFAULT '0', \"CustomerDateOfBirth\" text NULL, \"GovIdType\" text NULL, \"GovIdTypeName\" text NULL, \"GovIdCardNo\" text NULL, \"GovIdCardDate\" text NULL, \"GovIdCardPlace\" text NULL, \"TaxCode\" text NULL, \"BankCode\" text NULL, \"BankName\" text NULL, \"BankAccountNo\" text NULL, \"RepresentName\" text NULL, \"RepresentPosition\" text NULL, \"UserCodeOwner\" text NULL, \"ContactName\" text NULL, \"ContactPhone\" text NULL, \"ContactEmail\" text NULL, \"Fax\" text NULL, \"Facebook\" text NULL, \"InvoiceCustomerName\" text NULL, \"InvoiceOrgName\" text NULL, \"InvoiceCustomerAddress\" text NULL, \"InvoiceEmailSend\" text NULL, \"Mst\" text NULL, \"FlagDealer\" text NOT NULL DEFAULT '0', \"FlagSupplier\" text NOT NULL DEFAULT '0', \"FlagShipper\" text NOT NULL DEFAULT '0', \"FlagEndUser\" text NOT NULL DEFAULT '1', \"FlagBank\" text NOT NULL DEFAULT '0', \"FlagInsurrance\" text NOT NULL DEFAULT '0', \"FlagActive\" text NOT NULL DEFAULT '1', \"ListOfCustDynamicFieldValue\" text NULL, \"Remark\" text NULL, \"Gln\" text NULL, \"Coordinates\" text NULL, \"DTimeUsed\" timestamp NULL, \"CreateBy\" text NULL, \"LuBy\" text NULL, \"OrgIdCtmInvoice\" text NULL, \"CtmCodeSysInvoice\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Customers_OrgId_CustomerCode\" ON minipim.\"Customers\" (\"OrgId\", \"CustomerCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"MstAreas\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"AreaCode\" text NOT NULL DEFAULT '', \"AreaCodeUser\" text NULL, \"AreaCodeParent\" text NULL, \"AreaBUCode\" text NULL, \"AreaBUPattern\" text NULL, \"AreaLevel\" int NOT NULL DEFAULT 1, \"AreaName\" text NOT NULL DEFAULT '', \"AreaDesc\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstAreas_OrgId_AreaCode\" ON minipim.\"MstAreas\" (\"OrgId\", \"AreaCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"CustomerGroups\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"CustomerGrpCode\" text NOT NULL DEFAULT '', \"CustomerGrpCodeParent\" text NULL, \"CustomerGrpBUCode\" text NULL, \"CustomerGrpBUPattern\" text NULL, \"CustomerGrpLevel\" int NOT NULL DEFAULT 1, \"CustomerGrpName\" text NOT NULL DEFAULT '', \"CustomerGrpDesc\" text NULL, \"AvatarImageName\" text NULL, \"AvatarImagePath\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CustomerGroups_OrgId_CustomerGrpCode\" ON minipim.\"CustomerGroups\" (\"OrgId\", \"CustomerGrpCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"CustomerSources\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"CustomerSourceCode\" text NOT NULL DEFAULT '', \"CustomerSourceCodeParent\" text NULL, \"CustomerSourceBUCode\" text NULL, \"CustomerSourceBUPattern\" text NULL, \"CustomerSourceLevel\" int NOT NULL DEFAULT 1, \"CustomerSourceName\" text NOT NULL DEFAULT '', \"CustomerSourceDesc\" text NULL, \"AvatarImageName\" text NULL, \"AvatarImagePath\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CustomerSources_OrgId_CustomerSourceCode\" ON minipim.\"CustomerSources\" (\"OrgId\", \"CustomerSourceCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"CustomerDynamicFields\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"Code\" text NOT NULL DEFAULT '', \"Title\" text NOT NULL DEFAULT '', \"DataType\" int NOT NULL DEFAULT 1, \"ControlType\" int NOT NULL DEFAULT 1, \"DefaultValue\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CustomerDynamicFields_OrgId_Code\" ON minipim.\"CustomerDynamicFields\" (\"OrgId\", \"Code\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"OrderPos\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"OrderPoNo\" text NOT NULL DEFAULT '', \"AreaCode\" text NULL, \"AreaName\" text NULL, \"DealerCode\" text NULL, \"DealerSubName\" text NULL, \"CustomerCode\" text NULL, \"ProductCode\" text NULL, \"ProductName\" text NULL, \"TotalValOrdActual\" numeric(18,2) NOT NULL DEFAULT 0, \"TotalValDiscountActual\" numeric(18,2) NOT NULL DEFAULT 0, \"TotalPriceAfterDiscount\" numeric(18,2) NOT NULL DEFAULT 0, \"TotalValPaid\" numeric(18,2) NOT NULL DEFAULT 0, \"TotalValRemain\" numeric(18,2) NOT NULL DEFAULT 0, \"OrdStatus\" text NOT NULL DEFAULT 'PENDING', \"OrderDate\" text NULL, \"Remark\" text NULL, \"CreateBy\" text NULL, \"ApprovedBy\" text NULL, \"ApprovedDTimeUtc\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_OrderPos_OrgId_OrderPoNo\" ON minipim.\"OrderPos\" (\"OrgId\", \"OrderPoNo\")",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductCodeUser\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductType\" text NOT NULL DEFAULT 'PRODUCT'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductLevelSys\" text NOT NULL DEFAULT 'ROOTPRD'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductCodeBase\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductCodeRoot\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductCodeNetwork\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductDelType\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductNameEn\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"BrandCode\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"BrandName\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ValConvert\" numeric(18,4) NOT NULL DEFAULT 1",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"VatRateCode\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"Gtin\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"SsccType\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"FlagSell\" text NOT NULL DEFAULT '1'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"FlagBuy\" text NOT NULL DEFAULT '1'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"QtyMinSt\" numeric(18,3) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"QtyEffSt\" numeric(18,3) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"QtyMaxSt\" numeric(18,3) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"FlagSerial\" text NOT NULL DEFAULT '0'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"FlagLot\" text NOT NULL DEFAULT '0'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"FlagFg\" text NOT NULL DEFAULT '0'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductStd\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductExpiry\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductQuyCach\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductMnfUrl\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductIntro\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductUserGuide\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductDrawing\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductOrigin\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductImagePathList\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ProductFilePathList\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ListOfPrdDynamicFieldValue\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"DTimeUsed\" timestamp NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CustomField1\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CustomField2\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CustomField3\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CustomField4\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CustomField5\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CodeGuid\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CreateBy\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"CreateDTimeUtc\" timestamp NOT NULL DEFAULT now()",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"LuBy\" text NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"CustomerAvatarSpec\" text NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"DTimeUsed\" timestamp NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"CreateBy\" text NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"LuBy\" text NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"OrgIdCtmInvoice\" text NULL",
            "ALTER TABLE minipim.\"Customers\" ADD COLUMN IF NOT EXISTS \"CtmCodeSysInvoice\" text NULL",
            "CREATE TABLE IF NOT EXISTS minipim.\"MstProvinces\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ProvinceCode\" text NOT NULL DEFAULT '', \"ProvinceName\" text NOT NULL DEFAULT '', \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstProvinces_OrgId_ProvinceCode\" ON minipim.\"MstProvinces\" (\"OrgId\", \"ProvinceCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"MstDistricts\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"DistrictCode\" text NOT NULL DEFAULT '', \"ProvinceCode\" text NOT NULL DEFAULT '', \"DistrictName\" text NOT NULL DEFAULT '', \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstDistricts_OrgId_DistrictCode\" ON minipim.\"MstDistricts\" (\"OrgId\", \"DistrictCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"MstWards\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"WardCode\" text NOT NULL DEFAULT '', \"ProvinceCode\" text NOT NULL DEFAULT '', \"DistrictCode\" text NOT NULL DEFAULT '', \"WardName\" text NOT NULL DEFAULT '', \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstWards_OrgId_WardCode\" ON minipim.\"MstWards\" (\"OrgId\", \"WardCode\")",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"OrgIdParent\" text NULL",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"ProductCodeParent\" text NULL",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"ComponentCodeUser\" text NULL",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"UpBuy\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"UpSell\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"FlagActive\" text NOT NULL DEFAULT '1'",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now()",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"LogLUBy\" text NULL",
            "CREATE TABLE IF NOT EXISTS minipim.\"MstGovIdTypes\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"GovIdType\" text NOT NULL DEFAULT '', \"GovIdTypeName\" text NOT NULL DEFAULT '', \"Remark\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstGovIdTypes_OrgId_GovIdType\" ON minipim.\"MstGovIdTypes\" (\"OrgId\", \"GovIdType\")"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE minipim.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        foreach (var s in sql) try { await db.Database.ExecuteSqlRawAsync(s); } catch { }
    }
}
