using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using MiniPIM.Models;
using MiniPIM.Services;

namespace MiniPIM.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ITenantContext tenant,
        IHttpContextAccessor? httpContextAccessor = null) : base(options)
    {
        _orgId = tenant.OrgId;
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid CurrentOrgId => _orgId;
    public bool SuppressAuditCapture { get; set; }
    internal bool IsSavingAuditLogs { get; set; }

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<ProductGroup> Groups => Set<ProductGroup>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductAttribute> Attributes => Set<ProductAttribute>();
    public DbSet<BomLine> BomLines => Set<BomLine>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<MstArea> MstAreas => Set<MstArea>();
    public DbSet<CustomerGroup> CustomerGroups => Set<CustomerGroup>();
    public DbSet<CustomerSource> CustomerSources => Set<CustomerSource>();
    public DbSet<CustomerDynamicField> CustomerDynamicFields => Set<CustomerDynamicField>();
    public DbSet<OrderPo> OrderPos => Set<OrderPo>();
    public DbSet<OrderPoDtl> OrderPoDtls => Set<OrderPoDtl>();
    public DbSet<SpecPrice> SpecPrices => Set<SpecPrice>();
    public DbSet<ProductCustomField> ProductCustomFields => Set<ProductCustomField>();
    public DbSet<MstProvince> MstProvinces => Set<MstProvince>();
    public DbSet<MstDistrict> MstDistricts => Set<MstDistrict>();
    public DbSet<MstWard> MstWards => Set<MstWard>();
    public DbSet<MstGovIdType> MstGovIdTypes => Set<MstGovIdType>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<MstChannel> MstChannels => Set<MstChannel>();
    public DbSet<ProductVersion> ProductVersions => Set<ProductVersion>();
    public DbSet<ChannelSyncLog> ChannelSyncLogs => Set<ChannelSyncLog>();
    public DbSet<EntityAuditLog> EntityAuditLogs => Set<EntityAuditLog>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddInterceptors(AuditSaveChangesInterceptor.Instance);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("minipim");
        b.Entity<Org>().HasIndex(x => x.ApiKey).IsUnique();
        b.Entity<ProductGroup>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Product>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.CostPrice).HasPrecision(18, 2);
            e.Property(x => x.SalePrice).HasPrecision(18, 2);
            e.Property(x => x.ValConvert).HasPrecision(18, 4);
            e.Property(x => x.QtyMinSt).HasPrecision(18, 3);
            e.Property(x => x.QtyEffSt).HasPrecision(18, 3);
            e.Property(x => x.QtyMaxSt).HasPrecision(18, 3);
            e.Property(x => x.WeightGram).HasPrecision(18, 2);
            e.Property(x => x.LengthCm).HasPrecision(18, 2);
            e.Property(x => x.WidthCm).HasPrecision(18, 2);
            e.Property(x => x.HeightCm).HasPrecision(18, 2);
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductUnit>(e =>
        {
            e.Property(x => x.ValConvert).HasPrecision(18, 4);
            e.Property(x => x.UpBuy).HasPrecision(18, 2);
            e.Property(x => x.UpSell).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany(x => x.Units).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductAttribute>(e =>
        {
            e.HasOne(x => x.Product).WithMany(x => x.Attributes).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<BomLine>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.ScrapPct).HasPrecision(5, 2);
            e.Property(x => x.UpBuy).HasPrecision(18, 2);
            e.Property(x => x.UpSell).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany(x => x.Bom).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CustomerCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstArea>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.AreaCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CustomerGroup>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CustomerGrpCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CustomerSource>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CustomerSourceCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CustomerDynamicField>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<OrderPo>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.OrderPoNo }).IsUnique();
            e.Property(x => x.TotalValOrdActual).HasPrecision(18, 2);
            e.Property(x => x.TotalValDiscountActual).HasPrecision(18, 2);
            e.Property(x => x.TotalVatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalPriceAfterDiscount).HasPrecision(18, 2);
            e.Property(x => x.TotalValPaid).HasPrecision(18, 2);
            e.Property(x => x.TotalValRemain).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<OrderPoDtl>(e =>
        {
            e.Property(x => x.Qty).HasPrecision(18, 3);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(5, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.LineSubtotal).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasOne(x => x.OrderPo).WithMany(x => x.Items).HasForeignKey(x => x.OrderPoId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<SpecPrice>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.SpecCode, x.UnitCode, x.AreaCode, x.CustomerGrpCode });
            e.Property(x => x.BuyPrice).HasPrecision(18, 2);
            e.Property(x => x.SellPrice).HasPrecision(18, 2);
            e.Property(x => x.DiscountVnd).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductCustomField>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ProductCustomFieldCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstProvince>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ProvinceCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstDistrict>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.DistrictCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstWard>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.WardCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstGovIdType>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.GovIdType }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MediaAsset>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ResourceType, x.FolderPath, x.FileName, x.IsFolder }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductVariant>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.SkuCode }).IsUnique();
            e.Property(x => x.CostPrice).HasPrecision(18, 2);
            e.Property(x => x.SalePrice).HasPrecision(18, 2);
            e.HasOne(x => x.Product).WithMany(x => x.Variants).HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ChannelSyncLog>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ChannelCode, x.ProductCode });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<MstChannel>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ChannelCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ProductVersion>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ProductId, x.VersionNo }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<EntityAuditLog>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.EntityType, x.EntityId });
            e.HasIndex(x => new { x.OrgId, x.CreatedAtUtc });
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
    }

    public (string Actor, string ActorRole) ResolveAuditActor()
    {
        var http = _httpContextAccessor?.HttpContext;
        if (http == null) return ("system", "System");
        var actor = PimActorAuth.ResolveActor(http);
        if (actor.UserId != "guest")
        {
            var name = !string.IsNullOrWhiteSpace(actor.Email)
                ? actor.Email!
                : (actor.FullName ?? actor.UserId ?? "user");
            var role = actor.Roles.Count > 0 ? string.Join(", ", actor.Roles) : "User";
            return (name, role);
        }
        var identityName = http.User?.Identity?.Name;
        return !string.IsNullOrWhiteSpace(identityName)
            ? (identityName, "User")
            : ("system", "System");
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }
    /// <summary>Tổ chức luôn lấy từ phiên: không nhận mã tổ chức trong thân yêu cầu khi thêm, không cho đổi tổ chức khi sửa.</summary>
    private void StampOrg()
    {
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added) e.Entity.OrgId = _orgId;
            else if (e.State == EntityState.Modified && e.Property(x => x.OrgId) is { IsModified: true } org)
            {
                org.CurrentValue = org.OriginalValue;
                org.IsModified = false;
            }
    }
}
