// ============================================================================
// RoleMigrationArchive.cs — Thực thể LuuTruChuyenDoiVaiTro lưu vết chuyển đổi vai trò cũ.
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SDMS.Models;

[Table("LuuTruChuyenDoiVaiTro")]
public class RoleMigrationArchive
{
    [Key]
    public long Id { get; set; }
    [Required, StringLength(30)]
    public string LoaiDuLieu { get; set; } = string.Empty;
    [Required, StringLength(1000)]
    public string KhoaDuLieu { get; set; } = string.Empty;
    [Required]
    public string DuLieuJson { get; set; } = string.Empty;
    public DateTime ThoiGian { get; set; }
}
