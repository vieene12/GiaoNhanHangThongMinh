// ============================================================================
// Entities.cs — Tập hợp các thực thể cốt lõi (EF Core Entities) của SDMS:
// - ApplicationUser (NguoiDung), KhachHang, NhanVien, KhoHang, NhomHang, HangHoa
// - DonHang, ChiTietDonHang, NhapKho, TonKho, XuatKho, PhanCongKho
// - TuyenGiao, PhanCongTuyen, CaLamViec, PhanCongCa, DotGiaoHang, HanhTrinhDonHang
// - LenhChuyenKho, SaiLechBanGiao, ThanhToan, NhatKyHeThong
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace SDMS.Models;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string? Address { get; set; }
}

[Table("NhomHang")]
public class NhomHang
{
    [Key]
    [StringLength(20)]
    public string MaNhomHang { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenNhomHang { get; set; } = string.Empty;

    [StringLength(200)]
    public string? MoTa { get; set; }

    public ICollection<HangHoa> HangHoas { get; set; } = new List<HangHoa>();
}

[Table("HangHoa")]
public class HangHoa
{
    [Key]
    [StringLength(20)]
    public string MaHangHoa { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaNhomHang { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenHangHoa { get; set; } = string.Empty;

    [StringLength(50)]
    public string? DonViTinh { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal KhoiLuong { get; set; }

    [StringLength(100)]
    public string? KichThuoc { get; set; }

    [StringLength(255)]
    public string? MoTaChiTiet { get; set; }

    [ForeignKey("MaNhomHang")]
    public NhomHang? NhomHang { get; set; }

    public ICollection<ChiTietDonHang> ChiTietDonHangs { get; set; } = new List<ChiTietDonHang>();
}

[Table("KhachHang")]
public class KhachHang
{
    [Key]
    [StringLength(20)]
    public string MaKhachHang { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string HoTen { get; set; } = string.Empty;

    [Required]
    [StringLength(15)]
    public string SoDienThoai { get; set; } = string.Empty;

    [StringLength(255)]
    public string? DiaChi { get; set; }

    [StringLength(100)]
    public string? Email { get; set; }

    public string? UserId { get; set; }
    [ForeignKey("UserId")]
    public ApplicationUser? User { get; set; }

    public ICollection<DonHang> DonHangs { get; set; } = new List<DonHang>();
}

[Table("DonHang")]
public class DonHang
{
    [Key]
    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaKhachHang { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenNguoiNhan { get; set; } = string.Empty;

    [Required]
    [StringLength(15)]
    public string SoDienThoaiNguoiNhan { get; set; } = string.Empty;

    [StringLength(255)]
    public string? DiaChiNguoiNhan { get; set; }

    [StringLength(20)]
    public string? AddressType { get; set; } = "CURRENT";

    [StringLength(50)]
    public string? ProvinceCode { get; set; }

    [StringLength(100)]
    public string? ProvinceName { get; set; }

    [StringLength(50)]
    public string? DistrictCode { get; set; }

    [StringLength(100)]
    public string? DistrictName { get; set; }

    [StringLength(50)]
    public string? WardCode { get; set; }

    [StringLength(100)]
    public string? WardName { get; set; }

    [StringLength(255)]
    [Required(ErrorMessage = "Vui lòng nhập địa chỉ giao hàng cụ thể.")]
    public string AddressDetail { get; set; } = string.Empty;

    [StringLength(500)]
    public string? DeliveryNote { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal TongKhoiLuong { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal PhiGiaoHang { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal? KhoiLuongKhaiBao { get; set; }
    [Column(TypeName = "decimal(10, 2)")]
    public decimal? KhoiLuongThucTe { get; set; }
    [Column(TypeName = "decimal(10, 2)")]
    public decimal? KhoiLuongTinhCuoc { get; set; }
    [Column(TypeName = "decimal(18, 2)")]
    public decimal? PhiTamTinh { get; set; }
    [Column(TypeName = "decimal(18, 2)")]
    public decimal? PhiChinhThuc { get; set; }
    [StringLength(2000)]
    public string? CanCuTinhPhi { get; set; }
    [StringLength(30)]
    public string? TrangThaiXacNhanPhi { get; set; }
    public int PhienBanPhi { get; set; }
    public int SoLanGiaoKhach { get; set; }
    public int? GioiHanLanGiao { get; set; }
    [Column(TypeName = "decimal(18, 2)")] public decimal? PhiHoanNguoiGui { get; set; }
    public bool MienPhiHoan { get; set; }
    [StringLength(255)] public string? LyDoHoanNguoiGui { get; set; }
    [StringLength(255)] public string? DiaChiHoanNguoiGui { get; set; }
    [StringLength(100)] public string? TenNguoiNhanHoan { get; set; }
    [StringLength(15)] public string? SoDienThoaiNhanHoan { get; set; }
    public DateTime? ThoiGianXacNhanPhi { get; set; }
    [StringLength(20)]
    public string? MaPhanLoaiHang { get; set; }
    [ForeignKey(nameof(MaPhanLoaiHang))]
    public NhomHang? PhanLoaiHang { get; set; }
    [StringLength(500)]
    public string? LuuYXuLy { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    [Range(0, 1000000000, ErrorMessage = "Số tiền COD phải từ 0 đến 1.000.000.000 đồng.")]
    public decimal SoTienCOD { get; set; }

    [StringLength(50)]
    public string? HinhThucThanhToan { get; set; }

    [StringLength(50)]
    public string TrangThaiDonHang { get; set; } = "Mới tạo";

    public DateTime? NgayGiaoDuKien { get; set; }
    public DateTime? NgayHoanThanh { get; set; }
    public DateTime ThoiGianTao { get; set; } = DateTime.Now;

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey("MaKhachHang")]
    public KhachHang? KhachHang { get; set; }

    public ICollection<ChiTietDonHang> ChiTietDonHangs { get; set; } = new List<ChiTietDonHang>();
    public ICollection<NhapKho> NhapKhos { get; set; } = new List<NhapKho>();
    public ICollection<ThanhToan> ThanhToans { get; set; } = new List<ThanhToan>();
    public ICollection<HanhTrinhDonHang> HanhTrinhDonHangs { get; set; } = new List<HanhTrinhDonHang>();
    public ICollection<TonKho> TonKhos { get; set; } = new List<TonKho>();
    public ICollection<XuatKho> XuatKhos { get; set; } = new List<XuatKho>();
}

[Table("ChiTietDonHang")]
public class ChiTietDonHang
{
    [StringLength(20)]
    public string MaHangHoa { get; set; } = string.Empty;

    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    public int SoLuong { get; set; }

    [StringLength(255)]
    public string? TinhTrangHangHoa { get; set; }

    [ForeignKey("MaHangHoa")]
    public HangHoa? HangHoa { get; set; }

    [ForeignKey("MaDonHang")]
    public DonHang? DonHang { get; set; }
}

[Table("KhoHang")]
public class KhoHang
{
    [Key]
    [StringLength(20)]
    public string MaKhoHang { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenKho { get; set; } = string.Empty;

    [StringLength(255)]
    public string? DiaChiKho { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal DienTichKho { get; set; }

    public int SucChuaKho { get; set; }

    [Required]
    [StringLength(50)]
    public string TrangThai { get; set; } = "Hoạt động";

    public ICollection<NhapKho> NhapKhos { get; set; } = new List<NhapKho>();
    public ICollection<TonKho> TonKhos { get; set; } = new List<TonKho>();
    public ICollection<XuatKho> XuatKhos { get; set; } = new List<XuatKho>();
    public ICollection<PhanCongKho> PhanCongKhos { get; set; } = new List<PhanCongKho>();
    public ICollection<TuyenGiao> TuyenGiaos { get; set; } = new List<TuyenGiao>();
}

[Table("NhapKho")]
public class NhapKho
{
    [StringLength(20)] public string? MaBanGiaoNhiemVu { get; set; }
    [ForeignKey(nameof(MaBanGiaoNhiemVu))] public TaskHandover? BanGiaoNhiemVu { get; set; }
    [StringLength(20)]
    public string? MaHanhTrinhThuHoi { get; set; }

    [ForeignKey(nameof(MaHanhTrinhThuHoi))]
    public HanhTrinhDonHang? HanhTrinhThuHoi { get; set; }
    [Key]
    [StringLength(20)]
    public string MaNhapKho { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaKhoHang { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    public DateTime ThoiGianNhap { get; set; } = DateTime.Now;

    [StringLength(100)]
    public string? ViTriLuuTru { get; set; }

    [StringLength(100)]
    public string? TrangThaiKho { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal? KhoiLuongThucTe { get; set; }

    public int? SoLuongKienHang { get; set; }

    [StringLength(255)]
    public string? TinhTrangDonHang { get; set; }

    [ForeignKey("MaDonHang")]
    public DonHang? DonHang { get; set; }

    [ForeignKey("MaKhoHang")]
    public KhoHang? KhoHang { get; set; }

    [ForeignKey("MaNhanVien")]
    public NhanVien? NhanVien { get; set; }
}

[Table("NhanVien")]
public class NhanVien
{
    [Key]
    [StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string HoTen { get; set; } = string.Empty;

    [StringLength(10)]
    public string? GioiTinh { get; set; }

    public DateTime NgaySinh { get; set; }

    [Required]
    [StringLength(50)]
    public string ChucVu { get; set; } = string.Empty;

    [StringLength(15)]
    public string? SoDienThoai { get; set; }

    [StringLength(255)]
    public string? DiaChi { get; set; }

    [StringLength(100)]
    public string? Email { get; set; }

    [StringLength(150)]
    public string? TrangThaiLamViec { get; set; }

    public string? UserId { get; set; }
    [ForeignKey("UserId")]
    public ApplicationUser? User { get; set; }

    public ICollection<NhapKho> NhapKhos { get; set; } = new List<NhapKho>();
    public ICollection<HanhTrinhDonHang> HanhTrinhDonHangs { get; set; } = new List<HanhTrinhDonHang>();
    public ICollection<NhatKyHeThong> NhatKyHeThongs { get; set; } = new List<NhatKyHeThong>();
    public ICollection<PhanCongCa> PhanCongCas { get; set; } = new List<PhanCongCa>();
    public ICollection<PhanCongKho> PhanCongKhos { get; set; } = new List<PhanCongKho>();
}

[Table("TonKho")]
public class TonKho
{
    [StringLength(20)]
    public string MaKhoHang { get; set; } = string.Empty;

    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    public int SoLuongKienHang { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal KhoiLuongThucTe { get; set; }

    [StringLength(100)]
    public string? ViTriLuuTru { get; set; }

    [Required, StringLength(30)]
    public string TrangThai { get; set; } = "Trong kho";

    public DateTime ThoiGianCapNhat { get; set; } = DateTime.Now;

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey(nameof(MaKhoHang))]
    public KhoHang? KhoHang { get; set; }

    [ForeignKey(nameof(MaDonHang))]
    public DonHang? DonHang { get; set; }
}

[Table("XuatKho")]
public class XuatKho
{
    [StringLength(500)]
    public string? GhiChu { get; set; }
    [Key, StringLength(20)]
    public string MaXuatKho { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaKhoHang { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [StringLength(20)]
    public string? MaHanhTrinh { get; set; }

    [StringLength(20)]
    public string? MaLenhChuyen { get; set; }

    public DateTime ThoiGianXuat { get; set; } = DateTime.Now;
    public int SoLuongKienHang { get; set; }

    [Required, StringLength(30)]
    public string TrangThai { get; set; } = "Đã xuất kho";

    [ForeignKey(nameof(MaDonHang))]
    public DonHang? DonHang { get; set; }

    [ForeignKey(nameof(MaKhoHang))]
    public KhoHang? KhoHang { get; set; }

    [ForeignKey(nameof(MaNhanVien))]
    public NhanVien? NhanVien { get; set; }

    [ForeignKey(nameof(MaHanhTrinh))]
    public HanhTrinhDonHang? HanhTrinhDonHang { get; set; }

    [ForeignKey(nameof(MaLenhChuyen))]
    public LenhChuyenKho? LenhChuyenKho { get; set; }
}

[Table("PhanCongKho")]
public class PhanCongKho
{
    [Key, StringLength(20)]
    public string MaPhanCongKho { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaKhoHang { get; set; } = string.Empty;

    public DateTime NgayBatDau { get; set; } = DateTime.Now;
    public DateTime? NgayKetThuc { get; set; }

    [Required, StringLength(30)]
    public string TrangThai { get; set; } = "Hoạt động";

    [ForeignKey(nameof(MaNhanVien))]
    public NhanVien? NhanVien { get; set; }

    [ForeignKey(nameof(MaKhoHang))]
    public KhoHang? KhoHang { get; set; }
}

[Table("LenhChuyenKho")]
public class LenhChuyenKho
{
    [Key, StringLength(20)]
    public string MaLenhChuyen { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaKhoNguon { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaKhoDich { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaShipperLienKho { get; set; } = string.Empty;

    [StringLength(20)]
    public string? MaPhanCongCa { get; set; }

    [ForeignKey(nameof(MaPhanCongCa))]
    public PhanCongCa? PhanCongCa { get; set; }

    [Required, StringLength(20)]
    public string MaNguoiTao { get; set; } = string.Empty;

    public int SoThuTuChang { get; set; }

    [StringLength(20)]
    public string? MaLenhTruoc { get; set; }

    public DateTime ThoiGianTao { get; set; } = DateTime.Now;

    [Required, StringLength(50)]
    public string TrangThai { get; set; } = SDMS.Services.WarehouseTransferState.WaitingForSourceExport;

    [StringLength(255)]
    public string? GhiChu { get; set; }

    public int? SoKienXuat { get; set; }
    public int? SoKienShipperNhan { get; set; }
    public int? SoKienBanGiaoThucTe { get; set; }
    public int? SoKienNhapKhoThucTe { get; set; }
    public DateTime? ThoiGianXuatKho { get; set; }
    public DateTime? ThoiGianNhanVanChuyen { get; set; }
    public DateTime? ThoiGianBanGiao { get; set; }
    public DateTime? ThoiGianNhapKhoDich { get; set; }

    [StringLength(20)]
    public string? MaNguoiXuatKho { get; set; }

    [StringLength(20)]
    public string? MaNguoiNhapKhoDich { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey(nameof(MaDonHang))]
    public DonHang? DonHang { get; set; }

    [ForeignKey(nameof(MaKhoNguon))]
    public KhoHang? KhoNguon { get; set; }

    [ForeignKey(nameof(MaKhoDich))]
    public KhoHang? KhoDich { get; set; }

    [ForeignKey(nameof(MaShipperLienKho))]
    public NhanVien? ShipperLienKho { get; set; }

    [ForeignKey(nameof(MaNguoiTao))]
    public NhanVien? NguoiTao { get; set; }

    [ForeignKey(nameof(MaLenhTruoc))]
    public LenhChuyenKho? LenhTruoc { get; set; }

    [ForeignKey(nameof(MaNguoiXuatKho))]
    public NhanVien? NguoiXuatKho { get; set; }

    [ForeignKey(nameof(MaNguoiNhapKhoDich))]
    public NhanVien? NguoiNhapKhoDich { get; set; }

    public ICollection<SaiLechBanGiao> SaiLechBanGiaos { get; set; } = new List<SaiLechBanGiao>();
}

[Table("SaiLechBanGiao")]
public class SaiLechBanGiao
{
    [Key, StringLength(20)]
    public string MaSaiLech { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string MaLenhChuyen { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string GiaiDoan { get; set; } = SDMS.Services.TransferDiscrepancyStage.Handover;

    public int SoKienDuKien { get; set; }
    public int SoKienThucNhan { get; set; }
    public int ChenhLech { get; set; }

    [Required, StringLength(20)]
    public string LoaiSaiLech { get; set; } = string.Empty;

    [StringLength(255)]
    public string? MoTa { get; set; }

    [StringLength(255)]
    public string? HuongXuLy { get; set; }

    [Required, StringLength(30)]
    public string TrangThai { get; set; } = "Chờ xử lý";

    public DateTime ThoiGianGhiNhan { get; set; } = DateTime.Now;
    public DateTime? ThoiGianXuLy { get; set; }

    [StringLength(20)]
    public string? MaNguoiXuLy { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey(nameof(MaLenhChuyen))]
    public LenhChuyenKho? LenhChuyenKho { get; set; }

    [ForeignKey(nameof(MaNguoiXuLy))]
    public NhanVien? NguoiXuLy { get; set; }
}

[Table("HanhTrinhDonHang")]
public class HanhTrinhDonHang
{
    [StringLength(20)] public string LoaiNhiemVu { get; set; } = SDMS.Services.DeliveryTaskKind.Customer;
    public int? LanGiao { get; set; }
    [StringLength(100)] public string? NguoiNhanThucTe { get; set; }
    [StringLength(20)] public string? MaXuatKhoNguon { get; set; }
    public XuatKho? XuatKhoNguon { get; set; }
    public ICollection<TaskHandover> BanGiaoDi { get; set; } = new List<TaskHandover>();
    [StringLength(255)]
    public string? LyDoTuChoiNhan { get; set; }
    public int? SoKienTuChoiNhan { get; set; }
    public DateTime? ThoiGianTuChoiNhan { get; set; }
    [Key]
    [StringLength(20)]
    public string MaHanhTrinh { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [StringLength(20)]
    public string? MaDotGiaoHang { get; set; }

    [StringLength(20)]
    public string? MaTuyen { get; set; }

    [ForeignKey(nameof(MaTuyen))]
    public TuyenGiao? TuyenGiao { get; set; }

    public DateTime ThoiGianTiepNhan { get; set; } = DateTime.Now;
    public DateTime? ThoiGianNhanHang { get; set; }
    public int? SoKienThucNhan { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public DateTime? ThoiGianHoanThanh { get; set; }

    [Required]
    [StringLength(50)]
    public string TrangThai { get; set; } = SDMS.Services.DeliveryJourneyState.WaitingForPickup;

    [StringLength(255)]
    public string? ViTriHienTai { get; set; }

    [StringLength(255)]
    public string? LyDoThatBai { get; set; }

    [StringLength(255)]
    public string? HinhAnhThucTe { get; set; }

    [StringLength(30)]
    public string? TrangThaiXuLyThatBai { get; set; }

    [StringLength(20)]
    public string? MaKhoHoan { get; set; }

    [StringLength(20)]
    public string? MaNguoiXuLyThatBai { get; set; }

    public DateTime? ThoiGianXuLyThatBai { get; set; }

    [ForeignKey("MaDonHang")]
    public DonHang? DonHang { get; set; }

    [ForeignKey("MaNhanVien")]
    public NhanVien? NhanVien { get; set; }

    [ForeignKey(nameof(MaDotGiaoHang))]
    public DotGiaoHang? DotGiaoHang { get; set; }
}

[Table("ThanhToan")]
public class ThanhToan
{
    [Column(TypeName = "decimal(18,2)")] public decimal? CodExpected { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal? CodCollected { get; set; }
    [StringLength(20)] public string? CodJourneyId { get; set; }
    public int CodRevision { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = [];
    public ICollection<CodEntry> CodEntries { get; set; } = new List<CodEntry>();
    [Key]
    [StringLength(20)]
    public string MaThanhToan { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaDonHang { get; set; } = string.Empty;

    [StringLength(20)]
    public string? MaShipper { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal SoTienThanhToan { get; set; }

    [StringLength(50)]
    public string? PhuongThucThanhToan { get; set; }

    public DateTime ThoiGianThanhToan { get; set; } = DateTime.Now;

    [StringLength(50)]
    public string? TrangThaiThanhToan { get; set; }

    [StringLength(20)]
    public string? MaNguoiNhanNop { get; set; }

    public DateTime? ThoiGianNop { get; set; }

    [StringLength(20)]
    public string? MaNguoiDoiSoat { get; set; }

    public DateTime? ThoiGianDoiSoat { get; set; }

    [ForeignKey("MaDonHang")]
    public DonHang? DonHang { get; set; }

    [ForeignKey(nameof(MaNguoiNhanNop))]
    public NhanVien? NguoiNhanNop { get; set; }

    [ForeignKey(nameof(MaNguoiDoiSoat))]
    public NhanVien? NguoiDoiSoat { get; set; }
}

[Table("NhatKyHeThong")]
public class NhatKyHeThong
{
    [StringLength(450)]
    public string? UserId { get; set; }
    [ForeignKey(nameof(UserId))]
    public ApplicationUser? NguoiThucHien { get; set; }
    [Key]
    [StringLength(20)]
    public string MaNhatKy { get; set; } = string.Empty;

    [StringLength(20)]
    public string? MaNhanVien { get; set; }

    [Required]
    [StringLength(100)]
    public string HanhDong { get; set; } = string.Empty;

    [StringLength(100)]
    public string? DuLieuTacDong { get; set; }

    public DateTime ThoiGian { get; set; } = DateTime.Now;

    [ForeignKey("MaNhanVien")]
    public NhanVien? NhanVien { get; set; }
}

[Table("TuyenGiao")]
public class TuyenGiao
{
    [Key]
    [StringLength(20)]
    public string MaTuyen { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenTuyen { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string KhuVuc { get; set; } = string.Empty;

    [StringLength(255)]
    public string? MoTa { get; set; }

    [StringLength(20)]
    public string? MaKhoHang { get; set; }

    [ForeignKey("MaKhoHang")]
    public KhoHang? KhoHang { get; set; }

    public ICollection<PhanCongTuyen> PhanCongTuyens { get; set; } = new List<PhanCongTuyen>();
}

[Table("PhanCongTuyen")]
public class PhanCongTuyen
{
    [Key]
    [StringLength(20)]
    public string MaPhanCongTuyen { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaTuyen { get; set; } = string.Empty;

    public DateTime NgayBatDau { get; set; } = DateTime.Now;
    public DateTime? NgayKetThuc { get; set; }

    [ForeignKey("MaNhanVien")]
    public NhanVien? NhanVien { get; set; }

    [ForeignKey("MaTuyen")]
    public TuyenGiao? TuyenGiao { get; set; }
}

[Table("CaLamViec")]
public class CaLamViec
{
    [Key]
    [StringLength(20)]
    public string MaCa { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TenCa { get; set; } = string.Empty;

    [Required]
    public DateTime GioBatDau { get; set; }

    [Required]
    public DateTime GioKetThuc { get; set; }

    public ICollection<PhanCongCa> PhanCongCas { get; set; } = new List<PhanCongCa>();
}

[Table("PhanCongCa")]
public class PhanCongCa
{
    [Key]
    [StringLength(20)]
    public string MaPhanCongCa { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaCa { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaNhanVien { get; set; } = string.Empty;

    [Required]
    public DateTime NgayLam { get; set; }

    [Required]
    [StringLength(100)]
    public string TrangThai { get; set; } = string.Empty;

    public DateTime? GioVaoThucTe { get; set; }
    public DateTime? GioRaThucTe { get; set; }
    public DateTime? ThoiGianChot { get; set; }
    [StringLength(20)] public string? MaNguoiChot { get; set; }
    [StringLength(500)] public string? GhiChuBanGiao { get; set; }
    public DateTime? ChoPhepNhanDen { get; set; }
    [StringLength(20)] public string? MaNguoiGiaHan { get; set; }
    [StringLength(255)] public string? LyDoGiaHan { get; set; }
    [Column(TypeName = "decimal(10, 2)")] public decimal? GioiHanKhoiLuong { get; set; }
    [Column(TypeName = "decimal(18, 2)")] public decimal? CodDangGiuLucChot { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey("MaCa")]
    public CaLamViec? CaLamViec { get; set; }

    [ForeignKey("MaNhanVien")]
    public NhanVien? NhanVien { get; set; }

    public ICollection<DotGiaoHang> DotGiaoHangs { get; set; } = new List<DotGiaoHang>();
}

[Table("DotGiaoHang")]
public class DotGiaoHang
{
    [Key]
    [StringLength(20)]
    public string MaDotGiaoHang { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string MaPhanCongCa { get; set; } = string.Empty;

    public int SoThuTu { get; set; }

    [Required]
    [StringLength(30)]
    public string TrangThai { get; set; } = SDMS.Services.DeliveryBatchState.Open;

    public DateTime ThoiGianMo { get; set; } = DateTime.Now;
    public DateTime? ThoiGianXuatPhat { get; set; }
    public DateTime? ThoiGianDong { get; set; }
    [StringLength(20)] public string? MaNguoiDong { get; set; }
    [Column(TypeName = "decimal(18, 2)")] public decimal? CodDangGiuKhiDong { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    [ForeignKey(nameof(MaPhanCongCa))]
    public PhanCongCa? PhanCongCa { get; set; }

    public ICollection<HanhTrinhDonHang> HanhTrinhDonHangs { get; set; } = new List<HanhTrinhDonHang>();
}
