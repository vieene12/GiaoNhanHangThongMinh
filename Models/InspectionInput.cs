// ============================================================================
// InspectionInput.cs — Dữ liệu đầu vào form kiểm định và xác nhận phí tại kho.
// ============================================================================

using System.ComponentModel.DataAnnotations;

namespace SDMS.Models;

public class InspectionInput
{
    [Required, StringLength(20)] public string MaDonHang { get; set; } = string.Empty;
    [Required, StringLength(20)] public string MaKhoHang { get; set; } = string.Empty;
    [Required, StringLength(100)] public string ViTri { get; set; } = string.Empty;
    [Required, StringLength(20)] public string MaPhanLoaiHang { get; set; } = string.Empty;
    [Range(0, 100000)] public int SoKien { get; set; }
    [Range(typeof(decimal), "0", "100000")] public decimal KhoiLuong { get; set; }
    [Required, StringLength(30)] public string KetQua { get; set; } = string.Empty;
    [Required, StringLength(100)] public string BaoBi { get; set; } = string.Empty;
    [Required, StringLength(100)] public string TinhTrang { get; set; } = string.Empty;
    [StringLength(500)] public string? GhiChu { get; set; } = string.Empty;
    [StringLength(500)] public string? LuuYXuLy { get; set; } = string.Empty;
    public bool DaGiuHang { get; set; } = true;
    [Range(0, int.MaxValue)] public int PhienBan { get; set; }
}
