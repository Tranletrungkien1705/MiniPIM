namespace MiniPIM.Models;

/// <summary>Bản ghi nhật ký kiểm toán bất biến ở cấp thực thể &amp; cấp trường (BeforeJson / AfterJson / DiffJson).</summary>
public class EntityAuditLog : IOrgOwned
{
    public long Id { get; set; }
    public Guid OrgId { get; set; }
    public string EntityType { get; set; } = "";        // Product | BomLine | SpecPrice | ProductUnit | ProductVariant
    public string EntityId { get; set; } = "";          // ID thực thể (hoặc ProductId với BOM)
    public string EntityCode { get; set; } = "";        // Mã SKU / SpecCode
    public string EntityName { get; set; } = "";        // Tên hiển thị
    public string Action { get; set; } = "Update";      // Create | Update | Delete | BomUpdate | Workflow | Rollback
    public string ActionLabel { get; set; } = "Cập nhật";
    public string Actor { get; set; } = "system";
    public string ActorRole { get; set; } = "";
    public string Summary { get; set; } = "";
    public string BeforeJson { get; set; } = "{}";
    public string AfterJson { get; set; } = "{}";
    public string DiffJson { get; set; } = "[]";
    public int ChangedFieldCount { get; set; }
    public string? CorrelationId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Chênh lệch từng trường dữ liệu (OldValue -&gt; NewValue).</summary>
public class FieldChange
{
    public string Field { get; set; } = "";
    public string Label { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string ChangeType { get; set; } = "changed"; // changed | added | removed | unchanged
}

/// <summary>Mục nhật ký kiểm toán trả về qua API tìm kiếm pháp chứng (forensic search).</summary>
public class EntityAuditEntry
{
    public long Id { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string EntityCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActionLabel { get; set; } = "";
    public string Actor { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public string Summary { get; set; } = "";
    public int ChangedFieldCount { get; set; }
    public string BeforeJson { get; set; } = "{}";
    public string AfterJson { get; set; } = "{}";
    public Dictionary<string, object?> Before { get; set; } = new();
    public Dictionary<string, object?> After { get; set; } = new();
    public List<FieldChange> Changes { get; set; } = [];
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Chi tiết chênh lệch cấp trường của một bản ghi nhật ký kiểm toán.</summary>
public class AuditDiff
{
    public long EntryId { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string EntityCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActionLabel { get; set; } = "";
    public string Actor { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public string Summary { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public string BeforeJson { get; set; } = "{}";
    public string AfterJson { get; set; } = "{}";
    public Dictionary<string, object?> Before { get; set; } = new();
    public Dictionary<string, object?> After { get; set; } = new();
    public List<FieldChange> Changes { get; set; } = [];
    public int ChangedCount { get; set; }
    public int TotalFieldCount { get; set; }
}

/// <summary>Kết quả mô phỏng khôi phục dữ liệu (Dry-Run Rollback Field Diff Preview).</summary>
public class RestorePreviewResult
{
    public long EntryId { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string EntityCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public bool CanRestore { get; set; }
    public bool IsNoOp { get; set; }
    public bool DryRun { get; set; } = true;
    public string? BlockedReason { get; set; }
    public string Summary { get; set; } = "";
    public string? Warning { get; set; }
    public string BeforeJson { get; set; } = "{}";
    public string AfterJson { get; set; } = "{}";
    public Dictionary<string, object?> CurrentValues { get; set; } = new();
    public Dictionary<string, object?> RestoredValues { get; set; } = new();
    public List<FieldChange> Changes { get; set; } = [];
    public int ChangedCount { get; set; }
}

public sealed record AuditSearchQuery(
    string? EntityType = null,
    string? EntityId = null,
    string? Actor = null,
    string? From = null,
    string? To = null,
    string? Action = null,
    string? Q = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AuditPagedResult(
    List<EntityAuditEntry> Items,
    int Total,
    int Page,
    int PageSize,
    int TotalPages,
    List<string> EntityTypes,
    object Summary);
