// ============================================================================
// TaskHandover.cs — Thực thể BanGiaoNhiemVu lưu biên bản bàn giao thực địa giữa các Shipper
// hoặc bàn giao hoàn nhập cuối ca về kho có kiểm đếm số kiện.
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SDMS.Models;

[Table("BanGiaoNhiemVu")]
public class TaskHandover
{
    [Key, StringLength(20)] public string MaBanGiao { get; set; } = string.Empty;
    [StringLength(20)] public string Loai { get; set; } = SDMS.Services.TaskHandoverState.Warehouse;
    [StringLength(30)] public string TrangThai { get; set; } = SDMS.Services.TaskHandoverState.Requested;
    [StringLength(20)] public string MaHanhTrinhNguon { get; set; } = string.Empty;
    [ForeignKey(nameof(MaHanhTrinhNguon))] public HanhTrinhDonHang? HanhTrinhNguon { get; set; }
    [StringLength(20)] public string MaShipperGiao { get; set; } = string.Empty;
    [StringLength(20)] public string? MaShipperNhan { get; set; }
    [StringLength(20)] public string? MaCaNhan { get; set; }
    [StringLength(20)] public string? MaNguoiDuyet { get; set; }
    [StringLength(20)] public string? MaNguoiNhanKho { get; set; }
    [StringLength(20)] public string? MaHanhTrinhMoi { get; set; }
    public int SoKienDuKien { get; set; }
    public int? SoKienThucNhan { get; set; }
    [StringLength(500)] public string LyDo { get; set; } = string.Empty;
    [StringLength(500)] public string? GhiChuKiemDem { get; set; }
    public bool ChapNhanSaiLech { get; set; }
    public DateTime ThoiGianTao { get; set; } = DateTime.Now;
    public DateTime? ThoiGianDuyet { get; set; }
    public DateTime? ThoiGianGiao { get; set; }
    public DateTime? ThoiGianNhan { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
