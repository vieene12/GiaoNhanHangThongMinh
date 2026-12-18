// ============================================================================
// ApplicationDbContext.cs — Ngữ cảnh Entity Framework Core chính của hệ thống SDMS
// - Ánh xạ 33 bảng nghiệp vụ & ASP.NET Core Identity Việt hóa sang SQL Server.
// - Định nghĩa toàn bộ khóa ngoại, Check Constraint, RowVersion và Filtered Unique Index
//   nhằm bảo vệ tính toàn vẹn dữ liệu ở tầng cơ sở dữ liệu.
// ============================================================================

    using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SDMS.Models;
using SDMS.Services;

namespace SDMS.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<NhomHang> NhomHangs { get; set; }
    public DbSet<HangHoa> HangHoas { get; set; }
    public DbSet<KhachHang> KhachHangs { get; set; }
    public DbSet<DonHang> DonHangs { get; set; }
    public DbSet<ChiTietDonHang> ChiTietDonHangs { get; set; }
    public DbSet<KhoHang> KhoHangs { get; set; }
    public DbSet<NhapKho> NhapKhos { get; set; }
    public DbSet<NhanVien> NhanViens { get; set; }
    public DbSet<HanhTrinhDonHang> HanhTrinhDonHangs { get; set; }
    public DbSet<ThanhToan> ThanhToans { get; set; }
    public DbSet<NhatKyHeThong> NhatKyHeThongs { get; set; }
    public DbSet<TuyenGiao> TuyenGiaos { get; set; }
    public DbSet<PhanCongTuyen> PhanCongTuyens { get; set; }
    public DbSet<CaLamViec> CaLamViecs { get; set; }
    public DbSet<PhanCongCa> PhanCongCas { get; set; }
    public DbSet<DotGiaoHang> DotGiaoHangs { get; set; }
    public DbSet<TonKho> TonKhos { get; set; }
    public DbSet<XuatKho> XuatKhos { get; set; }
    public DbSet<PhanCongKho> PhanCongKhos { get; set; }
    public DbSet<LenhChuyenKho> LenhChuyenKhos { get; set; }
    public DbSet<SaiLechBanGiao> SaiLechBanGiaos { get; set; }
    public DbSet<RoleMigrationArchive> RoleMigrationArchives { get; set; }
    public DbSet<GoodsInspection> GoodsInspections { get; set; }
    public DbSet<TaskHandover> TaskHandovers { get; set; }
    public DbSet<CodDocument> CodDocuments { get; set; }
    public DbSet<CodEntry> CodEntries { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<CodDocument>().HasIndex(d => d.RequestId).IsUnique();
        builder.Entity<CodDocument>().HasOne<NhanVien>().WithMany().HasForeignKey(d => d.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CodDocument>().HasOne<NhanVien>().WithMany().HasForeignKey(d => d.ConfirmedBy).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CodEntry>().HasOne(e => e.Document).WithMany(d => d.Entries).HasForeignKey(e => e.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CodEntry>().HasOne(e => e.Payment).WithMany(p => p.CodEntries).HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CodEntry>().HasIndex(e => new { e.DocumentId, e.PaymentId }).IsUnique();
        builder.Entity<ThanhToan>().HasOne<HanhTrinhDonHang>().WithMany().HasForeignKey(t => t.CodJourneyId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>().HasOne(h => h.XuatKhoNguon).WithMany()
            .HasForeignKey(h => h.MaXuatKhoNguon).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<HanhTrinhDonHang>().Property(h => h.LoaiNhiemVu).HasDefaultValue(DeliveryTaskKind.Customer);
        builder.Entity<TaskHandover>().HasOne(h => h.HanhTrinhNguon).WithMany(h => h.BanGiaoDi)
            .HasForeignKey(h => h.MaHanhTrinhNguon).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<HanhTrinhDonHang>().WithMany().HasForeignKey(h => h.MaHanhTrinhMoi).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<NhanVien>().WithMany().HasForeignKey(h => h.MaShipperGiao).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<NhanVien>().WithMany().HasForeignKey(h => h.MaShipperNhan).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<NhanVien>().WithMany().HasForeignKey(h => h.MaNguoiDuyet).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<NhanVien>().WithMany().HasForeignKey(h => h.MaNguoiNhanKho).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasOne<PhanCongCa>().WithMany().HasForeignKey(h => h.MaCaNhan).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskHandover>().HasIndex(h => h.MaHanhTrinhNguon).IsUnique()
            .HasFilter("[TrangThai] IN (N'Chờ bàn giao kho', N'Đã duyệt', N'Chờ nhận')");
        builder.Entity<NhapKho>().HasOne(n => n.BanGiaoNhiemVu).WithMany().HasForeignKey(n => n.MaBanGiaoNhiemVu).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<NhapKho>().HasIndex(n => n.MaBanGiaoNhiemVu).IsUnique().HasFilter("[MaBanGiaoNhiemVu] IS NOT NULL");
        builder.Entity<PhanCongCa>().HasOne<NhanVien>().WithMany().HasForeignKey(p => p.MaNguoiChot).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<PhanCongCa>().HasOne<NhanVien>().WithMany().HasForeignKey(p => p.MaNguoiGiaHan).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<DonHang>().HasOne(d => d.PhanLoaiHang).WithMany()
            .HasForeignKey(d => d.MaPhanLoaiHang).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<GoodsInspection>().HasIndex(i => new { i.MaDonHang, i.PhienBan }).IsUnique();
        builder.Entity<GoodsInspection>().HasOne(i => i.DonHang).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<GoodsInspection>().HasOne(i => i.NhanVien).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<GoodsInspection>().HasOne(i => i.KhoHang).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<NhatKyHeThong>().HasOne(n => n.NguoiThucHien).WithMany().OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>()
            .HasOne(h => h.TuyenGiao)
            .WithMany()
            .HasForeignKey(h => h.MaTuyen)
            .OnDelete(DeleteBehavior.Restrict);

        // Many-to-Many: DonHang and HangHoa via ChiTietDonHang
        builder.Entity<ChiTietDonHang>()
            .HasKey(c => new { c.MaHangHoa, c.MaDonHang });

        builder.Entity<ChiTietDonHang>()
            .HasOne(c => c.HangHoa)
            .WithMany(h => h.ChiTietDonHangs)
            .HasForeignKey(c => c.MaHangHoa);

        builder.Entity<ChiTietDonHang>()
            .HasOne(c => c.DonHang)
            .WithMany(d => d.ChiTietDonHangs)
            .HasForeignKey(c => c.MaDonHang);

        // Decimal Precision
        builder.Entity<HangHoa>()
            .Property(h => h.KhoiLuong)
            .HasPrecision(10, 2);

        builder.Entity<DonHang>()
            .Property(d => d.TongKhoiLuong)
            .HasPrecision(10, 2);

        builder.Entity<DonHang>()
            .Property(d => d.PhiGiaoHang)
            .HasPrecision(18, 2);

        builder.Entity<DonHang>()
            .Property(d => d.SoTienCOD)
            .HasPrecision(18, 2);

        builder.Entity<KhoHang>()
            .Property(k => k.DienTichKho)
            .HasPrecision(10, 2);

        builder.Entity<ThanhToan>()
            .Property(t => t.SoTienThanhToan)
            .HasPrecision(18, 2);

        builder.Entity<KhachHang>()
            .HasIndex(k => k.UserId)
            .IsUnique()
            .HasFilter("[UserId] IS NOT NULL");

        builder.Entity<KhachHang>()
            .HasIndex(k => k.SoDienThoai)
            .IsUnique();

        builder.Entity<NhanVien>()
            .HasIndex(n => n.UserId)
            .IsUnique()
            .HasFilter("[UserId] IS NOT NULL");

        builder.Entity<NhanVien>()
            .HasIndex(n => n.SoDienThoai)
            .IsUnique()
            .HasFilter("[SoDienThoai] IS NOT NULL");

        builder.Entity<HanhTrinhDonHang>()
            .HasIndex(h => h.MaDonHang)
            .IsUnique()
            .HasFilter("[TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao')");

        builder.Entity<HanhTrinhDonHang>()
            .HasIndex(h => new { h.MaDotGiaoHang, h.MaDonHang })
            .IsUnique()
            .HasFilter("[MaDotGiaoHang] IS NOT NULL");

        builder.Entity<PhanCongCa>()
            .HasIndex(p => new { p.MaCa, p.MaNhanVien, p.NgayLam })
            .IsUnique();

        builder.Entity<DotGiaoHang>()
            .HasIndex(d => new { d.MaPhanCongCa, d.SoThuTu })
            .IsUnique();

        builder.Entity<DotGiaoHang>()
            .HasIndex(d => d.MaPhanCongCa)
            .IsUnique()
            .HasFilter("[TrangThai] IN (N'Đang nhận đơn', N'Đang giao')");

        builder.Entity<DotGiaoHang>()
            .ToTable(t => t.HasCheckConstraint("CK_DotGiaoHang_SoThuTu", "[SoThuTu] > 0"));

        builder.Entity<ThanhToan>()
            .HasIndex(t => t.MaDonHang)
            .IsUnique()
            .HasFilter("[PhuongThucThanhToan] IN (N'COD', N'Tiền mặt (COD)')");

        builder.Entity<ThanhToan>()
            .HasOne(t => t.NguoiNhanNop)
            .WithMany()
            .HasForeignKey(t => t.MaNguoiNhanNop)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<ThanhToan>()
            .HasOne(t => t.NguoiDoiSoat)
            .WithMany()
            .HasForeignKey(t => t.MaNguoiDoiSoat)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>()
            .HasOne<KhoHang>()
            .WithMany()
            .HasForeignKey(h => h.MaKhoHoan)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>()
            .HasOne<NhanVien>()
            .WithMany()
            .HasForeignKey(h => h.MaNguoiXuLyThatBai)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<NhapKho>()
            .HasOne(n => n.HanhTrinhThuHoi).WithMany().HasForeignKey(n => n.MaHanhTrinhThuHoi)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<NhapKho>().HasIndex(n => n.MaHanhTrinhThuHoi).IsUnique()
            .HasFilter("[MaHanhTrinhThuHoi] IS NOT NULL");

        builder.Entity<NhapKho>()
            .Property(q => q.KhoiLuongThucTe)
            .HasPrecision(10, 2);

        builder.Entity<TonKho>()
            .HasKey(t => new { t.MaKhoHang, t.MaDonHang });

        builder.Entity<TonKho>()
            .HasIndex(t => t.MaDonHang)
            .IsUnique()
            .HasFilter("[TrangThai] IN (N'Trong kho', N'Tạm giữ')");

        builder.Entity<TonKho>()
            .Property(t => t.KhoiLuongThucTe)
            .HasPrecision(10, 2);

        builder.Entity<TonKho>()
            .HasOne(t => t.KhoHang)
            .WithMany(k => k.TonKhos)
            .HasForeignKey(t => t.MaKhoHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<TonKho>()
            .HasOne(t => t.DonHang)
            .WithMany(d => d.TonKhos)
            .HasForeignKey(t => t.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<XuatKho>()
            .HasIndex(x => x.MaHanhTrinh)
            .IsUnique()
            .HasFilter("[MaHanhTrinh] IS NOT NULL");

        builder.Entity<XuatKho>()
            .HasIndex(x => x.MaLenhChuyen)
            .IsUnique()
            .HasFilter("[MaLenhChuyen] IS NOT NULL");

        builder.Entity<XuatKho>()
            .ToTable(table => table.HasCheckConstraint(
                "CK_XuatKho_MotLoaiHanhTrinh",
                "([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N'Trả người gửi tại kho')"));

        builder.Entity<XuatKho>()
            .HasOne(x => x.DonHang)
            .WithMany(d => d.XuatKhos)
            .HasForeignKey(x => x.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<XuatKho>()
            .HasOne(x => x.KhoHang)
            .WithMany(k => k.XuatKhos)
            .HasForeignKey(x => x.MaKhoHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<XuatKho>()
            .HasOne(x => x.NhanVien)
            .WithMany()
            .HasForeignKey(x => x.MaNhanVien)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<XuatKho>()
            .HasOne(x => x.HanhTrinhDonHang)
            .WithMany()
            .HasForeignKey(x => x.MaHanhTrinh)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<XuatKho>()
            .HasOne(x => x.LenhChuyenKho)
            .WithMany()
            .HasForeignKey(x => x.MaLenhChuyen)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<PhanCongKho>()
            .HasIndex(p => new { p.MaNhanVien, p.MaKhoHang, p.NgayBatDau })
            .IsUnique();

        builder.Entity<PhanCongKho>()
            .HasOne(p => p.NhanVien)
            .WithMany(n => n.PhanCongKhos)
            .HasForeignKey(p => p.MaNhanVien)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<PhanCongKho>()
            .HasOne(p => p.KhoHang)
            .WithMany(k => k.PhanCongKhos)
            .HasForeignKey(p => p.MaKhoHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasIndex(l => l.MaDonHang)
            .IsUnique()
            .HasFilter("[TrangThai] IN (N'Chờ xác nhận xuất kho', N'Chờ Shipper liên kho nhận', N'Đang vận chuyển', N'Chờ xử lý sai lệch', N'Chờ nhập kho đích')");

        builder.Entity<LenhChuyenKho>()
            .HasIndex(l => l.MaLenhTruoc)
            .IsUnique()
            .HasFilter("[MaLenhTruoc] IS NOT NULL");

        builder.Entity<LenhChuyenKho>()
            .ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_LenhChuyenKho_KhoNguonKhacKhoDich",
                    "[MaKhoNguon] <> [MaKhoDich]");
                table.HasCheckConstraint(
                    "CK_LenhChuyenKho_SoThuTuChang",
                    "[SoThuTuChang] > 0");
                table.HasCheckConstraint(
                    "CK_LenhChuyenKho_SoKien",
                    "([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0) AND ([SoKienNhapKhoThucTe] IS NULL OR [SoKienNhapKhoThucTe] >= 0)");
            });

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.PhanCongCa)
            .WithMany()
            .HasForeignKey(l => l.MaPhanCongCa)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.DonHang)
            .WithMany()
            .HasForeignKey(l => l.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.KhoNguon)
            .WithMany()
            .HasForeignKey(l => l.MaKhoNguon)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.KhoDich)
            .WithMany()
            .HasForeignKey(l => l.MaKhoDich)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.ShipperLienKho)
            .WithMany()
            .HasForeignKey(l => l.MaShipperLienKho)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.NguoiTao)
            .WithMany()
            .HasForeignKey(l => l.MaNguoiTao)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.LenhTruoc)
            .WithMany()
            .HasForeignKey(l => l.MaLenhTruoc)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.NguoiXuatKho)
            .WithMany()
            .HasForeignKey(l => l.MaNguoiXuatKho)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<LenhChuyenKho>()
            .HasOne(l => l.NguoiNhapKhoDich)
            .WithMany()
            .HasForeignKey(l => l.MaNguoiNhapKhoDich)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SaiLechBanGiao>()
            .HasIndex(s => new { s.MaLenhChuyen, s.GiaiDoan })
            .IsUnique();

        builder.Entity<SaiLechBanGiao>()
            .HasIndex(s => s.MaLenhChuyen)
            .IsUnique()
            .HasFilter("[TrangThai] = N'Chờ xử lý'");

        builder.Entity<SaiLechBanGiao>()
            .Property(s => s.GiaiDoan)
            .HasDefaultValue(SDMS.Services.TransferDiscrepancyStage.Handover);

        builder.Entity<SaiLechBanGiao>()
            .ToTable(table =>
            {
                table.HasCheckConstraint("CK_SaiLechBanGiao_GiaiDoan",
                    "[GiaiDoan] IN (N'Nhận vận chuyển', N'Bàn giao', N'Nhập kho đích')");
                table.HasCheckConstraint(
                "CK_SaiLechBanGiao_ChenhLech",
                "[ChenhLech] = [SoKienThucNhan] - [SoKienDuKien] AND [ChenhLech] <> 0 AND [SoKienDuKien] > 0 AND [SoKienThucNhan] >= 0");
            });

        builder.Entity<SaiLechBanGiao>()
            .HasOne(s => s.LenhChuyenKho)
            .WithMany(l => l.SaiLechBanGiaos)
            .HasForeignKey(s => s.MaLenhChuyen)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SaiLechBanGiao>()
            .HasOne(s => s.NguoiXuLy)
            .WithMany()
            .HasForeignKey(s => s.MaNguoiXuLy)
            .OnDelete(DeleteBehavior.Restrict);

        // Relationships and Cascade Rules
        builder.Entity<NhapKho>()
            .HasOne(q => q.DonHang)
            .WithMany(d => d.NhapKhos)
            .HasForeignKey(q => q.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>()
            .HasOne(h => h.DonHang)
            .WithMany(d => d.HanhTrinhDonHangs)
            .HasForeignKey(h => h.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);
            
        builder.Entity<ThanhToan>()
            .HasOne(t => t.DonHang)
            .WithMany(d => d.ThanhToans)
            .HasForeignKey(t => t.MaDonHang)
            .OnDelete(DeleteBehavior.Restrict);

        // Rename Identity Tables
        builder.Entity<ApplicationUser>().ToTable("NguoiDung");
        builder.Entity<IdentityRole>().ToTable("VaiTro");
        builder.Entity<IdentityUserRole<string>>().ToTable("NguoiDung_VaiTro");
        builder.Entity<IdentityUserClaim<string>>().ToTable("NguoiDung_Claim");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("VaiTro_Claim");
        builder.Entity<IdentityUserLogin<string>>().ToTable("NguoiDung_DangNhap");
        builder.Entity<IdentityUserToken<string>>().ToTable("NguoiDung_Token");

        // Rename Identity Columns for NguoiDung (AspNetUsers)
        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.Id).HasColumnName("MaNguoiDung");
            entity.Property(u => u.FullName).HasColumnName("HoTen");
            entity.Property(u => u.Address).HasColumnName("DiaChi");
            entity.Property(u => u.UserName).HasColumnName("TenDangNhap");
            entity.Property(u => u.NormalizedUserName).HasColumnName("TenDangNhapChuanHoa");
            entity.Property(u => u.Email).HasColumnName("Email");
            entity.Property(u => u.NormalizedEmail).HasColumnName("EmailChuanHoa");
            entity.Property(u => u.EmailConfirmed).HasColumnName("XacNhanEmail");
            entity.Property(u => u.PasswordHash).HasColumnName("MatKhauHash");
            entity.Property(u => u.SecurityStamp).HasColumnName("DauBanMat");
            entity.Property(u => u.ConcurrencyStamp).HasColumnName("DauDongThoi");
            entity.Property(u => u.PhoneNumber).HasColumnName("SoDienThoai");
            entity.Property(u => u.PhoneNumberConfirmed).HasColumnName("XacNhanSoDienThoai");
            entity.Property(u => u.TwoFactorEnabled).HasColumnName("KichHoatHaiLop");
            entity.Property(u => u.LockoutEnd).HasColumnName("ThoiGianKhoa");
            entity.Property(u => u.LockoutEnabled).HasColumnName("ChoPhepKhoa");
            entity.Property(u => u.AccessFailedCount).HasColumnName("SoLanDangNhapSai");
        });

        // Rename Identity Columns for VaiTro (AspNetRoles)
        builder.Entity<IdentityRole>(entity =>
        {
            entity.Property(r => r.Id).HasColumnName("MaVaiTro");
            entity.Property(r => r.Name).HasColumnName("TenVaiTro");
            entity.Property(r => r.NormalizedName).HasColumnName("TenVaiTroChuanHoa");
            entity.Property(r => r.ConcurrencyStamp).HasColumnName("DauDongThoi");
        });

        // Config TuyenGiao -> KhoHang
        builder.Entity<TuyenGiao>()
            .HasOne(t => t.KhoHang)
            .WithMany(k => k.TuyenGiaos)
            .HasForeignKey(t => t.MaKhoHang)
            .OnDelete(DeleteBehavior.SetNull);

        // Config PhanCongTuyen
        builder.Entity<PhanCongTuyen>()
            .HasOne(p => p.NhanVien)
            .WithMany()
            .HasForeignKey(p => p.MaNhanVien)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<PhanCongTuyen>()
            .HasOne(p => p.TuyenGiao)
            .WithMany(t => t.PhanCongTuyens)
            .HasForeignKey(p => p.MaTuyen)
            .OnDelete(DeleteBehavior.Cascade);

        // Config PhanCongCa
        builder.Entity<PhanCongCa>()
            .HasOne(p => p.CaLamViec)
            .WithMany(c => c.PhanCongCas)
            .HasForeignKey(p => p.MaCa)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<PhanCongCa>()
            .HasOne(p => p.NhanVien)
            .WithMany(n => n.PhanCongCas)
            .HasForeignKey(p => p.MaNhanVien)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<DotGiaoHang>()
            .HasOne(d => d.PhanCongCa)
            .WithMany(p => p.DotGiaoHangs)
            .HasForeignKey(d => d.MaPhanCongCa)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<HanhTrinhDonHang>()
            .HasOne(h => h.DotGiaoHang)
            .WithMany(d => d.HanhTrinhDonHangs)
            .HasForeignKey(h => h.MaDotGiaoHang)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
