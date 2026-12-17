using Microsoft.EntityFrameworkCore;
using MiniPIM.Data;
using MiniPIM.Models;

namespace MiniPIM.Services;

public record PimDash(int Products, int Active, int Groups, int WithBom, List<(string Group, int Count)> ByGroup);

public interface IProductService
{
    Task<List<Product>> ProductsAsync(string? q, int? groupId);
    Task<Product?> GetAsync(int id);
    Task<Product?> GetByCodeAsync(string code);
    Task<List<ProductGroup>> GroupsAsync();
    Task<int> SaveProductAsync(Product p, List<ProductAttribute> attrs, List<BomLine> bom, List<ProductUnit>? units = null);
    Task<int> CreateGroupAsync(ProductGroup g);
    Task<PimDash> DashboardAsync();
}

public class ProductService(AppDbContext db) : IProductService
{
    public async Task<List<Product>> ProductsAsync(string? q, int? groupId)
    {
        var query = db.Products.Include(p => p.Group).Include(p => p.Units).AsQueryable();
        if (groupId.HasValue) query = query.Where(p => p.GroupId == groupId.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pat = $"%{q.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, pat) ||
                EF.Functions.Like(p.Code, pat) ||
                (p.ProductCodeUser != null && EF.Functions.Like(p.ProductCodeUser, pat)) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, pat)));
        }
        return await query.OrderBy(p => p.Code).AsNoTracking().ToListAsync();
    }

    public Task<Product?> GetAsync(int id) =>
        db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Units)
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == id);

    public Task<Product?> GetByCodeAsync(string code) =>
        db.Products
            .Include(p => p.Group)
            .Include(p => p.Attributes)
            .Include(p => p.Bom)
            .Include(p => p.Units)
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Code == code);

    public Task<List<ProductGroup>> GroupsAsync() => db.Groups.AsNoTracking().OrderBy(g => g.Name).ToListAsync();

    public async Task<int> SaveProductAsync(Product p, List<ProductAttribute> attrs, List<BomLine> bom, List<ProductUnit>? units = null)
    {
        Product target;
        if (p.Id > 0)
        {
            target = await db.Products
                .Include(x => x.Attributes)
                .Include(x => x.Bom)
                .Include(x => x.Units)
                .FirstAsync(x => x.Id == p.Id);

            target.Name = p.Name;
            if (!string.IsNullOrWhiteSpace(p.Code)) target.Code = p.Code.Trim();
            target.ProductCodeUser = string.IsNullOrWhiteSpace(p.ProductCodeUser) ? target.Code : p.ProductCodeUser.Trim();
            if (!string.IsNullOrWhiteSpace(p.ProductType)) target.ProductType = p.ProductType.Trim();
            if (!string.IsNullOrWhiteSpace(p.ProductLevelSys)) target.ProductLevelSys = p.ProductLevelSys.Trim();
            target.ProductCodeBase = string.IsNullOrWhiteSpace(p.ProductCodeBase) ? target.Code : p.ProductCodeBase.Trim();
            target.ProductCodeRoot = string.IsNullOrWhiteSpace(p.ProductCodeRoot) ? target.Code : p.ProductCodeRoot.Trim();
            target.ProductCodeNetwork = p.ProductCodeNetwork;
            target.ProductDelType = p.ProductDelType;
            target.ProductNameEn = p.ProductNameEn;
            target.GroupId = p.GroupId;
            target.BrandCode = p.BrandCode;
            target.BrandName = p.BrandName;
            target.Uom = string.IsNullOrWhiteSpace(p.Uom) ? "cái" : p.Uom.Trim();
            target.ValConvert = p.ValConvert <= 0 ? 1 : p.ValConvert;
            target.Barcode = p.Barcode;
            target.VatRateCode = p.VatRateCode;
            target.Gtin = p.Gtin;
            target.SsccType = p.SsccType;
            target.CostPrice = p.CostPrice;
            target.SalePrice = p.SalePrice;
            target.FlagSell = p.FlagSell == "0" ? "0" : "1";
            target.FlagBuy = p.FlagBuy == "0" ? "0" : "1";
            target.QtyMinSt = p.QtyMinSt;
            target.QtyEffSt = p.QtyEffSt;
            target.QtyMaxSt = p.QtyMaxSt;
            target.FlagSerial = p.FlagSerial == "1" ? "1" : "0";
            target.FlagLot = p.FlagLot == "1" ? "1" : "0";
            target.FlagFg = p.FlagFg == "1" ? "1" : "0";
            target.ProductStd = p.ProductStd;
            target.ProductExpiry = p.ProductExpiry;
            target.ProductQuyCach = p.ProductQuyCach;
            target.ProductMnfUrl = p.ProductMnfUrl;
            target.ProductIntro = p.ProductIntro;
            target.ProductUserGuide = p.ProductUserGuide;
            target.ProductDrawing = p.ProductDrawing;
            target.ProductOrigin = p.ProductOrigin;
            target.ImageUrl = p.ImageUrl;
            target.ProductImagePathList = p.ProductImagePathList;
            target.ProductFilePathList = p.ProductFilePathList;
            target.ListOfPrdDynamicFieldValue = p.ListOfPrdDynamicFieldValue ?? target.ListOfPrdDynamicFieldValue;
            target.Description = p.Description;
            target.Status = p.Status;
            if (!string.IsNullOrWhiteSpace(p.ApprovalStatus)) target.ApprovalStatus = p.ApprovalStatus;
            target.WeightGram = p.WeightGram;
            target.LengthCm = p.LengthCm;
            target.WidthCm = p.WidthCm;
            target.HeightCm = p.HeightCm;
            if (p.DTimeUsed.HasValue) target.DTimeUsed = p.DTimeUsed;
            target.CustomField1 = p.CustomField1 ?? target.CustomField1;
            target.CustomField2 = p.CustomField2 ?? target.CustomField2;
            target.CustomField3 = p.CustomField3 ?? target.CustomField3;
            target.CustomField4 = p.CustomField4 ?? target.CustomField4;
            target.CustomField5 = p.CustomField5 ?? target.CustomField5;
            if (!string.IsNullOrWhiteSpace(p.CodeGuid)) target.CodeGuid = p.CodeGuid;
            if (!string.IsNullOrWhiteSpace(p.LuBy)) target.LuBy = p.LuBy;
            target.UpdatedAt = DateTime.Now;

            db.Attributes.RemoveRange(target.Attributes);
            db.BomLines.RemoveRange(target.Bom);
            if (units != null) db.ProductUnits.RemoveRange(target.Units);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(p.Code))
                p.Code = !string.IsNullOrWhiteSpace(p.ProductCodeUser)
                    ? p.ProductCodeUser.Trim()
                    : $"SP{await db.Products.CountAsync() + 1:D4}";
            p.Code = p.Code.Trim();
            p.ProductCodeUser = string.IsNullOrWhiteSpace(p.ProductCodeUser) ? p.Code : p.ProductCodeUser.Trim();
            p.ProductCodeRoot = string.IsNullOrWhiteSpace(p.ProductCodeRoot) ? p.Code : p.ProductCodeRoot.Trim();
            p.ProductCodeBase = string.IsNullOrWhiteSpace(p.ProductCodeBase) ? p.Code : p.ProductCodeBase.Trim();
            if (string.IsNullOrWhiteSpace(p.ProductType)) p.ProductType = "PRODUCT";
            if (string.IsNullOrWhiteSpace(p.ProductLevelSys)) p.ProductLevelSys = "ROOTPRD";
            if (string.IsNullOrWhiteSpace(p.Uom)) p.Uom = "cái";
            if (p.ValConvert <= 0) p.ValConvert = 1;
            p.FlagSell = p.FlagSell == "0" ? "0" : "1";
            p.FlagBuy = p.FlagBuy == "0" ? "0" : "1";
            p.FlagSerial = p.FlagSerial == "1" ? "1" : "0";
            p.FlagLot = p.FlagLot == "1" ? "1" : "0";
            p.FlagFg = p.FlagFg == "1" ? "1" : "0";
            p.CodeGuid ??= Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(p.ApprovalStatus)) p.ApprovalStatus = "Draft";
            p.CreateDTimeUtc = DateTime.UtcNow;
            p.UpdatedAt = DateTime.Now;
            target = p;
            db.Products.Add(target);
        }
        target.Attributes = attrs.Where(a => !string.IsNullOrWhiteSpace(a.Name)).ToList();
        target.Bom = bom.Where(x => !string.IsNullOrWhiteSpace(x.ComponentName)).Select(x =>
        {
            x.ProductCodeParent ??= target.Code;
            x.ComponentCodeUser ??= x.ComponentCode;
            x.ScrapPct = Math.Max(0m, x.ScrapPct);
            x.FlagActive = string.IsNullOrWhiteSpace(x.FlagActive) ? "1" : x.FlagActive;
            x.LogLUDTimeUtc = DateTime.UtcNow;
            return x;
        }).ToList();
        if (units != null)
            target.Units = units.Where(u => !string.IsNullOrWhiteSpace(u.UnitCode)).ToList();
        await db.SaveChangesAsync();
        return target.Id;
    }

    public async Task<int> CreateGroupAsync(ProductGroup g)
    {
        if (string.IsNullOrWhiteSpace(g.Code)) g.Code = $"G{await db.Groups.CountAsync() + 1:D2}";
        db.Groups.Add(g);
        await db.SaveChangesAsync();
        return g.Id;
    }

    public async Task<PimDash> DashboardAsync()
    {
        var products = await db.Products.AsNoTracking().Include(p => p.Group).Include(p => p.Bom).ToListAsync();
        var byGroup = products.GroupBy(p => p.Group?.Name ?? "(chưa nhóm)").Select(gr => (gr.Key, gr.Count()))
            .OrderByDescending(x => x.Item2).Take(6).ToList();
        return new PimDash(products.Count, products.Count(p => p.Status == ProductStatus.Active),
            await db.Groups.CountAsync(), products.Count(p => p.Bom.Count > 0), byGroup);
    }
}
