// ============================================================================
// CodLedger.cs — Thực thể sổ chứng từ COD (ChungTuCOD) và bảng phân bổ (PhanBoCOD)
// phục vụ luồng nộp tiền, đối soát, điều chỉnh và chi trả COD có lưu vết bất biến.
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SDMS.Models;

// One immutable document can allocate money to several order accounts.
[Table("ChungTuCOD")]
public class CodDocument
{
    [Key, StringLength(20)] public string Id { get; set; } = string.Empty;
    public Guid RequestId { get; set; }
    [StringLength(64)] public string Fingerprint { get; set; } = string.Empty;
    [StringLength(20)] public string Kind { get; set; } = string.Empty;
    [StringLength(20)] public string Status { get; set; } = "Pending";
    [StringLength(20)] public string CreatedBy { get; set; } = string.Empty;
    [StringLength(20)] public string? ConfirmedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ConfirmedAt { get; set; }
    [StringLength(500)] public string Note { get; set; } = string.Empty;
    [StringLength(255)] public string? Responsible { get; set; }
    [StringLength(500)] public string? Plan { get; set; }
    [StringLength(255)] public string? Proof { get; set; }
    public bool AllowShiftClose { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = [];
    public ICollection<CodEntry> Entries { get; set; } = new List<CodEntry>();
}

[Table("PhanBoCOD")]
public class CodEntry
{
    public int Id { get; set; }
    [StringLength(20)] public string DocumentId { get; set; } = string.Empty;
    public CodDocument Document { get; set; } = null!;
    [StringLength(20)] public string PaymentId { get; set; } = string.Empty;
    public ThanhToan Payment { get; set; } = null!;
    [Column(TypeName = "decimal(18,2)")] public decimal Amount { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? Actual { get; set; }
    public int Revision { get; set; }
}

public class CodLineInput
{
    public string PaymentId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
