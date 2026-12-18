// ============================================================================
// GoodsInspection.cs — Thực thể KiemDinhHang lưu từng phiên bản kiểm định bưu gửi
// (khối lượng thực tế, số kiện, bao bì, tình trạng, phí chính thức và căn cứ tính phí JSON).
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SDMS.Models;

[Table("KiemDinhHang")]
public class GoodsInspection
{
    [Key, StringLength(20)] public string MaKiemDinh { get; set; } = string.Empty;
    [StringLength(20)] public string MaDonHang { get; set; } = string.Empty;
    [ForeignKey(nameof(MaDonHang))] public DonHang? DonHang { get; set; }
    [StringLength(20)] public string MaNhanVien { get; set; } = string.Empty;
    [ForeignKey(nameof(MaNhanVien))] public NhanVien? NhanVien { get; set; }
    [StringLength(20)] public string MaKhoHang { get; set; } = string.Empty;
    [ForeignKey(nameof(MaKhoHang))] public KhoHang? KhoHang { get; set; }
    [StringLength(20)] public string MaPhanLoaiHang { get; set; } = string.Empty;
    public int SoKien { get; set; }
    [Column(TypeName = "decimal(10, 2)")] public decimal KhoiLuong { get; set; }
    [StringLength(30)] public string KetQua { get; set; } = string.Empty;
    [StringLength(100)] public string BaoBi { get; set; } = string.Empty;
    [StringLength(100)] public string TinhTrang { get; set; } = string.Empty;
    [StringLength(500)] public string GhiChu { get; set; } = string.Empty;
    [StringLength(500)] public string LuuYXuLy { get; set; } = string.Empty;
    public bool DaGiuHang { get; set; }
    public int PhienBan { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
    [Column(TypeName = "decimal(18, 2)")] public decimal? PhiChinhThuc { get; set; }
    [StringLength(2000)] public string? CanCuTinhPhi { get; set; }
}
