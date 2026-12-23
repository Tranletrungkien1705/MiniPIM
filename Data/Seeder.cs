using System.Data.Common;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Data;

/// <summary>
/// Bộ khởi tạo &amp; nâng cấp schema tự động cho MiniPIM (Neon PostgreSQL và SQLite).
/// Đảm bảo idempotent tuyệt đối khi khởi động lại trên cả DB trống lẫn DB đã có dữ liệu cũ.
/// </summary>
public static class Seeder
{
    /// <summary>
    /// Chạy migration tự động (SQLite / PostgreSQL) và gieo dữ liệu mẫu doanh nghiệp chuẩn Việt Nam.
    /// </summary>
    public static async Task SeedAsync(AppDbContext db)
    {
        db.SuppressAuditCapture = true;
        try
        {
            await SeedCoreAsync(db);
        }
        finally
        {
            db.SuppressAuditCapture = false;
        }
    }

    private static async Task SeedCoreAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Demo PIM", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
        }

        // 1. Nhóm sản phẩm (9 nhóm chuẩn phụ tùng & dịch vụ ô tô)
        var seedGroups = new (string code, string name)[]
        {
            ("BDG", "Bảo dưỡng định kỳ"),
            ("PHANH", "Hệ thống phanh"),
            ("DIEN", "Hệ thống điện & Chiếu sáng"),
            ("DONGCO", "Động cơ & Truyền động"),
            ("LOP", "Lốp & Mâm vành"),
            ("GAM", "Hệ thống gầm & Giảm xóc"),
            ("NOITHAT", "Nội thất & Tiện nghi"),
            ("NGOAITHAT", "Ngoại thất & Thân vỏ"),
            ("DICHVU", "Dịch vụ kỹ thuật Garage")
        };
        // Dữ liệu mẫu chỉ gieo khi chưa có hàng hóa nào: hàng mẫu người dùng đã xóa không được tự quay lại sau khi khởi động.
        var firstRun = !await db.Products.AnyAsync();
        var existGroupCodes = (await db.Groups.Select(g => g.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addedGroups = false;
        foreach (var (code, name) in seedGroups)
        {
            if (firstRun && existGroupCodes.Add(code))
            {
                db.Groups.Add(new ProductGroup { Code = code, Name = name });
                addedGroups = true;
            }
        }
        if (addedGroups) await db.SaveChangesAsync();

        // 2. Sản phẩm (24 SKU gồm PRODUCT ROOTPRD/BASEPRD, SERVICE, COMBO BOM & L2PRD ProductUnits)
        var groups = await db.Groups.ToListAsync();
        int GId(string c) => groups.First(g => g.Code == c).Id;
        var existProdCodes = (await db.Products.Select(p => p.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rootItems = new (string code, string name, string nameEn, string grp, string brandCode, string brandName, string uom, decimal cost, decimal sale, string origin, string prodType, string flagSerial, string flagLot, (string k, string v)[] attrs)[]
        {
            ("PT-LOC-DAU", "Lọc dầu động cơ", "Engine Oil Filter", "BDG", "VINACORE", "VinaCore AutoParts", "cái", 85_000, 150_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Hãng","VinaCore AutoParts"),("Mã OEM","26300-35505"),("Xuất xứ","Hàn Quốc")}),
            ("PT-LOC-GIO", "Lọc gió động cơ", "Engine Air Filter", "BDG", "VINACORE", "VinaCore AutoParts", "cái", 120_000, 220_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Hãng","VinaCore AutoParts"),("Mã OEM","28113-2S000")}),
            ("PT-LOC-DIEUHOA", "Lọc gió điều hòa than hoạt tính", "Cabin Air Filter Carbon", "BDG", "VINACORE", "VinaCore AutoParts", "cái", 145_000, 260_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Chất liệu","Than hoạt tính"),("Mã OEM","97133-F2000")}),
            ("PT-DAU-NHOT", "Dầu nhớt 5W-30 (1L)", "Engine Oil 5W-30 1L", "BDG", "CASTROL", "Castrol", "lít", 130_000, 210_000, "Singapore", "PRODUCT", "0", "0", new[]{("Cấp","API SN"),("Độ nhớt","5W-30")}),
            ("PT-BUGI", "Bugi đánh lửa Iridium", "Iridium Spark Plug", "DIEN", "DENSO", "Denso", "cái", 90_000, 160_000, "Nhật Bản", "PRODUCT", "0", "0", new[]{("Loại","Iridium"),("Khe hở","1.0mm")}),
            ("PT-ACQUY", "Ắc quy 12V-60Ah", "Battery 12V-60Ah", "DIEN", "GS", "GS Battery", "cái", 1_350_000, 1_950_000, "Việt Nam", "PRODUCT", "1", "0", new[]{("Điện áp","12V"),("Dung lượng","60Ah")}),
            ("PT-BONG-DEN", "Bóng đèn pha H4", "Headlight Bulb H4", "DIEN", "OSRAM", "Osram", "cái", 110_000, 200_000, "Đức", "PRODUCT", "0", "0", new[]{("Chuẩn","H4"),("Công suất","60/55W")}),
            ("PT-MA-PHANH-TR", "Má phanh trước Ceramic", "Front Brake Pad Set", "PHANH", "BREMBO", "Brembo", "bộ", 480_000, 780_000, "Ý", "PRODUCT", "0", "0", new[]{("Vị trí","Trước"),("Chất liệu","Ceramic")}),
            ("PT-MA-PHANH-SAU", "Má phanh sau Ceramic", "Rear Brake Pad Set", "PHANH", "BREMBO", "Brembo", "bộ", 410_000, 680_000, "Ý", "PRODUCT", "0", "0", new[]{("Vị trí","Sau"),("Chất liệu","Ceramic")}),
            ("PT-DIA-PHANH", "Đĩa phanh trước tản nhiệt", "Front Brake Disc", "PHANH", "BREMBO", "Brembo", "cái", 950_000, 1_450_000, "Ý", "PRODUCT", "0", "0", new[]{("Đường kính","305mm"),("Kiểu","Thông gió")}),
            ("PT-DAU-PHANH", "Dầu phanh DOT4 (500ml)", "Brake Fluid DOT4 500ml", "PHANH", "BOSCH", "Bosch", "cái", 95_000, 165_000, "Đức", "PRODUCT", "0", "0", new[]{("Chuẩn","DOT 4"),("Dung tích","500ml")}),
            ("PT-DAY-CUROA", "Dây curoa tổng 6PK", "Serpentine Belt 6PK", "DONGCO", "GATES", "Gates", "cái", 380_000, 620_000, "Mỹ", "PRODUCT", "0", "1", new[]{("Số rãnh","6PK"),("Chiều dài","2145mm")}),
            ("PT-BOM-XANG", "Bơm nhiên liệu cao áp", "High Pressure Fuel Pump", "DONGCO", "DENSO", "Denso", "cái", 2_450_000, 3_600_000, "Nhật Bản", "PRODUCT", "0", "1", new[]{("Áp suất","180 bar"),("Bảo hành","12 tháng")}),
            ("PT-LOP", "Lốp Michelin 215/60R17", "Tire 215/60R17", "LOP", "MICHELIN", "Michelin", "cái", 1_850_000, 2_650_000, "Thái Lan", "PRODUCT", "0", "0", new[]{("Kích thước","215/60R17"),("Hãng","Michelin")}),
            ("PT-GIAM-XOC-TR", "Giảm xóc trước thủy lực", "Front Shock Absorber", "GAM", "VINACORE", "VinaCore AutoParts", "cái", 1_150_000, 1_790_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Vị trí","Cầu trước"),("Loại","Khí nén + dầu")}),
            ("PT-ROTUYN-LAI", "Rotuyn lái ngoài OEM", "Outer Tie Rod End", "GAM", "VINACORE", "VinaCore AutoParts", "cái", 340_000, 560_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Vị trí","Thước lái"),("Ren","M14x1.5")}),
            ("PT-THAM-SAN-5D", "Thảm lót sàn TPE 5D", "TPE 5D Floor Mat Set", "NOITHAT", "VINACORE", "VinaCore AutoParts", "bộ", 720_000, 1_250_000, "Việt Nam", "PRODUCT", "0", "0", new[]{("Chất liệu","TPE nguyên sinh"),("Màu","Đen")}),
            ("PT-CAM-HANH-TRINH", "Camera hành trình 4K GPS", "Dashcam 4K Dual GPS", "NOITHAT", "BOSCH", "Bosch", "bộ", 2_100_000, 3_250_000, "Đức", "PRODUCT", "1", "0", new[]{("Độ phân giải","4K UHD"),("Kết nối","WiFi + GPS")}),
            ("PT-GAT-MUA-24", "Cần gạt mưa Silicon 24\"", "Silicone Wiper Blade 24\"", "NGOAITHAT", "BOSCH", "Bosch", "cái", 125_000, 220_000, "Đức", "PRODUCT", "0", "0", new[]{("Chiều dài","600mm / 24 inch")}),
            ("PT-CAN-TRUOC-SF", "Cản trước khí động học OEM", "Front Bumper Cover OEM", "NGOAITHAT", "VINACORE", "VinaCore AutoParts", "cái", 3_400_000, 4_950_000, "Hàn Quốc", "PRODUCT", "0", "0", new[]{("Vật liệu","Nhựa PP"),("Sơn lót","Có")}),
            ("DV-BAO-DUONG-5K", "Dịch vụ bảo dưỡng định kỳ 5.000km", "5.000km Periodic Maintenance Service", "DICHVU", "VINACORE", "VinaCore AutoParts", "lần", 180_000, 350_000, "Việt Nam", "SERVICE", "0", "0", new[]{("Thời gian","45 phút"),("Tiêu chuẩn","32 hạng mục")})
        };

        var addedProducts = false;
        foreach (var it in rootItems)
        {
            if (!firstRun || !existProdCodes.Add(it.code)) continue;
            addedProducts = true;
            var p = new Product
            {
                Code = it.code, ProductCodeUser = it.code, ProductCodeRoot = it.code, ProductCodeBase = it.code,
                ProductType = it.prodType, ProductLevelSys = "ROOTPRD",
                Name = it.name, ProductNameEn = it.nameEn, GroupId = GId(it.grp),
                BrandCode = it.brandCode, BrandName = it.brandName,
                Uom = it.uom, ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = it.cost, SalePrice = it.sale,
                FlagSell = "1", FlagBuy = it.prodType == "SERVICE" ? "0" : "1",
                QtyMinSt = it.prodType == "SERVICE" ? 0 : 5,
                QtyEffSt = it.prodType == "SERVICE" ? 0 : 20,
                QtyMaxSt = it.prodType == "SERVICE" ? 0 : 120,
                FlagSerial = it.flagSerial, FlagLot = it.flagLot,
                ProductOrigin = it.origin, ProductStd = "OEM-ISO9001", ProductExpiry = it.prodType == "SERVICE" ? null : "36 tháng",
                Barcode = "893" + Math.Abs(it.code.GetHashCode()).ToString().PadLeft(10, '0')[..10],
                Description = it.prodType == "SERVICE" ? $"Gói dịch vụ xưởng chuẩn — {it.name}" : $"Phụ tùng chính hãng — {it.name}",
                ApprovalStatus = it.code == "PT-CAN-TRUOC-SF" ? "Review" : it.code == "PT-THAM-SAN-5D" ? "Draft" : "Published",
                SubmittedBy = it.code == "PT-CAN-TRUOC-SF" ? "content.staff" : "system",
                SubmittedAtUtc = DateTime.UtcNow,
                ReviewedBy = it.code is "PT-CAN-TRUOC-SF" or "PT-THAM-SAN-5D" ? null : "category.mgr",
                ReviewedAtUtc = it.code is "PT-CAN-TRUOC-SF" or "PT-THAM-SAN-5D" ? null : DateTime.UtcNow,
                WeightGram = it.prodType == "SERVICE" ? 0 : 850,
                LengthCm = it.prodType == "SERVICE" ? 0 : 24,
                WidthCm = it.prodType == "SERVICE" ? 0 : 18,
                HeightCm = it.prodType == "SERVICE" ? 0 : 14,
                ImageUrl = BuildInlineSvgDataUrl(it.code, it.name, it.grp switch
                {
                    "PHANH" => "#0284c7",
                    "DIEN" => "#7c3aed",
                    "DONGCO" => "#b45309",
                    "LOP" => "#0f766e",
                    "GAM" => "#0369a1",
                    "NOITHAT" => "#be123c",
                    "NGOAITHAT" => "#a16207",
                    "DICHVU" => "#047857",
                    _ => "#059669"
                }),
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
            else if (it.code == "PT-LOC-DIEUHOA")
            {
                p.Units.Add(new ProductUnit { UnitCode = "hộp 10 cái", ValConvert = 10, UpBuy = 1_400_000, UpSell = 2_480_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
            }
            else if (it.code == "PT-DAU-PHANH")
            {
                p.Units.Add(new ProductUnit { UnitCode = "thùng 12 chai", ValConvert = 12, UpBuy = 1_100_000, UpSell = 1_880_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
            }
            else if (it.code == "PT-GAT-MUA-24")
            {
                p.Units.Add(new ProductUnit { UnitCode = "hộp 10 đôi", ValConvert = 10, UpBuy = 1_200_000, UpSell = 2_100_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" });
            }
            db.Products.Add(p);
        }

        // Các biến thể BASEPRD (phục vụ LoadData.cshtml & Tab Hàng hóa cùng loại theo ProductCodeRoot)
        if (firstRun && existProdCodes.Add("PT-LOC-DAU-OEM"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "PT-LOC-DAU-OEM", ProductCodeUser = "PT-LOC-DAU-OEM",
                ProductCodeRoot = "PT-LOC-DAU", ProductCodeBase = "PT-LOC-DAU-OEM",
                ProductType = "PRODUCT", ProductLevelSys = "BASEPRD",
                Name = "Lọc dầu động cơ (bản OEM hộp giấy)", ProductNameEn = "Engine Oil Filter OEM Box",
                GroupId = GId("BDG"), BrandCode = "VINACORE", BrandName = "VinaCore AutoParts",
                Uom = "cái", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 78_000, SalePrice = 138_000,
                FlagSell = "1", FlagBuy = "1", QtyMinSt = 5, QtyEffSt = 15, QtyMaxSt = 80,
                ProductOrigin = "Hàn Quốc", ProductStd = "OEM-ISO9001", ProductExpiry = "36 tháng",
                CodeGuid = Guid.NewGuid().ToString("N"),
                ApprovalStatus = "Published",
                WeightGram = 420, LengthCm = 14, WidthCm = 12, HeightCm = 12,
                ImageUrl = BuildInlineSvgDataUrl("PT-LOC-DAU-OEM", "Lọc dầu động cơ (OEM)", "#059669"),
                Description = "Biến thể BASEPRD cùng dòng Lọc dầu động cơ",
                CreateBy = "system", LuBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Attributes = [new() { Name = "Phiên bản", Value = "OEM" }],
                Units = [new() { UnitCode = "thùng 20 cái", ValConvert = 20, UpBuy = 1_500_000, UpSell = 2_600_000, FlagSell = "1", FlagBuy = "1", ProductLevelSys = "L2PRD" }]
            });
        }

        if (firstRun && existProdCodes.Add("PT-LOP-BASE-18"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "PT-LOP-BASE-18", ProductCodeUser = "PT-LOP-BASE-18",
                ProductCodeRoot = "PT-LOP", ProductCodeBase = "PT-LOP-BASE-18",
                ProductType = "PRODUCT", ProductLevelSys = "BASEPRD",
                Name = "Lốp Michelin Primacy 4 225/55R18", ProductNameEn = "Michelin Primacy 4 225/55R18",
                GroupId = GId("LOP"), BrandCode = "MICHELIN", BrandName = "Michelin",
                Uom = "cái", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 2_350_000, SalePrice = 3_250_000,
                FlagSell = "1", FlagBuy = "1", QtyMinSt = 4, QtyEffSt = 16, QtyMaxSt = 60,
                ProductOrigin = "Thái Lan", ProductStd = "DOT-ECE", ProductExpiry = "60 tháng",
                CodeGuid = Guid.NewGuid().ToString("N"),
                ApprovalStatus = "Published",
                WeightGram = 11500, LengthCm = 68, WidthCm = 68, HeightCm = 23,
                ImageUrl = BuildInlineSvgDataUrl("PT-LOP-BASE-18", "Lốp Michelin 225/55R18", "#0f766e"),
                Description = "Biến thể kích thước R18 cho dòng SUV/Crossover",
                CreateBy = "system", LuBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Attributes = [new() { Name = "Kích thước", Value = "225/55R18" }, new() { Name = "Dòng lốp", Value = "Primacy 4" }]
            });
        }

        // Các sản phẩm COMBO & BOM đa cấp (ProductIngredient / GetBOM / Multi-Level BOM Rollup)
        if (firstRun && existProdCodes.Add("SUB-BO-LOC"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "SUB-BO-LOC", ProductCodeUser = "SUB-BO-LOC", ProductCodeRoot = "SUB-BO-LOC", ProductCodeBase = "SUB-BO-LOC",
                ProductType = "PRODUCT", ProductLevelSys = "ROOTPRD",
                Name = "Cụm bộ lọc động cơ (Bán thành phẩm)", ProductNameEn = "Engine Filter Sub-Assembly", GroupId = GId("BDG"),
                BrandCode = "VINACORE", BrandName = "VinaCore AutoParts",
                Uom = "bộ", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 210_000, SalePrice = 350_000,
                FlagSell = "1", FlagBuy = "1", ApprovalStatus = "Published",
                WeightGram = 950, LengthCm = 28, WidthCm = 22, HeightCm = 14,
                ProductOrigin = "Hàn Quốc", ProductStd = "OEM-ISO9001", ImageUrl = BuildInlineSvgDataUrl("SUB-BO-LOC", "Cụm bộ lọc động cơ", "#047857"),
                Description = "Bán thành phẩm cấp 2 gồm lọc dầu + lọc gió động cơ",
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Attributes = [new() { Name = "Cấp BOM", Value = "Cụm bán thành phẩm" }, new() { Name = "Hãng", Value = "VinaCore AutoParts" }],
                Bom =
                [
                    new() { ProductCodeParent = "SUB-BO-LOC", ComponentCode = "PT-LOC-DAU", ComponentCodeUser = "PT-LOC-DAU", ComponentName = "Lọc dầu động cơ", Quantity = 1, ScrapPct = 2, Uom = "cái", UpBuy = 85_000, UpSell = 150_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "SUB-BO-LOC", ComponentCode = "PT-LOC-GIO", ComponentCodeUser = "PT-LOC-GIO", ComponentName = "Lọc gió động cơ", Quantity = 1, ScrapPct = 0, Uom = "cái", UpBuy = 120_000, UpSell = 220_000, FlagActive = "1", LogLUBy = "system" }
                ]
            });
        }

        if (firstRun && existProdCodes.Add("KIT-BD-PRO"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "KIT-BD-PRO", ProductCodeUser = "KIT-BD-PRO", ProductCodeRoot = "KIT-BD-PRO", ProductCodeBase = "KIT-BD-PRO",
                ProductType = "COMBO", ProductLevelSys = "ROOTPRD",
                Name = "Bộ Kit bảo dưỡng Pro (BOM đa cấp)", ProductNameEn = "Pro Maintenance Kit Multi-Level", GroupId = GId("BDG"),
                BrandCode = "VINACORE", BrandName = "VinaCore AutoParts",
                Uom = "bộ", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 690_000, SalePrice = 1_190_000,
                FlagSell = "1", FlagBuy = "0", ApprovalStatus = "Published",
                WeightGram = 4800, LengthCm = 35, WidthCm = 28, HeightCm = 24,
                ProductOrigin = "Hàn Quốc", ProductStd = "OEM-ISO9001", ImageUrl = BuildInlineSvgDataUrl("KIT-BD-PRO", "Bộ Kit bảo dưỡng Pro", "#0284c7"),
                Description = "Kit bảo dưỡng BOM đa cấp sử dụng cụm bán thành phẩm SUB-BO-LOC và dầu nhớt 5W-30",
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Attributes = [new() { Name = "Chu kỳ", Value = "10.000km" }, new() { Name = "Loại", Value = "Multi-Level BOM" }],
                Bom =
                [
                    new() { ProductCodeParent = "KIT-BD-PRO", ComponentCode = "SUB-BO-LOC", ComponentCodeUser = "SUB-BO-LOC", ComponentName = "Cụm bộ lọc động cơ (Bán thành phẩm)", Quantity = 1, ScrapPct = 0, Uom = "bộ", UpBuy = 210_000, UpSell = 350_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "KIT-BD-PRO", ComponentCode = "PT-DAU-NHOT", ComponentCodeUser = "PT-DAU-NHOT", ComponentName = "Dầu nhớt 5W-30 (1L)", Quantity = 4, ScrapPct = 1.5m, Uom = "lít", UpBuy = 130_000, UpSell = 210_000, FlagActive = "1", LogLUBy = "system" }
                ]
            });
        }

        if (firstRun && existProdCodes.Add("COMBO-BD1"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "COMBO-BD1", ProductCodeUser = "COMBO-BD1", ProductCodeRoot = "COMBO-BD1", ProductCodeBase = "COMBO-BD1",
                ProductType = "COMBO", ProductLevelSys = "ROOTPRD",
                Name = "Gói bảo dưỡng cấp 1 (5.000km)", ProductNameEn = "Level 1 Maintenance Combo", GroupId = GId("BDG"),
                BrandCode = "VINACORE", BrandName = "VinaCore AutoParts",
                Uom = "gói", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 725_000, SalePrice = 1_150_000,
                FlagSell = "1", FlagBuy = "0",
                QtyMinSt = 0, QtyEffSt = 1, QtyMaxSt = 50,
                Description = "Gói combo bảo dưỡng định kỳ 5.000km",
                ImageUrl = BuildInlineSvgDataUrl("COMBO-BD1", "Gói bảo dưỡng cấp 1", "#059669"),
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Bom =
                [
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-LOC-DAU", ComponentCodeUser = "PT-LOC-DAU", ComponentName = "Lọc dầu động cơ", Quantity = 1, Uom = "cái", UpBuy = 85_000, UpSell = 150_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-DAU-NHOT", ComponentCodeUser = "PT-DAU-NHOT", ComponentName = "Dầu nhớt 5W-30 (1L)", Quantity = 4, Uom = "lít", UpBuy = 130_000, UpSell = 210_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD1", ComponentCode = "PT-LOC-GIO", ComponentCodeUser = "PT-LOC-GIO", ComponentName = "Lọc gió động cơ", Quantity = 1, Uom = "cái", UpBuy = 120_000, UpSell = 220_000, FlagActive = "1", LogLUBy = "system" },
                ]
            });
        }

        if (firstRun && existProdCodes.Add("COMBO-BD2"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "COMBO-BD2", ProductCodeUser = "COMBO-BD2", ProductCodeRoot = "COMBO-BD2", ProductCodeBase = "COMBO-BD2",
                ProductType = "COMBO", ProductLevelSys = "ROOTPRD",
                Name = "Gói bảo dưỡng toàn diện (20.000km)", ProductNameEn = "Comprehensive 20k Maintenance Combo", GroupId = GId("BDG"),
                BrandCode = "VINACORE", BrandName = "VinaCore AutoParts",
                Uom = "gói", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 1_230_000, SalePrice = 1_990_000,
                FlagSell = "1", FlagBuy = "0",
                QtyMinSt = 0, QtyEffSt = 1, QtyMaxSt = 40,
                Description = "Gói bảo dưỡng cấp trung 20.000km bao gồm lọc điều hòa và bugi Iridium",
                ImageUrl = BuildInlineSvgDataUrl("COMBO-BD2", "Gói bảo dưỡng 20.000km", "#0d9488"),
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Bom =
                [
                    new() { ProductCodeParent = "COMBO-BD2", ComponentCode = "PT-LOC-DAU", ComponentCodeUser = "PT-LOC-DAU", ComponentName = "Lọc dầu động cơ", Quantity = 1, Uom = "cái", UpBuy = 85_000, UpSell = 150_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD2", ComponentCode = "PT-LOC-GIO", ComponentCodeUser = "PT-LOC-GIO", ComponentName = "Lọc gió động cơ", Quantity = 1, Uom = "cái", UpBuy = 120_000, UpSell = 220_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD2", ComponentCode = "PT-LOC-DIEUHOA", ComponentCodeUser = "PT-LOC-DIEUHOA", ComponentName = "Lọc gió điều hòa than hoạt tính", Quantity = 1, Uom = "cái", UpBuy = 145_000, UpSell = 260_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD2", ComponentCode = "PT-DAU-NHOT", ComponentCodeUser = "PT-DAU-NHOT", ComponentName = "Dầu nhớt 5W-30 (1L)", Quantity = 4, Uom = "lít", UpBuy = 130_000, UpSell = 210_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-BD2", ComponentCode = "PT-BUGI", ComponentCodeUser = "PT-BUGI", ComponentName = "Bugi đánh lửa Iridium", Quantity = 4, Uom = "cái", UpBuy = 90_000, UpSell = 160_000, FlagActive = "1", LogLUBy = "system" },
                ]
            });
        }

        if (firstRun && existProdCodes.Add("COMBO-PHANH"))
        {
            addedProducts = true;
            db.Products.Add(new Product
            {
                Code = "COMBO-PHANH", ProductCodeUser = "COMBO-PHANH", ProductCodeRoot = "COMBO-PHANH", ProductCodeBase = "COMBO-PHANH",
                ProductType = "COMBO", ProductLevelSys = "ROOTPRD",
                Name = "Bộ đại tu hệ thống phanh Brembo", ProductNameEn = "Brembo Full Brake Overhaul Kit", GroupId = GId("PHANH"),
                BrandCode = "BREMBO", BrandName = "Brembo",
                Uom = "bộ", ValConvert = 1, VatRateCode = "VAT10",
                CostPrice = 2_885_000, SalePrice = 4_350_000,
                FlagSell = "1", FlagBuy = "0",
                QtyMinSt = 0, QtyEffSt = 2, QtyMaxSt = 30,
                Description = "Trọn bộ má phanh trước/sau, 2 đĩa phanh tản nhiệt và dầu phanh DOT4",
                CreateBy = "system", CreateDTimeUtc = DateTime.UtcNow, UpdatedAt = DateTime.Now,
                Bom =
                [
                    new() { ProductCodeParent = "COMBO-PHANH", ComponentCode = "PT-MA-PHANH-TR", ComponentCodeUser = "PT-MA-PHANH-TR", ComponentName = "Má phanh trước Ceramic", Quantity = 1, Uom = "bộ", UpBuy = 480_000, UpSell = 780_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-PHANH", ComponentCode = "PT-MA-PHANH-SAU", ComponentCodeUser = "PT-MA-PHANH-SAU", ComponentName = "Má phanh sau Ceramic", Quantity = 1, Uom = "bộ", UpBuy = 410_000, UpSell = 680_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-PHANH", ComponentCode = "PT-DIA-PHANH", ComponentCodeUser = "PT-DIA-PHANH", ComponentName = "Đĩa phanh trước tản nhiệt", Quantity = 2, Uom = "cái", UpBuy = 950_000, UpSell = 1_450_000, FlagActive = "1", LogLUBy = "system" },
                    new() { ProductCodeParent = "COMBO-PHANH", ComponentCode = "PT-DAU-PHANH", ComponentCodeUser = "PT-DAU-PHANH", ComponentName = "Dầu phanh DOT4 (500ml)", Quantity = 1, Uom = "cái", UpBuy = 95_000, UpSell = 165_000, FlagActive = "1", LogLUBy = "system" },
                ]
            });
        }

        if (addedProducts) await db.SaveChangesAsync();

        // Bổ sung giá trị mặc định cho sản phẩm & BOM cũ nếu thiếu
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

        // 3. Địa bàn, Nhóm KH, Nguồn KH, Trường động, Tỉnh/Quận/Phường, Giấy tờ (seed trước hoặc song song với Customers)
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
                new CustomerGroup { CustomerGrpCode = "NCC", CustomerGrpCodeParent = "ALL", CustomerGrpBUCode = "NCC", CustomerGrpBUPattern = "ALL/NCC", CustomerGrpLevel = 1, CustomerGrpName = "Nhà cung cấp chính hãng", CustomerGrpDesc = "Đối tác cung ứng OEM/VinaCore", FlagActive = "1", LogLUBy = "system" },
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
                new CustomerDynamicField { Code = "DONGXE", Title = "Dòng xe sở hữu", DataType = 1, ControlType = 1, DefaultValue = "VinaCore SUV", FlagActive = "1", LogLUBy = "system" },
                new CustomerDynamicField { Code = "HANMUC_CN", Title = "Hạn mức công nợ (VNĐ)", DataType = 3, ControlType = 1, DefaultValue = "50000000", FlagActive = "1", LogLUBy = "system" },
                new CustomerDynamicField { Code = "KENH_ZALO", Title = "Kênh Zalo OA", DataType = 1, ControlType = 1, DefaultValue = "", FlagActive = "1", LogLUBy = "system" });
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

        // 4. Khách hàng (12 khách hàng trải rộng Hà Nội, TP.HCM, Đà Nẵng, Hải Phòng, Cần Thơ)
        var seedCustomers = new Customer[]
        {
            new()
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
            new()
            {
                CustomerCodeSys = "CTMSYS0002", CustomerCode = "KH-NCC-001", CustomerType = "TOCHUC",
                CustomerName = "Công ty CP Phụ tùng VinaCore Auto", CustomerNameEn = "VinaCore Auto Parts JSC",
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
                InvoiceCustomerName = "Phạm Thị Hoa", InvoiceOrgName = "Công ty CP Phụ tùng VinaCore Auto",
                InvoiceCustomerAddress = "Cầu Giấy, Hà Nội", InvoiceEmailSend = "hoadon@htcparts.vn",
                FlagDealer = "0", FlagSupplier = "1", FlagShipper = "0", FlagEndUser = "0", FlagBank = "0", FlagInsurrance = "0",
                FlagActive = "1", NetworkNntFullName = "Trụ sở chính", Remark = "Nhà cung cấp phụ tùng VinaCore AutoParts"
            },
            new()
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
            new()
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
            new()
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
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0006", CustomerCode = "KH-DL-002", CustomerType = "TOCHUC",
                CustomerName = "Công ty CP Ô tô Nam Sài Gòn", CustomerNameEn = "Saigon South Auto JSC",
                CustomerGrpCode = "VIP,DAILY", CustomerGrpName = "Khách VIP, Đại lý cấp 1",
                CustomerSourceCode = "TRUCTIEP", CustomerSourceName = "Kinh doanh trực tiếp",
                CustomerGender = "OTHER", CustomerPhoneNo = "02837751234", CustomerMobilePhone = "0909887766",
                CustomerEmail = "purchasing@saigonsouthauto.vn", CustomerAddress = "18 Lê Lợi, Bến Nghé, Quận 1",
                ProvinceCode = "HCM", ProvinceName = "TP. Hồ Chí Minh", DistrictCode = "HCM-Q1", DistrictName = "Quận 1",
                WardCode = "HCM-Q1-BN", WardName = "Phường Bến Nghé", AreaCode = "MN-HCM", AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0312456789", TaxCode = "0312456789", Mst = "0312456789",
                BankCode = "ACB", BankName = "ACB Sở Giao Dịch TP.HCM", BankAccountNo = "8899112233",
                RepresentName = "Trần Hoàng Minh", RepresentPosition = "Tổng Giám đốc", UserCodeOwner = "kien",
                ContactName = "Nguyễn Ngọc Mai", ContactPhone = "0909887755", ContactEmail = "mai.nn@saigonsouthauto.vn",
                FlagDealer = "1", FlagActive = "1", NetworkNntFullName = "Chi nhánh TP.HCM", Remark = "Đại lý 3S khu vực Nam Sài Gòn"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0007", CustomerCode = "KH-DL-003", CustomerType = "TOCHUC",
                CustomerName = "Trung tâm Phụ tùng Ô tô Sông Hàn", CustomerNameEn = "Han River Auto Parts Center",
                CustomerGrpCode = "DAILY", CustomerGrpName = "Đại lý cấp 1",
                CustomerSourceCode = "DOITAC", CustomerSourceName = "Đối tác chiến lược",
                CustomerGender = "OTHER", CustomerPhoneNo = "02363654321", CustomerMobilePhone = "0914332211",
                CustomerEmail = "info@songhanauto.vn", CustomerAddress = "210 Đường 2/9, Hải Châu",
                ProvinceCode = "DN", ProvinceName = "Đà Nẵng", DistrictCode = "DN-HC", DistrictName = "Quận Hải Châu",
                WardCode = "DN-HC-HT", WardName = "Phường Hòa Thuận Tây", AreaCode = "MT-DN", AreaName = "Đà Nẵng - Quảng Nam",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0401654321", TaxCode = "0401654321", Mst = "0401654321",
                RepresentName = "Phan Văn Đức", RepresentPosition = "Giám đốc", UserCodeOwner = "admin",
                ContactName = "Phan Văn Đức", ContactPhone = "0914332211", ContactEmail = "duc.pv@songhanauto.vn",
                FlagDealer = "1", FlagActive = "1", NetworkNntFullName = "Chi nhánh Đà Nẵng", Remark = "Đại lý phân phối phụ tùng Miền Trung"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0008", CustomerCode = "KH-DL-004", CustomerType = "TOCHUC",
                CustomerName = "Công ty TNHH Phụ tùng Đất Cảng", CustomerNameEn = "Dat Cang Auto Parts Co., Ltd",
                CustomerGrpCode = "DAILY", CustomerGrpName = "Đại lý cấp 1",
                CustomerSourceCode = "TRUCTIEP", CustomerSourceName = "Kinh doanh trực tiếp",
                CustomerGender = "OTHER", CustomerPhoneNo = "02253778899", CustomerMobilePhone = "0913778899",
                CustomerEmail = "sales@datcangparts.vn", CustomerAddress = "62 Lê Hồng Phong, Ngô Quyền",
                ProvinceCode = "HP", ProvinceName = "Hải Phòng", DistrictCode = "HP-NQ", DistrictName = "Quận Ngô Quyền",
                WardCode = "HP-NQ-MT", WardName = "Phường Máy Tơ", AreaCode = "MB-HP", AreaName = "Duyên hải Bắc Bộ",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0201445566", TaxCode = "0201445566", Mst = "0201445566",
                RepresentName = "Phạm Văn Hải", RepresentPosition = "Giám đốc", UserCodeOwner = "kien",
                ContactName = "Bùi Thanh Tùng", ContactPhone = "0913778800", ContactEmail = "tung.bt@datcangparts.vn",
                FlagDealer = "1", FlagActive = "1", NetworkNntFullName = "Chi nhánh Hải Phòng", Remark = "Kho trung chuyển cảng Hải Phòng"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0009", CustomerCode = "KH-NCC-002", CustomerType = "TOCHUC",
                CustomerName = "Công ty TNHH Bosch Automotive Việt Nam", CustomerNameEn = "Bosch Automotive Vietnam",
                CustomerGrpCode = "NCC", CustomerGrpName = "Nhà cung cấp chính hãng",
                CustomerSourceCode = "DOITAC", CustomerSourceName = "Đối tác chiến lược",
                CustomerGender = "OTHER", CustomerPhoneNo = "02862583600", CustomerMobilePhone = "0903667788",
                CustomerEmail = "aftermarket.vn@bosch.com", CustomerAddress = "Tầng 14, Tòa nhà Etown, Quận 1",
                ProvinceCode = "HCM", ProvinceName = "TP. Hồ Chí Minh", DistrictCode = "HCM-Q1", DistrictName = "Quận 1",
                WardCode = "HCM-Q1-BN", WardName = "Phường Bến Nghé", AreaCode = "MN-HCM", AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0309988776", TaxCode = "0309988776", Mst = "0309988776",
                RepresentName = "Đỗ Quốc Việt", RepresentPosition = "Giám đốc Kênh phụ tùng", UserCodeOwner = "admin",
                ContactName = "Vũ Thị Lan Anh", ContactPhone = "0903667799", ContactEmail = "lananh.vt@bosch-partner.vn",
                FlagSupplier = "1", FlagEndUser = "0", FlagActive = "1", NetworkNntFullName = "Chi nhánh TP.HCM", Remark = "Nhà cung ứng Bugi, Gạt mưa, Dầu phanh Bosch"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0010", CustomerCode = "KH-NH-001", CustomerType = "TOCHUC",
                CustomerName = "Ngân hàng TMCP Kỹ Thương Việt Nam (Techcombank) - CN Hà Nội", CustomerNameEn = "Techcombank Auto Finance Hanoi",
                CustomerGrpCode = "DOITAC", CustomerGrpName = "Đối tác vận chuyển",
                CustomerSourceCode = "DOITAC", CustomerSourceName = "Đối tác chiến lược",
                CustomerGender = "OTHER", CustomerPhoneNo = "02439446368", CustomerMobilePhone = "0977112233",
                CustomerEmail = "autofinance@techcombank.com.vn", CustomerAddress = "6 Quang Trung, Hoàn Kiếm",
                ProvinceCode = "HN", ProvinceName = "Hà Nội", DistrictCode = "HN-HK", DistrictName = "Quận Hoàn Kiếm",
                WardCode = "HN-HK-CN", WardName = "Phường Cửa Nam", AreaCode = "MB-HN", AreaName = "Hà Nội & Lân cận",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "0100230800", TaxCode = "0100230800", Mst = "0100230800",
                RepresentName = "Hoàng Gia Bảo", RepresentPosition = "Giám đốc Khối KH Doanh nghiệp", UserCodeOwner = "admin",
                ContactName = "Nguyễn Thu Trang", ContactPhone = "0977112244", ContactEmail = "trang.nt@techcombank-partner.vn",
                FlagBank = "1", FlagEndUser = "0", FlagActive = "1", NetworkNntFullName = "Chi nhánh Hà Nội", Remark = "Tài trợ bảo lãnh thanh toán đại lý"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0011", CustomerCode = "KH-CN-002", CustomerType = "CANHAN",
                CustomerName = "Nguyễn Thị Minh Châu", CustomerNameEn = "Nguyen Thi Minh Chau",
                CustomerGrpCode = "VIP,LE", CustomerGrpName = "Khách VIP, Khách hàng lẻ",
                CustomerSourceCode = "HOTLINE", CustomerSourceName = "Tổng đài / Hotline",
                CustomerGender = "FEMALE", CustomerMobilePhone = "0983445566",
                CustomerEmail = "minhchau.nguyen@gmail.com", CustomerAddress = "35 Trần Thái Tông, Cầu Giấy",
                ProvinceCode = "HN", ProvinceName = "Hà Nội", DistrictCode = "HN-CG", DistrictName = "Quận Cầu Giấy",
                WardCode = "HN-CG-DV", WardName = "Phường Dịch Vọng", AreaCode = "MB-HN", AreaName = "Hà Nội & Lân cận",
                GovIdType = "CCCD", GovIdTypeName = "Căn cước công dân", GovIdCardNo = "001192004567",
                CustomerDateOfBirth = "1992-11-18", UserCodeOwner = "kien",
                ContactName = "Nguyễn Thị Minh Châu", ContactPhone = "0983445566", ContactEmail = "minhchau.nguyen@gmail.com",
                FlagEndUser = "1", FlagActive = "1", NetworkNntFullName = "Chi nhánh Hà Nội", Remark = "Chủ xe Tucson 2024"
            },
            new()
            {
                CustomerCodeSys = "CTMSYS0012", CustomerCode = "KH-DL-005", CustomerType = "TOCHUC",
                CustomerName = "Garage Tây Đô Auto Service Cần Thơ", CustomerNameEn = "Tay Do Auto Service Can Tho",
                CustomerGrpCode = "DAILY", CustomerGrpName = "Đại lý cấp 1",
                CustomerSourceCode = "WEBSITE", CustomerSourceName = "Website / Online",
                CustomerGender = "OTHER", CustomerPhoneNo = "02923812345", CustomerMobilePhone = "0939556677",
                CustomerEmail = "service@taydoauto.vn", CustomerAddress = "120 Hòa Bình, Ninh Kiều",
                ProvinceCode = "CT", ProvinceName = "Cần Thơ", DistrictCode = "CT-NK", DistrictName = "Quận Ninh Kiều",
                WardCode = "CT-NK-TK", WardName = "Phường Tân An", AreaCode = "MN-CT", AreaName = "Tây Nam Bộ",
                GovIdType = "DKKD", GovIdTypeName = "Giấy ĐKKD", GovIdCardNo = "1801556677", TaxCode = "1801556677", Mst = "1801556677",
                RepresentName = "Lý Minh Nhựt", RepresentPosition = "Giám đốc xưởng", UserCodeOwner = "kien",
                ContactName = "Lý Minh Nhựt", ContactPhone = "0939556677", ContactEmail = "nhut.lm@taydoauto.vn",
                FlagDealer = "1", FlagActive = "1", NetworkNntFullName = "Chi nhánh Cần Thơ", Remark = "Đại lý trọng điểm ĐBSCL"
            }
        };
        var existCustCodes = (await db.Customers.Select(c => c.CustomerCode).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addedCustomers = false;
        foreach (var cust in seedCustomers)
        {
            if (existCustCodes.Add(cust.CustomerCode))
            {
                db.Customers.Add(cust);
                addedCustomers = true;
            }
        }
        if (addedCustomers) await db.SaveChangesAsync();

        // 5. Đơn đặt hàng đại lý (10 OrderPOs phủ đủ 5 trạng thái PENDING / APPROVE / DELIVERY / FINISH / CANCEL)
        var seedOrders = new OrderPo[]
        {
            new()
            {
                OrderPoNo = "PO-2026-0001", AreaCode = "MB-HN", AreaName = "Hà Nội & Lân cận",
                DealerCode = "KH-DL-001", DealerSubName = "Garage Ô tô Thăng Long - Nam Từ Liêm", CustomerCode = "KH-DL-001",
                ProductCode = "PT-LOC-DAU", ProductName = "Lọc dầu động cơ + Dầu nhớt 5W-30",
                TotalValOrdActual = 45_000_000, TotalValDiscountActual = 2_250_000,
                TotalPriceAfterDiscount = 42_750_000, TotalValPaid = 20_000_000, TotalValRemain = 22_750_000,
                OrdStatus = "PENDING", OrderDate = "2026-04-01", Remark = "Đơn bổ sung tồn kho tháng 4", CreateBy = "kien"
            },
            new()
            {
                OrderPoNo = "PO-2026-0002", AreaCode = "MB-HP", AreaName = "Duyên hải Bắc Bộ",
                DealerCode = "KH-DL-004", DealerSubName = "Đại lý Phụ tùng Đất Cảng Hải Phòng", CustomerCode = "KH-DL-004",
                ProductCode = "PT-ACQUY", ProductName = "Ắc quy 12V-60Ah (lô 30 bình)",
                TotalValOrdActual = 58_500_000, TotalValDiscountActual = 3_500_000,
                TotalPriceAfterDiscount = 55_000_000, TotalValPaid = 55_000_000, TotalValRemain = 0,
                OrdStatus = "APPROVE", OrderDate = "2026-04-02", Remark = "Đã thanh toán 100% trước khi giao", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-2)
            },
            new()
            {
                OrderPoNo = "PO-2026-0003", AreaCode = "MT-DN", AreaName = "Đà Nẵng - Quảng Nam",
                DealerCode = "KH-DL-003", DealerSubName = "Trung tâm Phụ tùng Ô tô Sông Hàn Đà Nẵng", CustomerCode = "KH-DL-003",
                ProductCode = "PT-MA-PHANH-TR", ProductName = "Má phanh trước & Đĩa phanh Brembo",
                TotalValOrdActual = 32_000_000, TotalValDiscountActual = 1_600_000,
                TotalPriceAfterDiscount = 30_400_000, TotalValPaid = 15_000_000, TotalValRemain = 15_400_000,
                OrdStatus = "DELIVERY", OrderDate = "2026-04-03", Remark = "Đang vận chuyển tuyến Bắc - Trung", CreateBy = "admin", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-1)
            },
            new()
            {
                OrderPoNo = "PO-2026-0004", AreaCode = "MN-HCM", AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ",
                DealerCode = "KH-DL-002", DealerSubName = "Công ty CP Ô tô Nam Sài Gòn Quận 1", CustomerCode = "KH-DL-002",
                ProductCode = "COMBO-BD1", ProductName = "Gói bảo dưỡng cấp 1 (50 bộ)",
                TotalValOrdActual = 26_000_000, TotalValDiscountActual = 1_000_000,
                TotalPriceAfterDiscount = 25_000_000, TotalValPaid = 25_000_000, TotalValRemain = 0,
                OrdStatus = "FINISH", OrderDate = "2026-03-28", Remark = "Đã nghiệm thu và quyết toán", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-5)
            },
            new()
            {
                OrderPoNo = "PO-2026-0005", AreaCode = "MN-CT", AreaName = "Tây Nam Bộ",
                DealerCode = "KH-DL-005", DealerSubName = "Garage Tây Đô Auto Service Cần Thơ", CustomerCode = "KH-DL-005",
                ProductCode = "PT-LOP", ProductName = "Lốp Michelin 215/60R17",
                TotalValOrdActual = 21_200_000, TotalValDiscountActual = 0,
                TotalPriceAfterDiscount = 21_200_000, TotalValPaid = 0, TotalValRemain = 21_200_000,
                OrdStatus = "CANCEL", OrderDate = "2026-03-25", Remark = "Đại lý đổi quy cách lốp", CreateBy = "kien"
            },
            new()
            {
                OrderPoNo = "PO-2026-0006", AreaCode = "MN-HCM", AreaName = "TP. Hồ Chí Minh & Đông Nam Bộ",
                DealerCode = "KH-DL-002", DealerSubName = "Công ty CP Ô tô Nam Sài Gòn Quận 1", CustomerCode = "KH-DL-002",
                ProductCode = "COMBO-PHANH", ProductName = "Bộ đại tu hệ thống phanh Brembo (15 bộ)",
                TotalValOrdActual = 65_250_000, TotalValDiscountActual = 3_250_000,
                TotalPriceAfterDiscount = 62_000_000, TotalValPaid = 31_000_000, TotalValRemain = 31_000_000,
                OrdStatus = "APPROVE", OrderDate = "2026-04-04", Remark = "Đơn ưu tiên giao kho Quận 7", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-1)
            },
            new()
            {
                OrderPoNo = "PO-2026-0007", AreaCode = "MB-HN", AreaName = "Hà Nội & Lân cận",
                DealerCode = "KH-DL-001", DealerSubName = "Garage Ô tô Thăng Long - Nam Từ Liêm", CustomerCode = "KH-DL-001",
                ProductCode = "COMBO-BD2", ProductName = "Gói bảo dưỡng toàn diện 20.000km (25 bộ)",
                TotalValOrdActual = 49_750_000, TotalValDiscountActual = 2_450_000,
                TotalPriceAfterDiscount = 47_300_000, TotalValPaid = 47_300_000, TotalValRemain = 0,
                OrdStatus = "FINISH", OrderDate = "2026-04-05", Remark = "Đã bàn giao đủ hóa đơn VAT", CreateBy = "admin", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-3)
            },
            new()
            {
                OrderPoNo = "PO-2026-0008", AreaCode = "MT-DN", AreaName = "Đà Nẵng - Quảng Nam",
                DealerCode = "KH-DL-003", DealerSubName = "Trung tâm Phụ tùng Ô tô Sông Hàn Đà Nẵng", CustomerCode = "KH-DL-003",
                ProductCode = "PT-GIAM-XOC-TR", ProductName = "Giảm xóc trước thủy lực + Rotuyn lái",
                TotalValOrdActual = 38_400_000, TotalValDiscountActual = 1_400_000,
                TotalPriceAfterDiscount = 37_000_000, TotalValPaid = 10_000_000, TotalValRemain = 27_000_000,
                OrdStatus = "PENDING", OrderDate = "2026-04-06", Remark = "Chờ giám đốc vùng phê duyệt hạn mức", CreateBy = "kien"
            },
            new()
            {
                OrderPoNo = "PO-2026-0009", AreaCode = "MB-HP", AreaName = "Duyên hải Bắc Bộ",
                DealerCode = "KH-DL-004", DealerSubName = "Đại lý Phụ tùng Đất Cảng Hải Phòng", CustomerCode = "KH-DL-004",
                ProductCode = "PT-CAM-HANH-TRINH", ProductName = "Camera hành trình 4K GPS Bosch (20 bộ)",
                TotalValOrdActual = 65_000_000, TotalValDiscountActual = 5_000_000,
                TotalPriceAfterDiscount = 60_000_000, TotalValPaid = 40_000_000, TotalValRemain = 20_000_000,
                OrdStatus = "DELIVERY", OrderDate = "2026-04-07", Remark = "Xuất kho theo danh sách Serial", CreateBy = "kien", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddHours(-12)
            },
            new()
            {
                OrderPoNo = "PO-2026-0010", AreaCode = "MN-CT", AreaName = "Tây Nam Bộ",
                DealerCode = "KH-DL-005", DealerSubName = "Garage Tây Đô Auto Service Cần Thơ", CustomerCode = "KH-DL-005",
                ProductCode = "PT-LOP-BASE-18", ProductName = "Lốp Michelin Primacy 4 225/55R18 (24 lốp)",
                TotalValOrdActual = 78_000_000, TotalValDiscountActual = 4_000_000,
                TotalPriceAfterDiscount = 74_000_000, TotalValPaid = 74_000_000, TotalValRemain = 0,
                OrdStatus = "FINISH", OrderDate = "2026-04-08", Remark = "Giao hoàn tất qua tuyến Cần Thơ", CreateBy = "admin", ApprovedBy = "admin", ApprovedDTimeUtc = DateTime.UtcNow.AddDays(-1)
            }
        };
        var existPoNos = (await db.OrderPos.Select(o => o.OrderPoNo).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addedPos = false;
        foreach (var po in seedOrders)
        {
            if (existPoNos.Add(po.OrderPoNo))
            {
                db.OrderPos.Add(po);
                addedPos = true;
            }
        }
        if (addedPos) await db.SaveChangesAsync();

        // 5b. Chi tiết dòng hàng OrderPoDtl (cho phép đơn đặt hàng nhiều dòng SKU + tính VAT tự động)
        var allOrderPos = await db.OrderPos.Include(o => o.Items).ToListAsync();
        var ordersWithoutLines = allOrderPos.Where(o => o.Items.Count == 0).ToList();
        if (ordersWithoutLines.Count > 0)
        {
            var prodMap = await db.Products.ToDictionaryAsync(p => p.Code, p => p, StringComparer.OrdinalIgnoreCase);
            var lineTemplates = new Dictionary<string, (string code, string unit, decimal qty, decimal unitPrice, decimal disc, decimal vat)[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["PO-2026-0001"] = new[] { ("PT-LOC-DAU", "cái", 100m, 150_000m, 500_000m, 10m), ("PT-DAU-NHOT", "can 4L", 30m, 780_000m, 1_500_000m, 10m), ("PT-LOC-GIO", "cái", 20m, 220_000m, 250_000m, 10m) },
                ["PO-2026-0002"] = new[] { ("PT-ACQUY", "cái", 25m, 1_950_000m, 2_500_000m, 10m), ("PT-BONG-DEN", "cái", 40m, 200_000m, 500_000m, 10m) },
                ["PO-2026-0003"] = new[] { ("PT-MA-PHANH-TR", "bộ", 20m, 780_000m, 600_000m, 10m), ("PT-DIA-PHANH", "cái", 10m, 1_450_000m, 1_000_000m, 10m) },
                ["PO-2026-0004"] = new[] { ("COMBO-BD1", "gói", 20m, 1_150_000m, 1_000_000m, 10m), ("PT-DAU-PHANH", "cái", 10m, 165_000m, 0m, 10m) },
                ["PO-2026-0005"] = new[] { ("PT-LOP", "cái", 8m, 2_650_000m, 0m, 10m) },
                ["PO-2026-0006"] = new[] { ("COMBO-PHANH", "bộ", 12m, 4_350_000m, 2_250_000m, 10m), ("PT-MA-PHANH-SAU", "bộ", 10m, 680_000m, 500_000m, 10m) },
                ["PO-2026-0007"] = new[] { ("COMBO-BD2", "gói", 20m, 1_990_000m, 2_000_000m, 10m), ("PT-BUGI", "cái", 32m, 160_000m, 450_000m, 10m) },
                ["PO-2026-0008"] = new[] { ("PT-GIAM-XOC-TR", "cái", 16m, 1_790_000m, 900_000m, 10m), ("PT-ROTUYN-LAI", "cái", 12m, 560_000m, 500_000m, 10m) },
                ["PO-2026-0009"] = new[] { ("PT-CAM-HANH-TRINH", "bộ", 18m, 3_250_000m, 4_000_000m, 10m), ("PT-GAT-MUA-24", "cái", 20m, 220_000m, 500_000m, 10m) },
                ["PO-2026-0010"] = new[] { ("PT-LOP-BASE-18", "cái", 20m, 3_250_000m, 3_500_000m, 10m), ("PT-LOP", "cái", 4m, 2_650_000m, 500_000m, 10m) }
            };

            foreach (var po in ordersWithoutLines)
            {
                var specs = lineTemplates.TryGetValue(po.OrderPoNo, out var foundSpecs)
                    ? foundSpecs
                    : new (string code, string unit, decimal qty, decimal unitPrice, decimal disc, decimal vat)[] { (po.ProductCode ?? "PT-LOC-DAU", "cái", 10m, 150_000m, 0m, 10m) };

                var lineNo = 1;
                var newLines = new List<OrderPoDtl>();
                foreach (var sp in specs)
                {
                    prodMap.TryGetValue(sp.code, out var prd);
                    var dtl = new OrderPoDtl
                    {
                        OrderPoId = po.Id,
                        OrderPoNo = po.OrderPoNo,
                        LineNo = lineNo++,
                        ProductCode = prd?.Code ?? sp.code,
                        ProductName = prd?.Name ?? po.ProductName ?? sp.code,
                        UnitCode = sp.unit,
                        Qty = sp.qty,
                        UnitPrice = sp.unitPrice,
                        DiscountAmount = sp.disc,
                        VatRate = sp.vat
                    };
                    Services.ProductCenterBiz.ComputeOrderPoLine(dtl);
                    newLines.Add(dtl);
                    po.Items.Add(dtl);
                }

                var (totOrd, totDisc, totVat, afterDisc, remain) = Services.ProductCenterBiz.ComputeOrderPoFromLines(newLines, 0m, po.TotalValPaid);
                po.TotalValOrdActual = totOrd;
                po.TotalValDiscountActual = totDisc;
                po.TotalVatAmount = totVat;
                po.TotalPriceAfterDiscount = afterDisc;
                po.TotalValRemain = remain;
                if (newLines.Count > 0)
                {
                    po.ProductCode = newLines[0].ProductCode;
                    po.ProductName = newLines.Count == 1 ? newLines[0].ProductName : $"{newLines[0].ProductName} (+{newLines.Count - 1} SKU)";
                }
            }
            await db.SaveChangesAsync();
        }

        // 5c. Định nghĩa nhãn trường mở rộng sản phẩm (Product_CustomField) & giá trị mẫu trên SKU
        var seedCustomFields = new (string code, string name)[]
        {
            ("CustomField1", "Mã OEM / Part Number"),
            ("CustomField2", "Dòng xe tương thích"),
            ("CustomField3", "Nhà máy / Xuất xứ lô"),
            ("CustomField4", "Chính sách bảo hành"),
            ("CustomField5", "Quy cách đóng gói chuẩn")
        };
        var existCfCodes = (await db.ProductCustomFields.Select(f => f.ProductCustomFieldCode).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addedCf = false;
        foreach (var (cfCode, cfName) in seedCustomFields)
        {
            if (existCfCodes.Add(cfCode))
            {
                db.ProductCustomFields.Add(new ProductCustomField
                {
                    ProductCustomFieldCode = cfCode,
                    ProductCustomFieldName = cfName,
                    DbPhysicalType = "NVARCHAR(250)",
                    FlagActive = "1",
                    LogLUBy = "system"
                });
                addedCf = true;
            }
        }
        if (addedCf) await db.SaveChangesAsync();

        var prodsNeedCf = await db.Products.Where(p => p.CustomField1 == null && p.CustomField2 == null).ToListAsync();
        if (prodsNeedCf.Count > 0)
        {
            foreach (var pr in prodsNeedCf)
            {
                pr.CustomField1 = $"OEM-{pr.Code}";
                pr.CustomField2 = pr.ProductType == "SERVICE" ? "Tất cả dòng xe du lịch" : "VinaCore / Toyota / Mazda / Kia";
                pr.CustomField3 = pr.ProductOrigin ?? "Việt Nam";
                pr.CustomField4 = pr.ProductType == "SERVICE" ? "Bảo hành dịch vụ 3 tháng / 5.000km" : "12 tháng chính hãng 1 đổi 1";
                pr.CustomField5 = $"ĐVT chuẩn: {pr.Uom} ({pr.ProductStd ?? "OEM"})";
            }
            await db.SaveChangesAsync();
        }

        // 5d. Bảng giá theo phiên bản / quy cách (Mst_SpecPrice)
        if (!await db.SpecPrices.AnyAsync())
        {
            var seedSpecPrices = new SpecPrice[]
            {
                new() { SpecCode = "PT-LOC-DAU", SpecName = "Lọc dầu động cơ", UnitCode = "cái", AreaCode = "ALL", CustomerGrpCode = "ALL", BuyPrice = 85_000, SellPrice = 150_000, DiscountVnd = 0, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá niêm yết toàn quốc", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-LOC-DAU", SpecName = "Lọc dầu động cơ", UnitCode = "hộp 10 cái", AreaCode = "MB-HN", CustomerGrpCode = "DAILY", BuyPrice = 820_000, SellPrice = 1_380_000, DiscountVnd = 40_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá sỉ Đại lý cấp 1 Hà Nội", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-DAU-NHOT", SpecName = "Dầu nhớt 5W-30 (1L)", UnitCode = "lít", AreaCode = "ALL", CustomerGrpCode = "ALL", BuyPrice = 130_000, SellPrice = 210_000, DiscountVnd = 0, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá bán lẻ tiêu chuẩn", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-DAU-NHOT", SpecName = "Dầu nhớt 5W-30 (1L)", UnitCode = "can 4L", AreaCode = "ALL", CustomerGrpCode = "DAILY", BuyPrice = 500_000, SellPrice = 780_000, DiscountVnd = 20_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá đại lý quy cách Can 4L", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-DAU-NHOT", SpecName = "Dầu nhớt 5W-30 (1L)", UnitCode = "thùng 12L", AreaCode = "MN-HCM", CustomerGrpCode = "DAILY", BuyPrice = 1_450_000, SellPrice = 2_220_000, DiscountVnd = 80_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá đại lý khu vực TP.HCM", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-ACQUY", SpecName = "Ắc quy 12V-60Ah", UnitCode = "cái", AreaCode = "MB-HP", CustomerGrpCode = "DAILY", BuyPrice = 1_350_000, SellPrice = 1_890_000, DiscountVnd = 50_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Ưu đãi đại lý Duyên hải Bắc Bộ", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-MA-PHANH-TR", SpecName = "Má phanh trước Ceramic", UnitCode = "bộ", AreaCode = "MT-DN", CustomerGrpCode = "DAILY", BuyPrice = 480_000, SellPrice = 760_000, DiscountVnd = 20_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Chính sách giá miền Trung", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-LOP", SpecName = "Lốp Michelin 215/60R17", UnitCode = "cái", AreaCode = "ALL", CustomerGrpCode = "ALL", BuyPrice = 1_850_000, SellPrice = 2_650_000, DiscountVnd = 0, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá niêm yết Michelin R17", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-LOP-BASE-18", SpecName = "Lốp Michelin Primacy 4 225/55R18", UnitCode = "cái", AreaCode = "MN-CT", CustomerGrpCode = "DAILY", BuyPrice = 2_350_000, SellPrice = 3_150_000, DiscountVnd = 100_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Giá đại lý Tây Nam Bộ R18", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "COMBO-BD1", SpecName = "Gói bảo dưỡng cấp 1 (5.000km)", UnitCode = "gói", AreaCode = "ALL", CustomerGrpCode = "DAILY", BuyPrice = 725_000, SellPrice = 1_120_000, DiscountVnd = 30_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Gói combo đại lý tiêu chuẩn", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "COMBO-PHANH", SpecName = "Bộ đại tu hệ thống phanh Brembo", UnitCode = "bộ", AreaCode = "MN-HCM", CustomerGrpCode = "DAILY", BuyPrice = 2_885_000, SellPrice = 4_250_000, DiscountVnd = 100_000, VatRateCode = "VAT10", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Gói đại tu phanh khu vực miền Nam", FlagActive = "1", LogLUBy = "system" },
                new() { SpecCode = "PT-CAM-HANH-TRINH", SpecName = "Camera hành trình 4K GPS", UnitCode = "bộ", AreaCode = "ALL", CustomerGrpCode = "ALL", BuyPrice = 2_100_000, SellPrice = 3_250_000, DiscountVnd = 0, VatRateCode = "VAT8", EffectDTimeStart = "2026-01-01", EffectDTimeEnd = "2026-12-31", Remark = "Áp dụng thuế VAT 8% thiết bị điện tử", FlagActive = "1", LogLUBy = "system" }
            };
            db.SpecPrices.AddRange(seedSpecPrices);
            await db.SaveChangesAsync();
        }

        // 6. Kho tài nguyên Media & CKFinder Connector (Images + Files + Folders)
        if (!await db.MediaAssets.AnyAsync())
        {
            var seededMedia = new List<MediaAsset>
            {
                new() { ResourceType = "Images", FolderPath = "/", FileName = "PhuTung", IsFolder = true, ContentType = "inode/directory", UrlPath = "/PhuTung/", CreateBy = "system", Description = "Thư mục ảnh phụ tùng OEM" },
                new() { ResourceType = "Images", FolderPath = "/", FileName = "BanVe", IsFolder = true, ContentType = "inode/directory", UrlPath = "/BanVe/", CreateBy = "system", Description = "Thư mục bản vẽ kỹ thuật CAD" },
                new() { ResourceType = "Files", FolderPath = "/", FileName = "Catalogue", IsFolder = true, ContentType = "inode/directory", UrlPath = "/Catalogue/", CreateBy = "system", Description = "Tài liệu kỹ thuật & Catalogue" },
                CreateSeedSvgMedia("Images", "/PhuTung/", "loc-dau-vinacore.svg", "Ảnh đại diện Lọc dầu VinaCore AutoParts 26300-35505", "#059669", "VINACORE OIL FILTER", "26300-35505 · OEM"),
                CreateSeedSvgMedia("Images", "/PhuTung/", "ma-phanh-brembo.svg", "Ảnh bộ má phanh trước Brembo Ceramic", "#0284c7", "BREMBO CERAMIC", "Front Brake Pad Set"),
                CreateSeedSvgMedia("Images", "/PhuTung/", "lop-michelin-r17.svg", "Ảnh lốp Michelin 215/60R17", "#0f766e", "MICHELIN 215/60R17", "Primacy SUV+"),
                CreateSeedSvgMedia("Images", "/BanVe/", "so-do-bom-combo-bd1.svg", "Bản vẽ sơ đồ gói bảo dưỡng COMBO-BD1", "#047857", "BOM COMBO-BD1", "Oil + Filter + Air"),
                CreateSeedTextMedia("Files", "/Catalogue/", "bang-gia-phu-tung-2026.csv", "text/csv; charset=utf-8", "csv", "Bảng giá niêm yết phụ tùng PIM 2026", "Code,Name,UOM,SalePrice\nPT-LOC-DAU,Loc dau dong co,cai,150000\nPT-DAU-NHOT,Dau nhot 5W-30,lit,210000\nCOMBO-BD1,Goi bao duong cap 1,goi,1150000\n"),
                CreateSeedTextMedia("Files", "/Catalogue/", "huong-dan-tich-hop-api.txt", "text/plain; charset=utf-8", "txt", "Tài liệu hướng dẫn tích hợp Catalog API", "ProductCenter PIM Pro - API Guide\nGET /api/products\nGET /api/products/{code}\nGET /api/v1/media/connector?command=Init\n")
            };
            db.MediaAssets.AddRange(seededMedia);
            await db.SaveChangesAsync();

            foreach (var m in seededMedia.Where(x => !x.IsFolder))
            {
                m.UrlPath = $"/api/v1/media/content/{m.Id}";
                if (m.ResourceType == "Images") m.ThumbUrl = m.UrlPath;
            }
            await db.SaveChangesAsync();
        }

        // 7. Backfill ApprovalStatus & Logistics dims cho sản phẩm cũ nếu thiếu
        var needBackfill = await db.Products.Where(p => string.IsNullOrEmpty(p.ApprovalStatus) || (p.ProductType != "SERVICE" && p.WeightGram == 0)).ToListAsync();
        if (needBackfill.Count > 0)
        {
            foreach (var pr in needBackfill)
            {
                if (string.IsNullOrEmpty(pr.ApprovalStatus)) pr.ApprovalStatus = "Published";
                if (pr.ProductType != "SERVICE" && pr.WeightGram == 0)
                {
                    pr.WeightGram = 750;
                    pr.LengthCm = 22;
                    pr.WidthCm = 16;
                    pr.HeightCm = 12;
                }
            }
            await db.SaveChangesAsync();
        }

        // 8. Seed Ma trận Biến thể (ProductVariants)
        if (!await db.ProductVariants.AnyAsync())
        {
            var matProd = await db.Products.FirstOrDefaultAsync(p => p.Code == "PT-THAM-SAN-5D");
            var tireProd = await db.Products.FirstOrDefaultAsync(p => p.Code == "PT-LOP");
            var variants = new List<ProductVariant>();
            if (matProd != null)
            {
                foreach (var color in new[] { "Đen", "Kem", "Nâu Da Bò" })
                {
                    foreach (var size in new[] { "5 Chỗ", "7 Chỗ" })
                    {
                        var cCode = color == "Đen" ? "BLK" : color == "Kem" ? "BEI" : "BRN";
                        var sCode = size == "5 Chỗ" ? "5S" : "7S";
                        variants.Add(new ProductVariant
                        {
                            ProductId = matProd.Id,
                            SkuCode = $"{matProd.Code}-{cCode}-{sCode}",
                            Color = color,
                            Size = size,
                            SpecLabel = $"{color} · {size}",
                            CostPrice = size == "7 Chỗ" ? 820_000 : 720_000,
                            SalePrice = size == "7 Chỗ" ? 1_450_000 : 1_250_000,
                            StockQty = 25,
                            FlagActive = "1"
                        });
                    }
                }
            }
            if (tireProd != null)
            {
                foreach (var spec in new[] { ("Đen", "215/60R17", 1_850_000m, 2_650_000m), ("Đen", "225/55R18", 2_350_000m, 3_250_000m) })
                {
                    variants.Add(new ProductVariant
                    {
                        ProductId = tireProd.Id,
                        SkuCode = $"{tireProd.Code}-{spec.Item2.Replace("/", "")}",
                        Color = spec.Item1,
                        Size = spec.Item2,
                        SpecLabel = $"Michelin {spec.Item2}",
                        CostPrice = spec.Item3,
                        SalePrice = spec.Item4,
                        StockQty = 16,
                        FlagActive = "1"
                    });
                }
            }
            if (variants.Count > 0)
            {
                db.ProductVariants.AddRange(variants);
                await db.SaveChangesAsync();
            }
        }

        // 9. Seed Nhật ký Đồng bộ Đa kênh (ChannelSyncLogs)
        if (!await db.ChannelSyncLogs.AnyAsync())
        {
            var pubProds = await db.Products.Where(p => p.ApprovalStatus == "Published").OrderBy(p => p.Code).Take(4).ToListAsync();
            var logs = new List<ChannelSyncLog>();
            foreach (var pr in pubProds)
            {
                logs.Add(new ChannelSyncLog
                {
                    ProductId = pr.Id,
                    ProductCode = pr.Code,
                    ChannelCode = "Shopee",
                    CompletenessScore = 95,
                    ReadinessStatus = "SYNCED",
                    MissingFieldsJson = "[]",
                    PayloadPreviewJson = $"{{\"sku\":\"{pr.Code}\",\"price\":{pr.SalePrice},\"weight_g\":{pr.WeightGram}}}",
                    SyncedBy = "system",
                    SyncedAtUtc = DateTime.UtcNow.AddHours(-2)
                });
                logs.Add(new ChannelSyncLog
                {
                    ProductId = pr.Id,
                    ProductCode = pr.Code,
                    ChannelCode = "MiniDMS",
                    CompletenessScore = 100,
                    ReadinessStatus = "SYNCED",
                    MissingFieldsJson = "[]",
                    PayloadPreviewJson = $"{{\"sku\":\"{pr.Code}\",\"uom\":\"{pr.Uom}\",\"vat\":\"{pr.VatRateCode}\"}}",
                    SyncedBy = "system",
                    SyncedAtUtc = DateTime.UtcNow.AddHours(-1)
                });
            }
            if (logs.Count > 0)
            {
                db.ChannelSyncLogs.AddRange(logs);
                await db.SaveChangesAsync();
            }
        }

        // 10. Backfill DAM metadata (Tags, AssetCategory, WidthPx/HeightPx, Sha256Hash, ProductCode)
        var mediaList = await db.MediaAssets.Where(m => !m.IsFolder).ToListAsync();
        var mediaUpdated = false;
        foreach (var m in mediaList)
        {
            if (string.IsNullOrWhiteSpace(m.Sha256Hash) && !string.IsNullOrWhiteSpace(m.DataBase64))
            {
                try
                {
                    var rawBytes = Convert.FromBase64String(m.DataBase64);
                    m.Sha256Hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rawBytes)).ToLowerInvariant();
                    mediaUpdated = true;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[MiniPIM] Seeder media hash decode skipped ({ex.GetType().Name})");
                }
            }
            if (string.IsNullOrWhiteSpace(m.Tags))
            {
                if (m.FileName.Contains("loc-dau", StringComparison.OrdinalIgnoreCase))
                { m.Tags = "hero,shopee,tiktok,website,oem"; m.AssetCategory = "ProductHero"; m.ProductCode = "PT-LOC-DAU"; m.WidthPx = 1000; m.HeightPx = 1000; }
                else if (m.FileName.Contains("ma-phanh", StringComparison.OrdinalIgnoreCase))
                { m.Tags = "hero,shopee,brembo,website"; m.AssetCategory = "ProductHero"; m.ProductCode = "PT-MA-PHANH-TR"; m.WidthPx = 1000; m.HeightPx = 1000; }
                else if (m.FileName.Contains("lop-michelin", StringComparison.OrdinalIgnoreCase))
                { m.Tags = "hero,tiktok,michelin,gallery"; m.AssetCategory = "ProductHero"; m.ProductCode = "PT-LOP"; m.WidthPx = 1200; m.HeightPx = 1200; }
                else if (m.FileName.Contains("bom-combo", StringComparison.OrdinalIgnoreCase))
                { m.Tags = "datasheet,bom,diagram"; m.AssetCategory = "Datasheet"; m.ProductCode = "COMBO-BD1"; m.WidthPx = 1080; m.HeightPx = 720; }
                else if (m.ResourceType == "Files")
                { m.Tags = "datasheet,price-list,api"; m.AssetCategory = "Datasheet"; }
                else
                { m.Tags = "gallery,pim"; m.AssetCategory = "Gallery"; if (m.WidthPx == 0) { m.WidthPx = 900; m.HeightPx = 900; } }
                mediaUpdated = true;
            }
        }
        if (mediaUpdated) await db.SaveChangesAsync();

        // 11. Seed Cấu hình Kênh phân phối (MstChannels: Shopee, TikTokShop, Lazada, Website, MiniDMS, MiniWMS, QinvoiceLite)
        var seedChannels = new (string Code, string Name, string Type, int MinPx, bool Dims, bool Vat, int MinComp)[]
        {
            ("Shopee", "Shopee Mall / Marketplace", "Marketplace", 800, true, true, 75),
            ("TikTokShop", "TikTok Shop VN", "Marketplace", 800, true, true, 75),
            ("Lazada", "Lazada LazMall", "Marketplace", 800, true, true, 75),
            ("Website", "Website TMĐT & Catalog Online", "WebCatalog", 600, false, true, 70),
            ("MiniDMS", "Hệ thống Phân phối Đại lý (DMS)", "Ecosystem", 0, false, true, 65),
            ("MiniWMS", "Quản lý Kho & Logistics (WMS)", "Ecosystem", 0, true, false, 65),
            ("QinvoiceLite", "Hóa đơn Điện tử TT78 (QinvoiceLite)", "Ecosystem", 0, false, true, 55)
        };
        var existChannels = (await db.MstChannels.Select(c => c.ChannelCode).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addedCh = false;
        foreach (var ch in seedChannels)
        {
            if (existChannels.Add(ch.Code))
            {
                db.MstChannels.Add(new MstChannel
                {
                    ChannelCode = ch.Code,
                    ChannelName = ch.Name,
                    ChannelType = ch.Type,
                    MinImagePx = ch.MinPx,
                    RequireDims = ch.Dims,
                    RequireVat = ch.Vat,
                    MinCompleteness = ch.MinComp,
                    AutoSyncOnPublish = true,
                    FlagActive = "1"
                });
                addedCh = true;
            }
        }
        if (addedCh) await db.SaveChangesAsync();

        // 12. Seed ProductVersions v1 cho các sản phẩm đã Published
        if (!await db.ProductVersions.AnyAsync())
        {
            var pubs = await db.Products.Where(p => p.ApprovalStatus == "Published").OrderBy(p => p.Code).Take(12).ToListAsync();
            foreach (var pr in pubs)
            {
                db.ProductVersions.Add(new ProductVersion
                {
                    ProductId = pr.Id,
                    ProductCode = pr.Code,
                    VersionNo = 1,
                    ApprovalStatus = pr.ApprovalStatus,
                    SnapshotJson = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        pr.Code, pr.Name, pr.ProductNameEn, pr.Uom, pr.VatRateCode,
                        pr.CostPrice, pr.SalePrice, pr.WeightGram, pr.LengthCm, pr.WidthCm, pr.HeightCm,
                        pr.ProductOrigin, pr.ProductStd, pr.Gtin, pr.Barcode, pr.Description
                    }),
                    ChangeSummary = "Phiên bản phát hành chuẩn ban đầu (v1)",
                    CreatedBy = pr.ReviewedBy ?? "category.mgr",
                    CreatedAtUtc = pr.ReviewedAtUtc ?? DateTime.UtcNow
                });
            }
            if (pubs.Count > 0) await db.SaveChangesAsync();
        }

        // 13. Thay ảnh chữ của bản cũ bằng hình minh họa. Ảnh người dùng tải lên và ô ảnh trống giữ nguyên.
        var oldCards = (await db.Products.Where(p => p.ImageUrl != null && p.ImageUrl.StartsWith("data:image/svg+xml;base64,")).ToListAsync())
            .Where(p => IsOldTextCard(p.ImageUrl!)).ToList();
        foreach (var pr in oldCards) pr.ImageUrl = BuildInlineSvgDataUrl(pr.Code, pr.Name, "#7e2066");
        if (oldCards.Count > 0) await db.SaveChangesAsync();

        // 14. Seed EntityAuditLogs mẫu cho SKU, BOM & Bảng giá quy cách hiện có
        if (!await db.EntityAuditLogs.AnyAsync())
        {
            var orgId = db.CurrentOrgId;
            var now = DateTime.UtcNow;
            var seedProducts = await db.Products.Include(p => p.Bom).AsNoTracking().ToListAsync();
            var byCode = seedProducts.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
            var seededLogs = new List<EntityAuditLog>();

            if (byCode.TryGetValue("PT-LOC-DAU", out var pLoc))
            {
                var snapAfter = AuditTrailService.BuildProductSnapshot(pLoc);
                var snapBeforeInit = new Dictionary<string, object?>(snapAfter, StringComparer.Ordinal)
                {
                    ["CostPrice"] = 78_000m,
                    ["SalePrice"] = 135_000m,
                    ["ProductStd"] = "OEM-2024",
                    ["ApprovalStatus"] = "Review"
                };
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "Product", pLoc.Id.ToString(), pLoc.Code, pLoc.Name,
                    "Create", "Tạo mới sản phẩm (SKU)", "nguyen.van.an", "Product Manager",
                    new Dictionary<string, object?>(StringComparer.Ordinal), snapBeforeInit,
                    now.AddDays(-5), "Khởi tạo hồ sơ SKU Lọc dầu động cơ"));
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "Product", pLoc.Id.ToString(), pLoc.Code, pLoc.Name,
                    "Update", "Cập nhật thông tin SKU", "tran.thi.bich", "Merchandising",
                    snapBeforeInit, snapAfter,
                    now.AddDays(-2)));
            }

            if (byCode.TryGetValue("PT-MA-PHANH-TR", out var pPhanh))
            {
                var snapAfter = AuditTrailService.BuildProductSnapshot(pPhanh);
                var snapBefore = new Dictionary<string, object?>(snapAfter, StringComparer.Ordinal)
                {
                    ["CostPrice"] = 450_000m,
                    ["SalePrice"] = 720_000m,
                    ["WeightGram"] = 800m,
                    ["Description"] = "Phụ tùng chính hãng — Má phanh trước (phiên bản cũ)"
                };
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "Product", pPhanh.Id.ToString(), pPhanh.Code, pPhanh.Name,
                    "Update", "Cập nhật giá & thông số đóng gói SKU", "le.minh.tuan", "Product Manager",
                    snapBefore, snapAfter,
                    now.AddDays(-1).AddHours(-4)));
            }

            if (byCode.TryGetValue("PT-CAN-TRUOC-SF", out var pCan))
            {
                var snapAfter = AuditTrailService.BuildProductSnapshot(pCan);
                var snapBefore = new Dictionary<string, object?>(snapAfter, StringComparer.Ordinal)
                {
                    ["ApprovalStatus"] = "Draft",
                    ["SalePrice"] = 4_800_000m
                };
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "Product", pCan.Id.ToString(), pCan.Code, pCan.Name,
                    "Workflow", "Chuyển trạng thái phê duyệt SKU", "content.staff", "Merchandising",
                    snapBefore, snapAfter,
                    now.AddHours(-16)));
            }

            if (byCode.TryGetValue("COMBO-BD1", out var pCombo) && pCombo.Bom.Count > 0)
            {
                var afterBom = AuditTrailService.BuildBomSnapshot(pCombo.Code, pCombo.Bom);
                var oldBomLines = pCombo.Bom.Take(Math.Max(1, pCombo.Bom.Count - 1)).ToList();
                var beforeBom = AuditTrailService.BuildBomSnapshot(pCombo.Code, oldBomLines);
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "BomLine", pCombo.Id.ToString(), pCombo.Code, $"Định mức BOM — {pCombo.Name}",
                    "BomUpdate", "Cập nhật định mức BOM", "kythuat.xuong", "Product Manager",
                    beforeBom, afterBom,
                    now.AddHours(-9)));
            }

            var firstSpec = await db.SpecPrices.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync();
            if (firstSpec != null)
            {
                var spAfter = AuditTrailService.BuildSpecPriceSnapshot(firstSpec);
                var spBefore = new Dictionary<string, object?>(spAfter, StringComparer.Ordinal)
                {
                    ["SellPrice"] = Math.Max(0m, firstSpec.SellPrice - 15_000m),
                    ["DiscountVnd"] = firstSpec.DiscountVnd + 5_000m,
                    ["Remark"] = "Bảng giá niêm yết kỳ trước"
                };
                seededLogs.Add(AuditTrailService.BuildAuditLogRecord(
                    orgId, "SpecPrice", firstSpec.Id.ToString(), firstSpec.SpecCode,
                    $"{firstSpec.SpecCode} ({firstSpec.UnitCode} · {firstSpec.AreaCode ?? "ALL"})",
                    "Update", "Cập nhật bảng giá quy cách", "pricing.lead", "Admin",
                    spBefore, spAfter,
                    now.AddHours(-4)));
            }

            if (seededLogs.Count > 0)
            {
                db.EntityAuditLogs.AddRange(seededLogs);
                await db.SaveChangesAsync();
            }
        }
    }

    private static bool IsOldTextCard(string dataUrl)
    {
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(dataUrl[(dataUrl.IndexOf(',') + 1)..])).Contains("VINACORE PIM · SKU"); }
        catch (FormatException) { return false; }
    }

    /// <summary>Hình minh họa hàng mẫu, vẽ theo loại phụ tùng (đoán từ mã hàng).</summary>
    private static string BuildInlineSvgDataUrl(string code, string name, string hex)
    {
        static string Spokes(int n, string shape) => string.Concat(Enumerable.Range(0, n).Select(i => $"<g transform='rotate({(360.0 / n * i).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)})'>{shape}</g>"));
        var c = code.ToUpperInvariant();
        const string Disc = "<circle r='150' fill='url(#m)' stroke='#5c6773' stroke-width='3'/><circle r='126' fill='none' stroke='#8d99a5' stroke-width='2'/><circle r='66' fill='#59636e'/><circle r='56' fill='url(#m)'/><circle r='25' fill='#2b323a'/>";
        const string Filter = "<rect x='-78' y='-112' width='156' height='220' rx='16' fill='url(#a)'/><rect x='-78' y='-60' width='156' height='92' fill='#fff' opacity='.9'/><path d='M-52 -30h104M-52 -8h70M-52 12h88' stroke='#2b323a' stroke-width='8'/><ellipse cy='-112' rx='78' ry='22' fill='url(#m)'/><ellipse cy='-114' rx='26' ry='8' fill='#2b323a'/><rect x='-86' y='96' width='172' height='26' rx='8' fill='url(#m)'/>";
        const string Bottle = "<path d='M-86 -60 Q-86 -96 -50 -100 L-34 -100 V-136 H30 V-100 Q86 -96 86 -40 V112 Q86 130 68 130 H-68 Q-86 130 -86 112Z' fill='url(#a)'/><rect x='-40' y='-158' width='76' height='34' rx='6' fill='#2b323a'/><rect x='-64' y='-26' width='128' height='110' rx='8' fill='#fff' opacity='.92'/><path d='M0 -8 Q34 34 0 62 Q-34 34 0 -8Z' fill='#d99a2b'/>";
        var pic =
            c.Contains("LOP") && !c.Contains("COMBO") ? "<circle r='155' fill='#23282e'/>" + Spokes(36, "<path d='M-7 -154 L0 -132 L7 -154' fill='none' stroke='#5a636d' stroke-width='4'/>") + "<circle r='108' fill='#14181c'/><circle r='98' fill='url(#m)'/><circle r='84' fill='#3a434c'/>" + Spokes(5, "<path d='M-17 0 L-11 -90 H11 L17 0Z' fill='url(#m)'/>") + "<circle r='24' fill='url(#m)' stroke='#59636e' stroke-width='4'/>"
            : c.Contains("DIA-PHANH") || c.Contains("COMBO-PHANH") ? Disc + Spokes(30, "<circle cx='-6' cy='-138' r='4' fill='#4a545e'/><circle cx='4' cy='-100' r='4' fill='#4a545e'/>") + Spokes(5, "<circle cy='-42' r='7' fill='#2b323a'/>") + (c.Contains("COMBO") ? "<path d='M88 -96 Q170 0 88 96 L128 124 Q214 0 128 -124Z' fill='url(#a)'/>" : "")
            : c.Contains("MA-PHANH") ? "<path d='M-160 40 Q0 -130 160 40 L132 104 Q0 -32 -132 104Z' fill='#59636e'/><path d='M-140 34 Q0 -104 140 34 L118 80 Q0 -34 -118 80Z' fill='url(#a)'/><path d='M0 -46V22' stroke='#2b323a' stroke-width='9'/><g transform='translate(0 74) scale(.8)'><path d='M-160 40 Q0 -130 160 40 L132 104 Q0 -32 -132 104Z' fill='#7a8691'/></g>"
            : c.Contains("DAU-NHOT") || c.Contains("DAU-PHANH") ? Bottle
            : c.Contains("LOC-GIO") || c.Contains("DIEUHOA") ? "<rect x='-165' y='-105' width='330' height='210' rx='14' fill='#2b323a'/><rect x='-148' y='-88' width='296' height='176' fill='#f2ead9'/>" + string.Concat(Enumerable.Range(0, 18).Select(i => $"<path d='M{-140 + i * 16} -88V88' stroke='#c9b48c' stroke-width='6'/>")) + "<rect x='-165' y='-105' width='330' height='210' rx='14' fill='none' stroke='url(#a)' stroke-width='10'/>"
            : c.Contains("LOC") || c.Contains("BD") ? (c.Contains("KIT") || c.Contains("COMBO") ? $"<g transform='translate(-92 8) scale(.82)'>{Filter}</g><g transform='translate(92 0) scale(.84)'>{Bottle}</g>" : Filter)
            : c.Contains("BUGI") ? "<rect x='-16' y='-160' width='32' height='40' rx='6' fill='url(#m)'/><path d='M-26 -120H26L34 -10H-34Z' fill='#fbfbf9' stroke='#c9d0d6' stroke-width='3'/><path d='M-29 -86H29M-31 -62H31M-33 -38H33' stroke='#c9d0d6' stroke-width='5'/><path d='M-58 -10H58L64 40H-64Z' fill='url(#m)'/><rect x='-36' y='40' width='72' height='74' fill='#7a8691'/><path d='M-36 54H36M-36 70H36M-36 86H36M-36 102H36' stroke='#3a434c' stroke-width='5'/><path d='M0 114V132M30 114V146H-6' stroke='#3a434c' stroke-width='9' fill='none'/>"
            : c.Contains("ACQUY") ? "<rect x='-155' y='-70' width='310' height='180' rx='12' fill='#2b323a'/><rect x='-165' y='-94' width='330' height='46' rx='10' fill='url(#a)'/><rect x='-120' y='-124' width='46' height='34' rx='5' fill='url(#m)'/><rect x='74' y='-124' width='46' height='34' rx='5' fill='url(#m)'/><rect x='-112' y='-20' width='224' height='96' rx='8' fill='#fff' opacity='.93'/><path d='M12 -12L-26 34H2L-10 70L30 20H2Z' fill='#d99a2b'/>"
            : c.Contains("DEN") ? "<path d='M-60 -30 Q-60 -146 0 -152 Q60 -146 60 -30Z' fill='#fdf6df' stroke='#c9b48c' stroke-width='4'/><path d='M-18 -34V-92Q0 -118 18 -92V-34' fill='none' stroke='#d99a2b' stroke-width='6'/><path d='M-92 -30H92L74 14H-74Z' fill='url(#m)'/><rect x='-52' y='14' width='104' height='58' fill='#59636e'/><path d='M-30 72V122M0 72V122M30 72V122' stroke='url(#m)' stroke-width='15'/>"
            : c.Contains("CUROA") ? "<path d='M-90 -100 A100 100 0 0 0 -90 100 L100 66 A66 66 0 0 0 100 -66Z' fill='none' stroke='#23282e' stroke-width='34'/><path d='M-90 -100 A100 100 0 0 0 -90 100 L100 66 A66 66 0 0 0 100 -66Z' fill='none' stroke='#6b7682' stroke-width='4' stroke-dasharray='5 9'/><circle cx='-90' r='62' fill='url(#m)'/><circle cx='100' r='34' fill='url(#a)'/>"
            : c.Contains("BOM") ? "<rect x='-118' y='-62' width='190' height='134' rx='26' fill='url(#m)'/><rect x='-150' y='-34' width='40' height='78' rx='8' fill='#59636e'/><rect x='66' y='-26' width='84' height='40' rx='8' fill='url(#a)'/><rect x='-66' y='-120' width='70' height='62' rx='10' fill='url(#a)'/><circle cx='-22' cy='6' r='42' fill='#3a434c'/><circle cx='-22' cy='6' r='24' fill='url(#m)'/>"
            : c.Contains("XOC") ? "<g transform='rotate(24)'><rect x='-13' y='-160' width='26' height='150' fill='url(#m)'/><rect x='-33' y='0' width='66' height='140' rx='14' fill='#2b323a'/>" + string.Concat(Enumerable.Range(0, 7).Select(i => $"<path d='M-58 {-122 + i * 30} L58 {-104 + i * 30}' stroke='url(#a)' stroke-width='15' stroke-linecap='round'/>")) + "<circle cy='-160' r='24' fill='url(#m)'/><circle cy='146' r='24' fill='url(#m)'/></g>"
            : c.Contains("ROTUYN") ? "<g transform='rotate(-18)'><rect x='-160' y='-15' width='210' height='30' rx='9' fill='url(#m)'/><path d='M-150 -15V15M-136 -15V15M-122 -15V15M-108 -15V15M-94 -15V15' stroke='#59636e' stroke-width='5'/><circle cx='84' r='56' fill='#2b323a'/><circle cx='84' r='34' fill='url(#a)'/><rect x='72' y='-128' width='24' height='82' rx='5' fill='url(#m)'/></g>"
            : c.Contains("THAM") ? "<path d='M-150 -120H-20V60Q-20 120 -80 120H-130Q-164 120 -160 70Z' fill='#2b323a'/><path d='M150 -120H20V60Q20 120 80 120H130Q164 120 160 70Z' fill='#2b323a'/><path d='M-132 -90L-40 0M-132 -40L-44 50M-136 10L-60 88M132 -90L40 0M132 -40L44 50M136 10L60 88' stroke='#7e2066' stroke-width='6'/>"
            : c.Contains("CAM") ? "<rect x='-140' y='-66' width='280' height='150' rx='26' fill='#23282e'/><circle cx='40' cy='8' r='62' fill='url(#m)'/><circle cx='40' cy='8' r='46' fill='#14181c'/><circle cx='40' cy='8' r='28' fill='url(#a)'/><circle cx='28' cy='-6' r='9' fill='#fff'/><rect x='-112' y='-36' width='62' height='44' rx='6' fill='#4a545e'/><circle cx='-100' cy='50' r='8' fill='#c8372d'/><path d='M-20 -66V-112H36V-66' fill='#59636e'/>"
            : c.Contains("GAT") ? "<g transform='rotate(-24)'><path d='M-170 34H170' stroke='#14181c' stroke-width='14'/><path d='M-160 20Q0 -56 160 20' fill='none' stroke='url(#m)' stroke-width='16'/><rect x='-28' y='-50' width='56' height='40' rx='8' fill='url(#a)'/><path d='M0 -30L110 -120' stroke='#2b323a' stroke-width='15'/></g>"
            : c.Contains("CAN-") ? "<path d='M-172 -44Q0 -112 172 -44L150 66Q0 112 -150 66Z' fill='url(#a)'/><path d='M-92 -10H92L74 44H-74Z' fill='#23282e'/><path d='M-84 6H84M-80 22H80' stroke='#59636e' stroke-width='5'/><circle cx='-122' cy='22' r='18' fill='#fdf6df' stroke='#59636e' stroke-width='5'/><circle cx='122' cy='22' r='18' fill='#fdf6df' stroke='#59636e' stroke-width='5'/>"
            : "<g transform='rotate(45)'><path d='M-24 -40V130Q0 156 24 130V-40' fill='url(#m)'/><path d='M-56 -150V-86Q-56 -40 0 -34Q56 -40 56 -86V-150L26 -132V-90H-26V-132Z' fill='url(#m)'/></g><g transform='rotate(-45)'><rect x='-13' y='-150' width='26' height='150' fill='url(#m)'/><rect x='-28' y='0' width='56' height='140' rx='18' fill='url(#a)'/></g>";
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="640" height="480" viewBox="0 0 640 480"><title>{System.Net.WebUtility.HtmlEncode(name)}</title>
            <defs><linearGradient id="b" x2="0" y2="1"><stop stop-color="#fbfafb"/><stop offset=".72" stop-color="#ebe7ea"/><stop offset=".73" stop-color="#d9d2d7"/><stop offset="1" stop-color="#f0ecef"/></linearGradient>
            <linearGradient id="m" x2="1" y2="1"><stop stop-color="#f3f6f8"/><stop offset=".45" stop-color="#a9b4be"/><stop offset=".6" stop-color="#dfe5ea"/><stop offset="1" stop-color="#7a8691"/></linearGradient>
            <linearGradient id="a" x2="1" y2="1"><stop stop-color="{hex}" stop-opacity=".82"/><stop offset="1" stop-color="{hex}"/></linearGradient>
            <radialGradient id="s"><stop stop-color="#2b1f29" stop-opacity=".42"/><stop offset="1" stop-color="#2b1f29" stop-opacity="0"/></radialGradient></defs>
            <rect width="640" height="480" fill="url(#b)"/><ellipse cx="320" cy="402" rx="230" ry="26" fill="url(#s)"/><g transform="translate(320 236)">{pic}</g></svg>
            """;
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    }

    private static MediaAsset CreateSeedSvgMedia(string resourceType, string folder, string fileName, string desc, string hex, string title, string subtitle)
    {
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="480" height="300" viewBox="0 0 480 300">
              <defs>
                <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
                  <stop offset="0%" stop-color="{hex}"/>
                  <stop offset="100%" stop-color="#0f172a"/>
                </linearGradient>
              </defs>
              <rect width="480" height="300" rx="18" fill="url(#g)"/>
              <rect x="24" y="24" width="432" height="252" rx="12" fill="none" stroke="rgba(255,255,255,0.22)" stroke-width="1.5"/>
              <text x="44" y="72" font-family="sans-serif" font-size="13" font-weight="700" fill="#a7f3d0">PRODUCTCENTER PIM PRO · ASSET</text>
              <text x="44" y="150" font-family="sans-serif" font-size="28" font-weight="800" fill="#ffffff">{System.Net.WebUtility.HtmlEncode(title)}</text>
              <text x="44" y="186" font-family="monospace" font-size="16" fill="#e2e8f0">{System.Net.WebUtility.HtmlEncode(subtitle)}</text>
              <text x="44" y="248" font-family="monospace" font-size="12" fill="#94a3b8">{System.Net.WebUtility.HtmlEncode(fileName)}</text>
            </svg>
            """;
        var bytes = Encoding.UTF8.GetBytes(svg);
        return new MediaAsset
        {
            ResourceType = resourceType,
            FolderPath = folder,
            FileName = fileName,
            Extension = "svg",
            ContentType = "image/svg+xml",
            SizeBytes = bytes.LongLength,
            IsFolder = false,
            DataBase64 = Convert.ToBase64String(bytes),
            Description = desc,
            CreateBy = "system"
        };
    }

    private static MediaAsset CreateSeedTextMedia(string resourceType, string folder, string fileName, string contentType, string ext, string desc, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        return new MediaAsset
        {
            ResourceType = resourceType,
            FolderPath = folder,
            FileName = fileName,
            Extension = ext,
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            IsFolder = false,
            DataBase64 = Convert.ToBase64String(bytes),
            Description = desc,
            CreateBy = "system"
        };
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
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstGovIdTypes_OrgId_GovIdType" ON "MstGovIdTypes" ("OrgId", "GovIdType")""",
            """
            CREATE TABLE IF NOT EXISTS "MediaAssets" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MediaAssets" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ResourceType" TEXT NOT NULL DEFAULT 'Images',
                "FolderPath" TEXT NOT NULL DEFAULT '/',
                "FileName" TEXT NOT NULL DEFAULT '',
                "Extension" TEXT NOT NULL DEFAULT '',
                "ContentType" TEXT NOT NULL DEFAULT 'application/octet-stream',
                "SizeBytes" INTEGER NOT NULL DEFAULT 0,
                "IsFolder" INTEGER NOT NULL DEFAULT 0,
                "UrlPath" TEXT NOT NULL DEFAULT '',
                "ThumbUrl" TEXT NULL,
                "DataBase64" TEXT NULL,
                "Description" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "CreateBy" TEXT NULL,
                "CreatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "UpdatedAt" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MediaAssets_OrgId_ResourceType_FolderPath_FileName_IsFolder" ON "MediaAssets" ("OrgId", "ResourceType", "FolderPath", "FileName", "IsFolder")""",
            """
            CREATE TABLE IF NOT EXISTS "OrderPoDtls" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_OrderPoDtls" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "OrderPoId" INTEGER NOT NULL,
                "OrderPoNo" TEXT NOT NULL DEFAULT '',
                "LineNo" INTEGER NOT NULL DEFAULT 1,
                "ProductCode" TEXT NOT NULL DEFAULT '',
                "ProductName" TEXT NOT NULL DEFAULT '',
                "UnitCode" TEXT NOT NULL DEFAULT 'cái',
                "Qty" TEXT NOT NULL DEFAULT '1',
                "UnitPrice" TEXT NOT NULL DEFAULT '0',
                "DiscountAmount" TEXT NOT NULL DEFAULT '0',
                "VatRate" TEXT NOT NULL DEFAULT '10',
                "VatAmount" TEXT NOT NULL DEFAULT '0',
                "LineSubtotal" TEXT NOT NULL DEFAULT '0',
                "LineTotal" TEXT NOT NULL DEFAULT '0',
                "Remark" TEXT NULL,
                CONSTRAINT "FK_OrderPoDtls_OrderPos_OrderPoId" FOREIGN KEY ("OrderPoId") REFERENCES "OrderPos" ("Id") ON DELETE CASCADE
            )
            """,
            """
            CREATE TABLE IF NOT EXISTS "SpecPrices" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_SpecPrices" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "SpecCode" TEXT NOT NULL DEFAULT '',
                "SpecName" TEXT NULL,
                "UnitCode" TEXT NOT NULL DEFAULT 'cái',
                "AreaCode" TEXT NULL DEFAULT 'ALL',
                "CustomerGrpCode" TEXT NULL DEFAULT 'ALL',
                "BuyPrice" TEXT NOT NULL DEFAULT '0',
                "SellPrice" TEXT NOT NULL DEFAULT '0',
                "CurrencyCode" TEXT NOT NULL DEFAULT 'VND',
                "DiscountVnd" TEXT NOT NULL DEFAULT '0',
                "VatRateCode" TEXT NULL DEFAULT 'VAT10',
                "EffectDTimeStart" TEXT NULL,
                "EffectDTimeEnd" TEXT NULL,
                "Remark" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE INDEX IF NOT EXISTS "IX_SpecPrices_OrgId_SpecCode_UnitCode_AreaCode_CustomerGrpCode" ON "SpecPrices" ("OrgId", "SpecCode", "UnitCode", "AreaCode", "CustomerGrpCode")""",
            """
            CREATE TABLE IF NOT EXISTS "ProductCustomFields" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ProductCustomFields" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProductCustomFieldCode" TEXT NOT NULL DEFAULT '',
                "ProductCustomFieldName" TEXT NOT NULL DEFAULT '',
                "DbPhysicalType" TEXT NOT NULL DEFAULT 'NVARCHAR(250)',
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "LogLUDTimeUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                "LogLUBy" TEXT NULL
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductCustomFields_OrgId_ProductCustomFieldCode" ON "ProductCustomFields" ("OrgId", "ProductCustomFieldCode")""",
            """
            CREATE TABLE IF NOT EXISTS "ProductVariants" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ProductVariants" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProductId" INTEGER NOT NULL,
                "SkuCode" TEXT NOT NULL DEFAULT '',
                "Color" TEXT NOT NULL DEFAULT '',
                "Size" TEXT NOT NULL DEFAULT '',
                "SpecLabel" TEXT NULL,
                "CostPrice" TEXT NOT NULL DEFAULT '0',
                "SalePrice" TEXT NOT NULL DEFAULT '0',
                "StockQty" INTEGER NOT NULL DEFAULT 0,
                "Barcode" TEXT NULL,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "CreatedAtUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
                CONSTRAINT "FK_ProductVariants_Products_ProductId" FOREIGN KEY ("ProductId") REFERENCES "Products" ("Id") ON DELETE CASCADE
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductVariants_OrgId_SkuCode" ON "ProductVariants" ("OrgId", "SkuCode")""",
            """
            CREATE TABLE IF NOT EXISTS "ChannelSyncLogs" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ChannelSyncLogs" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProductId" INTEGER NOT NULL,
                "ProductCode" TEXT NOT NULL DEFAULT '',
                "ChannelCode" TEXT NOT NULL DEFAULT '',
                "CompletenessScore" INTEGER NOT NULL DEFAULT 0,
                "ReadinessStatus" TEXT NOT NULL DEFAULT 'READY',
                "MissingFieldsJson" TEXT NULL,
                "PayloadPreviewJson" TEXT NULL,
                "SyncedBy" TEXT NULL,
                "SyncedAtUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE INDEX IF NOT EXISTS "IX_ChannelSyncLogs_OrgId_ChannelCode_ProductCode" ON "ChannelSyncLogs" ("OrgId", "ChannelCode", "ProductCode")"""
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
            ("LuBy", "TEXT NULL"),
            ("ApprovalStatus", "TEXT NOT NULL DEFAULT 'Draft'"),
            ("SubmittedBy", "TEXT NULL"),
            ("SubmittedAtUtc", "TEXT NULL"),
            ("ReviewedBy", "TEXT NULL"),
            ("ReviewedAtUtc", "TEXT NULL"),
            ("ApprovalNote", "TEXT NULL"),
            ("WeightGram", "TEXT NOT NULL DEFAULT '0'"),
            ("LengthCm", "TEXT NOT NULL DEFAULT '0'"),
            ("WidthCm", "TEXT NOT NULL DEFAULT '0'"),
            ("HeightCm", "TEXT NOT NULL DEFAULT '0'")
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
            ("LogLUBy", "TEXT NULL"),
            ("ScrapPct", "TEXT NOT NULL DEFAULT '0'")
        };
        foreach (var (col, def) in addBomCols)
        {
            if (!bomCols.Contains(col))
            {
                var alterSql = "ALTER TABLE \"BomLines\" ADD COLUMN \"" + col + "\" " + def;
                await db.Database.ExecuteSqlRawAsync(alterSql);
            }
        }

        var poCols = await GetSqliteColumnsAsync(db, "OrderPos");
        if (!poCols.Contains("TotalVatAmount"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"OrderPos\" ADD COLUMN \"TotalVatAmount\" TEXT NOT NULL DEFAULT '0'");
        }

        var spCols = await GetSqliteColumnsAsync(db, "SpecPrices");
        if (!spCols.Contains("AllowBelowCostOverride"))
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"SpecPrices\" ADD COLUMN \"AllowBelowCostOverride\" INTEGER NOT NULL DEFAULT 0");
        }

        var mediaCols = await GetSqliteColumnsAsync(db, "MediaAssets");
        var addMediaCols = new (string col, string def)[]
        {
            ("Tags", "TEXT NULL"),
            ("AssetCategory", "TEXT NOT NULL DEFAULT 'Gallery'"),
            ("WidthPx", "INTEGER NOT NULL DEFAULT 0"),
            ("HeightPx", "INTEGER NOT NULL DEFAULT 0"),
            ("Sha256Hash", "TEXT NULL"),
            ("ProductCode", "TEXT NULL")
        };
        foreach (var (col, def) in addMediaCols)
        {
            if (!mediaCols.Contains(col))
            {
                await using var cmd = db.Database.GetDbConnection().CreateCommand();
                if (cmd.Connection!.State != System.Data.ConnectionState.Open) await cmd.Connection.OpenAsync();
                cmd.CommandText = $"ALTER TABLE \"MediaAssets\" ADD COLUMN \"{col}\" {def}";
                await cmd.ExecuteNonQueryAsync();
            }
        }

        var sqliteTables = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS "MstChannels" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_MstChannels" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ChannelCode" TEXT NOT NULL DEFAULT '',
                "ChannelName" TEXT NOT NULL DEFAULT '',
                "ChannelType" TEXT NOT NULL DEFAULT 'Marketplace',
                "MinImagePx" INTEGER NOT NULL DEFAULT 800,
                "RequireDims" INTEGER NOT NULL DEFAULT 1,
                "RequireVat" INTEGER NOT NULL DEFAULT 1,
                "MinCompleteness" INTEGER NOT NULL DEFAULT 75,
                "AutoSyncOnPublish" INTEGER NOT NULL DEFAULT 1,
                "FlagActive" TEXT NOT NULL DEFAULT '1',
                "UpdatedAtUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_MstChannels_OrgId_ChannelCode" ON "MstChannels" ("OrgId", "ChannelCode")""",
            """
            CREATE TABLE IF NOT EXISTS "ProductVersions" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_ProductVersions" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "ProductId" INTEGER NOT NULL,
                "ProductCode" TEXT NOT NULL DEFAULT '',
                "VersionNo" INTEGER NOT NULL DEFAULT 1,
                "ApprovalStatus" TEXT NOT NULL DEFAULT 'Published',
                "SnapshotJson" TEXT NOT NULL DEFAULT '{}',
                "ChangeSummary" TEXT NULL,
                "CreatedBy" TEXT NULL,
                "CreatedAtUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ProductVersions_OrgId_ProductId_VersionNo" ON "ProductVersions" ("OrgId", "ProductId", "VersionNo")""",
            """
            CREATE TABLE IF NOT EXISTS "EntityAuditLogs" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_EntityAuditLogs" PRIMARY KEY AUTOINCREMENT,
                "OrgId" TEXT NOT NULL,
                "EntityType" TEXT NOT NULL DEFAULT '',
                "EntityId" TEXT NOT NULL DEFAULT '',
                "EntityCode" TEXT NOT NULL DEFAULT '',
                "EntityName" TEXT NOT NULL DEFAULT '',
                "Action" TEXT NOT NULL DEFAULT 'Update',
                "ActionLabel" TEXT NOT NULL DEFAULT '',
                "Actor" TEXT NOT NULL DEFAULT 'system',
                "ActorRole" TEXT NOT NULL DEFAULT '',
                "Summary" TEXT NOT NULL DEFAULT '',
                "BeforeJson" TEXT NOT NULL DEFAULT '{}',
                "AfterJson" TEXT NOT NULL DEFAULT '{}',
                "DiffJson" TEXT NOT NULL DEFAULT '[]',
                "ChangedFieldCount" INTEGER NOT NULL DEFAULT 0,
                "CorrelationId" TEXT NULL,
                "CreatedAtUtc" TEXT NOT NULL DEFAULT '2026-01-01 00:00:00'
            )
            """,
            """CREATE INDEX IF NOT EXISTS "IX_EntityAuditLogs_OrgId_EntityType_EntityId" ON "EntityAuditLogs" ("OrgId", "EntityType", "EntityId")""",
            """CREATE INDEX IF NOT EXISTS "IX_EntityAuditLogs_OrgId_CreatedAtUtc" ON "EntityAuditLogs" ("OrgId", "CreatedAtUtc")"""
        };
        var sConn = db.Database.GetDbConnection();
        if (sConn.State != System.Data.ConnectionState.Open) await sConn.OpenAsync();
        foreach (var tSql in sqliteTables)
        {
            await using var cmd = sConn.CreateCommand();
            cmd.CommandText = tSql;
            await cmd.ExecuteNonQueryAsync();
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
        var tables = new[] { "Groups", "Products", "Attributes", "BomLines", "ProductUnits", "Customers", "MstAreas", "CustomerGroups", "CustomerSources", "CustomerDynamicFields", "OrderPos", "OrderPoDtls", "SpecPrices", "ProductCustomFields", "MstProvinces", "MstDistricts", "MstWards", "MstGovIdTypes", "MediaAssets", "ProductVariants", "ChannelSyncLogs" };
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
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstGovIdTypes_OrgId_GovIdType\" ON minipim.\"MstGovIdTypes\" (\"OrgId\", \"GovIdType\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"MediaAssets\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ResourceType\" text NOT NULL DEFAULT 'Images', \"FolderPath\" text NOT NULL DEFAULT '/', \"FileName\" text NOT NULL DEFAULT '', \"Extension\" text NOT NULL DEFAULT '', \"ContentType\" text NOT NULL DEFAULT 'application/octet-stream', \"SizeBytes\" bigint NOT NULL DEFAULT 0, \"IsFolder\" boolean NOT NULL DEFAULT false, \"UrlPath\" text NOT NULL DEFAULT '', \"ThumbUrl\" text NULL, \"DataBase64\" text NULL, \"Description\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"CreateBy\" text NULL, \"CreatedAt\" timestamp NOT NULL DEFAULT now(), \"UpdatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MediaAssets_OrgId_ResourceType_FolderPath_FileName_IsFolder\" ON minipim.\"MediaAssets\" (\"OrgId\", \"ResourceType\", \"FolderPath\", \"FileName\", \"IsFolder\")",
            "ALTER TABLE minipim.\"OrderPos\" ADD COLUMN IF NOT EXISTS \"TotalVatAmount\" numeric(18,2) NOT NULL DEFAULT 0",
            "CREATE TABLE IF NOT EXISTS minipim.\"OrderPoDtls\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"OrderPoId\" int NOT NULL REFERENCES minipim.\"OrderPos\"(\"Id\") ON DELETE CASCADE, \"OrderPoNo\" text NOT NULL DEFAULT '', \"LineNo\" int NOT NULL DEFAULT 1, \"ProductCode\" text NOT NULL DEFAULT '', \"ProductName\" text NOT NULL DEFAULT '', \"UnitCode\" text NOT NULL DEFAULT 'cái', \"Qty\" numeric(18,3) NOT NULL DEFAULT 1, \"UnitPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"DiscountAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"VatRate\" numeric(5,2) NOT NULL DEFAULT 10, \"VatAmount\" numeric(18,2) NOT NULL DEFAULT 0, \"LineSubtotal\" numeric(18,2) NOT NULL DEFAULT 0, \"LineTotal\" numeric(18,2) NOT NULL DEFAULT 0, \"Remark\" text NULL)",
            "CREATE TABLE IF NOT EXISTS minipim.\"SpecPrices\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"SpecCode\" text NOT NULL DEFAULT '', \"SpecName\" text NULL, \"UnitCode\" text NOT NULL DEFAULT 'cái', \"AreaCode\" text NULL DEFAULT 'ALL', \"CustomerGrpCode\" text NULL DEFAULT 'ALL', \"BuyPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"SellPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"CurrencyCode\" text NOT NULL DEFAULT 'VND', \"DiscountVnd\" numeric(18,2) NOT NULL DEFAULT 0, \"VatRateCode\" text NULL DEFAULT 'VAT10', \"EffectDTimeStart\" text NULL, \"EffectDTimeEnd\" text NULL, \"Remark\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE TABLE IF NOT EXISTS minipim.\"ProductCustomFields\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ProductCustomFieldCode\" text NOT NULL DEFAULT '', \"ProductCustomFieldName\" text NOT NULL DEFAULT '', \"DbPhysicalType\" text NOT NULL DEFAULT 'NVARCHAR(250)', \"FlagActive\" text NOT NULL DEFAULT '1', \"LogLUDTimeUtc\" timestamp NOT NULL DEFAULT now(), \"LogLUBy\" text NULL)",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ProductCustomFields_OrgId_ProductCustomFieldCode\" ON minipim.\"ProductCustomFields\" (\"OrgId\", \"ProductCustomFieldCode\")",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ApprovalStatus\" text NOT NULL DEFAULT 'Draft'",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"SubmittedBy\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"SubmittedAtUtc\" timestamp NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ReviewedBy\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ReviewedAtUtc\" timestamp NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"ApprovalNote\" text NULL",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"WeightGram\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"LengthCm\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"WidthCm\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"Products\" ADD COLUMN IF NOT EXISTS \"HeightCm\" numeric(18,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"BomLines\" ADD COLUMN IF NOT EXISTS \"ScrapPct\" numeric(5,2) NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"SpecPrices\" ADD COLUMN IF NOT EXISTS \"AllowBelowCostOverride\" boolean NOT NULL DEFAULT false",
            "CREATE TABLE IF NOT EXISTS minipim.\"ProductVariants\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ProductId\" int NOT NULL REFERENCES minipim.\"Products\"(\"Id\") ON DELETE CASCADE, \"SkuCode\" text NOT NULL DEFAULT '', \"Color\" text NOT NULL DEFAULT '', \"Size\" text NOT NULL DEFAULT '', \"SpecLabel\" text NULL, \"CostPrice\" numeric(18,2) NOT NULL DEFAULT 0, \"SalePrice\" numeric(18,2) NOT NULL DEFAULT 0, \"StockQty\" int NOT NULL DEFAULT 0, \"Barcode\" text NULL, \"FlagActive\" text NOT NULL DEFAULT '1', \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ProductVariants_OrgId_SkuCode\" ON minipim.\"ProductVariants\" (\"OrgId\", \"SkuCode\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"ChannelSyncLogs\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL, \"ProductId\" int NOT NULL, \"ProductCode\" text NOT NULL DEFAULT '', \"ChannelCode\" text NOT NULL DEFAULT '', \"CompletenessScore\" int NOT NULL DEFAULT 0, \"ReadinessStatus\" text NOT NULL DEFAULT 'READY', \"MissingFieldsJson\" text NULL, \"PayloadPreviewJson\" text NULL, \"SyncedBy\" text NULL, \"SyncedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"Tags\" text NULL",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"AssetCategory\" text NOT NULL DEFAULT 'Gallery'",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"WidthPx\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"HeightPx\" integer NOT NULL DEFAULT 0",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"Sha256Hash\" text NULL",
            "ALTER TABLE minipim.\"MediaAssets\" ADD COLUMN IF NOT EXISTS \"ProductCode\" text NULL",
            $"CREATE TABLE IF NOT EXISTS minipim.\"MstChannels\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ChannelCode\" text NOT NULL DEFAULT '', \"ChannelName\" text NOT NULL DEFAULT '', \"ChannelType\" text NOT NULL DEFAULT 'Marketplace', \"MinImagePx\" integer NOT NULL DEFAULT 800, \"RequireDims\" boolean NOT NULL DEFAULT true, \"RequireVat\" boolean NOT NULL DEFAULT true, \"MinCompleteness\" integer NOT NULL DEFAULT 75, \"AutoSyncOnPublish\" boolean NOT NULL DEFAULT true, \"FlagActive\" text NOT NULL DEFAULT '1', \"UpdatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MstChannels_OrgId_ChannelCode\" ON minipim.\"MstChannels\" (\"OrgId\", \"ChannelCode\")",
            $"CREATE TABLE IF NOT EXISTS minipim.\"ProductVersions\" (\"Id\" serial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '{def}', \"ProductId\" integer NOT NULL, \"ProductCode\" text NOT NULL DEFAULT '', \"VersionNo\" integer NOT NULL DEFAULT 1, \"ApprovalStatus\" text NOT NULL DEFAULT 'Published', \"SnapshotJson\" text NOT NULL DEFAULT '{{}}', \"ChangeSummary\" text NULL, \"CreatedBy\" text NULL, \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ProductVersions_OrgId_ProductId_VersionNo\" ON minipim.\"ProductVersions\" (\"OrgId\", \"ProductId\", \"VersionNo\")",
            "CREATE TABLE IF NOT EXISTS minipim.\"EntityAuditLogs\" (\"Id\" bigserial PRIMARY KEY, \"OrgId\" uuid NOT NULL DEFAULT '77777777-7777-7777-7777-777777777777', \"EntityType\" text NOT NULL DEFAULT '', \"EntityId\" text NOT NULL DEFAULT '', \"EntityCode\" text NOT NULL DEFAULT '', \"EntityName\" text NOT NULL DEFAULT '', \"Action\" text NOT NULL DEFAULT 'Update', \"ActionLabel\" text NOT NULL DEFAULT '', \"Actor\" text NOT NULL DEFAULT 'system', \"ActorRole\" text NOT NULL DEFAULT '', \"Summary\" text NOT NULL DEFAULT '', \"BeforeJson\" text NOT NULL DEFAULT '{}', \"AfterJson\" text NOT NULL DEFAULT '{}', \"DiffJson\" text NOT NULL DEFAULT '[]', \"ChangedFieldCount\" integer NOT NULL DEFAULT 0, \"CorrelationId\" text NULL, \"CreatedAtUtc\" timestamp NOT NULL DEFAULT now())",
            "CREATE INDEX IF NOT EXISTS \"IX_EntityAuditLogs_OrgId_EntityType_EntityId\" ON minipim.\"EntityAuditLogs\" (\"OrgId\", \"EntityType\", \"EntityId\")",
            "CREATE INDEX IF NOT EXISTS \"IX_EntityAuditLogs_OrgId_CreatedAtUtc\" ON minipim.\"EntityAuditLogs\" (\"OrgId\", \"CreatedAtUtc\")"
        };
        foreach (var t in tables) sql.Add($"ALTER TABLE minipim.\"{t}\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'");
        var conn = db.Database.GetDbConnection();
        var wasOpen = conn.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await conn.OpenAsync();
        try
        {
            foreach (var s in sql)
            {
                try
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = s;
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[MiniPIM] Seeder DDL statement skipped ({ex.GetType().Name})");
                }
            }
        }
        finally
        {
            if (!wasOpen) await conn.CloseAsync();
        }
    }
}
