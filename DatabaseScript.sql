-- ============================================================================
-- SMARTDELIVERY (SDMS) - FULL SQL SERVER DATABASE SCRIPT (SCHEMA + SEED DATA)
-- Đồng bộ 100% theo mô hình hiện tại (27 EF Core Migrations, mới nhất: 20261217131911_LinkRouteToWarehouse)
-- Đã bao gồm đầy đủ dữ liệu danh mục & dữ liệu vận hành mẫu (idempotent IF NOT EXISTS).
-- Không chứa mật khẩu cứng. Chạy trực tiếp trên SQL Server / SQLEXPRESS.
--
-- HƯỚNG DẪN KHỞI TẠO TÀI KHOẢN ĐĂNG NHẬP SAU KHI CHẠY SCRIPT:
--   1. Tạo tài khoản Admin đầu tiên:  dotnet run -- --bootstrap-admin
--   2. (Tuỳ chọn) Tạo tài khoản demo: dotnet run -- --seed-demo
-- ============================================================================

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = N'SDMS_Local_Development')
BEGIN
    CREATE DATABASE [SDMS_Local_Development];
END;
GO

USE [SDMS_Local_Development];
GO
-- [1] DANH MỤC CA LÀM VIỆC: Định nghĩa khung giờ các ca giao hàng (Sáng, Chiều, Tối...)
CREATE TABLE [CaLamViec] (
    [MaCa] nvarchar(20) NOT NULL,
    [TenCa] nvarchar(100) NOT NULL,
    [GioBatDau] datetime2 NOT NULL,
    [GioKetThuc] datetime2 NOT NULL,
    CONSTRAINT [PK_CaLamViec] PRIMARY KEY ([MaCa])
);
GO


-- [2] DANH MỤC KHO HÀNG: Lưu thông tin 63 kho/bưu cục, địa chỉ, diện tích, sức chứa và trạng thái hoạt động
CREATE TABLE [KhoHang] (
    [MaKhoHang] nvarchar(20) NOT NULL,
    [TenKho] nvarchar(100) NOT NULL,
    [DiaChiKho] nvarchar(255) NULL,
    [DienTichKho] decimal(10,2) NOT NULL,
    [SucChuaKho] int NOT NULL,
    [TrangThai] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_KhoHang] PRIMARY KEY ([MaKhoHang])
);
GO


-- [3] LƯU TRỮ CHUYỂN ĐỔI VAI TRÒ: Nhật ký lưu vết dữ liệu khi gộp/chuyển đổi vai trò nhân sự cũ
CREATE TABLE [LuuTruChuyenDoiVaiTro] (
    [Id] bigint NOT NULL IDENTITY,
    [LoaiDuLieu] nvarchar(30) NOT NULL,
    [KhoaDuLieu] nvarchar(1000) NOT NULL,
    [DuLieuJson] nvarchar(max) NOT NULL,
    [ThoiGian] datetime2 NOT NULL,
    CONSTRAINT [PK_LuuTruChuyenDoiVaiTro] PRIMARY KEY ([Id])
);
GO


-- [4] TÀI KHOẢN NGƯỜI DÙNG (ASP.NET Core Identity Việt hóa): Đăng nhập, mật khẩu băm, khóa tài khoản
CREATE TABLE [NguoiDung] (
    [MaNguoiDung] nvarchar(450) NOT NULL,
    [HoTen] nvarchar(max) NOT NULL,
    [DiaChi] nvarchar(max) NULL,
    [TenDangNhap] nvarchar(256) NULL,
    [TenDangNhapChuanHoa] nvarchar(256) NULL,
    [Email] nvarchar(256) NULL,
    [EmailChuanHoa] nvarchar(256) NULL,
    [XacNhanEmail] bit NOT NULL,
    [MatKhauHash] nvarchar(max) NULL,
    [DauBanMat] nvarchar(max) NULL,
    [DauDongThoi] nvarchar(max) NULL,
    [SoDienThoai] nvarchar(max) NULL,
    [XacNhanSoDienThoai] bit NOT NULL,
    [KichHoatHaiLop] bit NOT NULL,
    [ThoiGianKhoa] datetimeoffset NULL,
    [ChoPhepKhoa] bit NOT NULL,
    [SoLanDangNhapSai] int NOT NULL,
    CONSTRAINT [PK_NguoiDung] PRIMARY KEY ([MaNguoiDung])
);
GO


-- [5] NHÓM HÀNG / PHÂN LOẠI HÀNG: Danh mục nhóm hàng hóa (Tiêu chuẩn, Dễ vỡ, Điện tử, Khác...)
CREATE TABLE [NhomHang] (
    [MaNhomHang] nvarchar(20) NOT NULL,
    [TenNhomHang] nvarchar(100) NOT NULL,
    [MoTa] nvarchar(200) NULL,
    CONSTRAINT [PK_NhomHang] PRIMARY KEY ([MaNhomHang])
);
GO


-- [6] VAI TRÒ HỆ THỐNG (Identity Roles): Admin, Shipper, Customer
CREATE TABLE [VaiTro] (
    [MaVaiTro] nvarchar(450) NOT NULL,
    [TenVaiTro] nvarchar(256) NULL,
    [TenVaiTroChuanHoa] nvarchar(256) NULL,
    [DauDongThoi] nvarchar(max) NULL,
    CONSTRAINT [PK_VaiTro] PRIMARY KEY ([MaVaiTro])
);
GO


-- [7] TUYẾN GIAO HÀNG: Các tuyến giao nhận khu vực, gắn khóa ngoại MaKhoHang tới kho phụ trách
CREATE TABLE [TuyenGiao] (
    [MaTuyen] nvarchar(20) NOT NULL,
    [TenTuyen] nvarchar(100) NOT NULL,
    [KhuVuc] nvarchar(100) NOT NULL,
    [MoTa] nvarchar(255) NULL,
    [MaKhoHang] nvarchar(20) NULL,
    CONSTRAINT [PK_TuyenGiao] PRIMARY KEY ([MaTuyen]),
    CONSTRAINT [FK_TuyenGiao_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE SET NULL
);
GO


-- [8] HỒ SƠ KHÁCH HÀNG: Thông tin người gửi/chủ shop, liên kết 1-1 với tài khoản NguoiDung
CREATE TABLE [KhachHang] (
    [MaKhachHang] nvarchar(20) NOT NULL,
    [HoTen] nvarchar(100) NOT NULL,
    [SoDienThoai] nvarchar(15) NOT NULL,
    [DiaChi] nvarchar(255) NULL,
    [Email] nvarchar(100) NULL,
    [UserId] nvarchar(450) NULL,
    CONSTRAINT [PK_KhachHang] PRIMARY KEY ([MaKhachHang]),
    CONSTRAINT [FK_KhachHang_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung])
);
GO


-- [9] CLAIMS CỦA NGƯỜI DÙNG (Identity): Các thuộc tính phân quyền bổ sung theo từng tài khoản
CREATE TABLE [NguoiDung_Claim] (
    [Id] int NOT NULL IDENTITY,
    [UserId] nvarchar(450) NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_NguoiDung_Claim] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_NguoiDung_Claim_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);
GO


-- [10] ĐĂNG NHẬP NGOÀI CỦA NGƯỜI DÙNG (Identity External Logins)
CREATE TABLE [NguoiDung_DangNhap] (
    [LoginProvider] nvarchar(450) NOT NULL,
    [ProviderKey] nvarchar(450) NOT NULL,
    [ProviderDisplayName] nvarchar(max) NULL,
    [UserId] nvarchar(450) NOT NULL,
    CONSTRAINT [PK_NguoiDung_DangNhap] PRIMARY KEY ([LoginProvider], [ProviderKey]),
    CONSTRAINT [FK_NguoiDung_DangNhap_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);
GO


-- [11] TOKEN XÁC THỰC NGƯỜI DÙNG (Identity User Tokens)
CREATE TABLE [NguoiDung_Token] (
    [UserId] nvarchar(450) NOT NULL,
    [LoginProvider] nvarchar(450) NOT NULL,
    [Name] nvarchar(450) NOT NULL,
    [Value] nvarchar(max) NULL,
    CONSTRAINT [PK_NguoiDung_Token] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
    CONSTRAINT [FK_NguoiDung_Token_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);
GO


-- [12] HỒ SƠ NHÂN VIÊN (Admin & Shipper): Chức vụ, trạng thái làm việc, liên kết tài khoản NguoiDung
CREATE TABLE [NhanVien] (
    [MaNhanVien] nvarchar(20) NOT NULL,
    [HoTen] nvarchar(100) NOT NULL,
    [GioiTinh] nvarchar(10) NULL,
    [NgaySinh] datetime2 NOT NULL,
    [ChucVu] nvarchar(50) NOT NULL,
    [SoDienThoai] nvarchar(15) NULL,
    [DiaChi] nvarchar(255) NULL,
    [Email] nvarchar(100) NULL,
    [TrangThaiLamViec] nvarchar(150) NULL,
    [UserId] nvarchar(450) NULL,
    CONSTRAINT [PK_NhanVien] PRIMARY KEY ([MaNhanVien]),
    CONSTRAINT [FK_NhanVien_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung])
);
GO


-- [13] HÀNG HÓA: Chi tiết mặt hàng (tên, khối lượng, đơn vị tính) thuộc từng nhóm hàng
CREATE TABLE [HangHoa] (
    [MaHangHoa] nvarchar(20) NOT NULL,
    [MaNhomHang] nvarchar(20) NOT NULL,
    [TenHangHoa] nvarchar(100) NOT NULL,
    [DonViTinh] nvarchar(50) NULL,
    [KhoiLuong] decimal(10,2) NOT NULL,
    [KichThuoc] nvarchar(100) NULL,
    [MoTaChiTiet] nvarchar(255) NULL,
    CONSTRAINT [PK_HangHoa] PRIMARY KEY ([MaHangHoa]),
    CONSTRAINT [FK_HangHoa_NhomHang_MaNhomHang] FOREIGN KEY ([MaNhomHang]) REFERENCES [NhomHang] ([MaNhomHang]) ON DELETE CASCADE
);
GO


-- [14] LIÊN KẾT NGƯỜI DÙNG - VAI TRÒ (Identity UserRoles)
CREATE TABLE [NguoiDung_VaiTro] (
    [UserId] nvarchar(450) NOT NULL,
    [RoleId] nvarchar(450) NOT NULL,
    CONSTRAINT [PK_NguoiDung_VaiTro] PRIMARY KEY ([UserId], [RoleId]),
    CONSTRAINT [FK_NguoiDung_VaiTro_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE,
    CONSTRAINT [FK_NguoiDung_VaiTro_VaiTro_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [VaiTro] ([MaVaiTro]) ON DELETE CASCADE
);
GO


-- [15] CLAIMS THEO VAI TRÒ (Identity RoleClaims)
CREATE TABLE [VaiTro_Claim] (
    [Id] int NOT NULL IDENTITY,
    [RoleId] nvarchar(450) NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_VaiTro_Claim] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VaiTro_Claim_VaiTro_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [VaiTro] ([MaVaiTro]) ON DELETE CASCADE
);
GO


-- [16] ĐƠN HÀNG (VẬN ĐƠN): Thông tin người nhận, địa chỉ chuẩn hóa, khối lượng khai báo/thực tế, cước phí, COD và trạng thái
CREATE TABLE [DonHang] (
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhachHang] nvarchar(20) NOT NULL,
    [TenNguoiNhan] nvarchar(100) NOT NULL,
    [SoDienThoaiNguoiNhan] nvarchar(15) NOT NULL,
    [DiaChiNguoiNhan] nvarchar(255) NULL,
    [AddressType] nvarchar(20) NULL,
    [ProvinceCode] nvarchar(50) NULL,
    [ProvinceName] nvarchar(100) NULL,
    [DistrictCode] nvarchar(50) NULL,
    [DistrictName] nvarchar(100) NULL,
    [WardCode] nvarchar(50) NULL,
    [WardName] nvarchar(100) NULL,
    [AddressDetail] nvarchar(255) NOT NULL,
    [DeliveryNote] nvarchar(500) NULL,
    [TongKhoiLuong] decimal(10,2) NOT NULL,
    [PhiGiaoHang] decimal(18,2) NOT NULL,
    [KhoiLuongKhaiBao] decimal(10,2) NULL,
    [KhoiLuongThucTe] decimal(10,2) NULL,
    [KhoiLuongTinhCuoc] decimal(10,2) NULL,
    [PhiTamTinh] decimal(18,2) NULL,
    [PhiChinhThuc] decimal(18,2) NULL,
    [CanCuTinhPhi] nvarchar(2000) NULL,
    [TrangThaiXacNhanPhi] nvarchar(30) NULL,
    [PhienBanPhi] int NOT NULL,
    [SoLanGiaoKhach] int NOT NULL,
    [GioiHanLanGiao] int NULL,
    [PhiHoanNguoiGui] decimal(18,2) NULL,
    [MienPhiHoan] bit NOT NULL,
    [LyDoHoanNguoiGui] nvarchar(255) NULL,
    [DiaChiHoanNguoiGui] nvarchar(255) NULL,
    [TenNguoiNhanHoan] nvarchar(100) NULL,
    [SoDienThoaiNhanHoan] nvarchar(15) NULL,
    [ThoiGianXacNhanPhi] datetime2 NULL,
    [MaPhanLoaiHang] nvarchar(20) NULL,
    [LuuYXuLy] nvarchar(500) NULL,
    [SoTienCOD] decimal(18,2) NOT NULL,
    [HinhThucThanhToan] nvarchar(50) NULL,
    [TrangThaiDonHang] nvarchar(50) NOT NULL,
    [NgayGiaoDuKien] datetime2 NULL,
    [NgayHoanThanh] datetime2 NULL,
    [ThoiGianTao] datetime2 NOT NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_DonHang] PRIMARY KEY ([MaDonHang]),
    CONSTRAINT [FK_DonHang_KhachHang_MaKhachHang] FOREIGN KEY ([MaKhachHang]) REFERENCES [KhachHang] ([MaKhachHang]) ON DELETE CASCADE,
    CONSTRAINT [FK_DonHang_NhomHang_MaPhanLoaiHang] FOREIGN KEY ([MaPhanLoaiHang]) REFERENCES [NhomHang] ([MaNhomHang]) ON DELETE NO ACTION
);
GO


-- [17] CHỨNG TỪ COD: Chứng từ nộp tiền, đối soát, điều chỉnh và chi trả COD cho khách hàng (kèm tệp minh chứng)
CREATE TABLE [ChungTuCOD] (
    [Id] nvarchar(20) NOT NULL,
    [RequestId] uniqueidentifier NOT NULL,
    [Fingerprint] nvarchar(64) NOT NULL,
    [Kind] nvarchar(20) NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [CreatedBy] nvarchar(20) NOT NULL,
    [ConfirmedBy] nvarchar(20) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [ConfirmedAt] datetime2 NULL,
    [Note] nvarchar(500) NOT NULL,
    [Responsible] nvarchar(255) NULL,
    [Plan] nvarchar(500) NULL,
    [Proof] nvarchar(255) NULL,
    [AllowShiftClose] bit NOT NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_ChungTuCOD] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_ChungTuCOD_NhanVien_ConfirmedBy] FOREIGN KEY ([ConfirmedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ChungTuCOD_NhanVien_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [18] NHẬT KÝ HỆ THỐNG (Audit Log): Ghi vết toàn bộ thao tác quản trị và vận hành quan trọng
CREATE TABLE [NhatKyHeThong] (
    [MaNhatKy] nvarchar(20) NOT NULL,
    [UserId] nvarchar(450) NULL,
    [MaNhanVien] nvarchar(20) NULL,
    [HanhDong] nvarchar(100) NOT NULL,
    [DuLieuTacDong] nvarchar(100) NULL,
    [ThoiGian] datetime2 NOT NULL,
    CONSTRAINT [PK_NhatKyHeThong] PRIMARY KEY ([MaNhatKy]),
    CONSTRAINT [FK_NhatKyHeThong_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE NO ACTION,
    CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien])
);
GO


-- [19] PHÂN CÔNG CA LÀM VIỆC: Lịch làm việc của Shipper theo ngày, điểm danh check-in/out, giới hạn khối lượng và chốt ca
CREATE TABLE [PhanCongCa] (
    [MaPhanCongCa] nvarchar(20) NOT NULL,
    [MaCa] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [NgayLam] datetime2 NOT NULL,
    [TrangThai] nvarchar(100) NOT NULL,
    [GioVaoThucTe] datetime2 NULL,
    [GioRaThucTe] datetime2 NULL,
    [ThoiGianChot] datetime2 NULL,
    [MaNguoiChot] nvarchar(20) NULL,
    [GhiChuBanGiao] nvarchar(500) NULL,
    [ChoPhepNhanDen] datetime2 NULL,
    [MaNguoiGiaHan] nvarchar(20) NULL,
    [LyDoGiaHan] nvarchar(255) NULL,
    [GioiHanKhoiLuong] decimal(10,2) NULL,
    [CodDangGiuLucChot] decimal(18,2) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_PhanCongCa] PRIMARY KEY ([MaPhanCongCa]),
    CONSTRAINT [FK_PhanCongCa_CaLamViec_MaCa] FOREIGN KEY ([MaCa]) REFERENCES [CaLamViec] ([MaCa]) ON DELETE CASCADE,
    CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiChot] FOREIGN KEY ([MaNguoiChot]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiGiaHan] FOREIGN KEY ([MaNguoiGiaHan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PhanCongCa_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);
GO


-- [20] PHÂN CÔNG KHO: Xác định kho trực thuộc của từng Shipper (hiệu lực theo thời gian)
CREATE TABLE [PhanCongKho] (
    [MaPhanCongKho] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [NgayBatDau] datetime2 NOT NULL,
    [NgayKetThuc] datetime2 NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_PhanCongKho] PRIMARY KEY ([MaPhanCongKho]),
    CONSTRAINT [FK_PhanCongKho_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PhanCongKho_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [21] PHÂN CÔNG TUYẾN: Gán tuyến giao (thuộc đúng kho của Shipper) cho từng Shipper
CREATE TABLE [PhanCongTuyen] (
    [MaPhanCongTuyen] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaTuyen] nvarchar(20) NOT NULL,
    [NgayBatDau] datetime2 NOT NULL,
    [NgayKetThuc] datetime2 NULL,
    CONSTRAINT [PK_PhanCongTuyen] PRIMARY KEY ([MaPhanCongTuyen]),
    CONSTRAINT [FK_PhanCongTuyen_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE,
    CONSTRAINT [FK_PhanCongTuyen_TuyenGiao_MaTuyen] FOREIGN KEY ([MaTuyen]) REFERENCES [TuyenGiao] ([MaTuyen]) ON DELETE CASCADE
);
GO


-- [22] CHI TIẾT ĐƠN HÀNG: Bảng trung gian liên kết N-N giữa DonHang và HangHoa kèm số lượng
CREATE TABLE [ChiTietDonHang] (
    [MaHangHoa] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [SoLuong] int NOT NULL,
    [TinhTrangHangHoa] nvarchar(255) NULL,
    CONSTRAINT [PK_ChiTietDonHang] PRIMARY KEY ([MaHangHoa], [MaDonHang]),
    CONSTRAINT [FK_ChiTietDonHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE CASCADE,
    CONSTRAINT [FK_ChiTietDonHang_HangHoa_MaHangHoa] FOREIGN KEY ([MaHangHoa]) REFERENCES [HangHoa] ([MaHangHoa]) ON DELETE CASCADE
);
GO


-- [23] KIỂM ĐỊNH HÀNG HÓA: Lịch sử cân đo, kiểm tra bao bì/tình trạng, tính phí chính thức và căn cứ phí theo từng phiên bản
CREATE TABLE [KiemDinhHang] (
    [MaKiemDinh] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaPhanLoaiHang] nvarchar(20) NOT NULL,
    [SoKien] int NOT NULL,
    [KhoiLuong] decimal(10,2) NOT NULL,
    [KetQua] nvarchar(30) NOT NULL,
    [BaoBi] nvarchar(100) NOT NULL,
    [TinhTrang] nvarchar(100) NOT NULL,
    [GhiChu] nvarchar(500) NOT NULL,
    [LuuYXuLy] nvarchar(500) NOT NULL,
    [DaGiuHang] bit NOT NULL,
    [PhienBan] int NOT NULL,
    [ThoiGian] datetime2 NOT NULL,
    [PhiChinhThuc] decimal(18,2) NULL,
    [CanCuTinhPhi] nvarchar(2000) NULL,
    CONSTRAINT [PK_KiemDinhHang] PRIMARY KEY ([MaKiemDinh]),
    CONSTRAINT [FK_KiemDinhHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_KiemDinhHang_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_KiemDinhHang_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [24] TỒN KHO: Vị trí lưu kệ, số kiện, khối lượng thực tế và trạng thái giữ hàng của đơn tại từng kho
CREATE TABLE [TonKho] (
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [SoLuongKienHang] int NOT NULL,
    [KhoiLuongThucTe] decimal(10,2) NOT NULL,
    [ViTriLuuTru] nvarchar(100) NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [ThoiGianCapNhat] datetime2 NOT NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_TonKho] PRIMARY KEY ([MaKhoHang], [MaDonHang]),
    CONSTRAINT [FK_TonKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_TonKho_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION
);
GO


-- [25] ĐỢT GIAO HÀNG (Delivery Batch): Gom tối đa 20 đơn/đợt trong một ca làm việc của Shipper (có RowVersion chống xung đột)
CREATE TABLE [DotGiaoHang] (
    [MaDotGiaoHang] nvarchar(20) NOT NULL,
    [MaPhanCongCa] nvarchar(20) NOT NULL,
    [SoThuTu] int NOT NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [ThoiGianMo] datetime2 NOT NULL,
    [ThoiGianXuatPhat] datetime2 NULL,
    [ThoiGianDong] datetime2 NULL,
    [MaNguoiDong] nvarchar(20) NULL,
    [CodDangGiuKhiDong] decimal(18,2) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_DotGiaoHang] PRIMARY KEY ([MaDotGiaoHang]),
    CONSTRAINT [CK_DotGiaoHang_SoThuTu] CHECK ([SoThuTu] > 0),
    CONSTRAINT [FK_DotGiaoHang_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);
GO


-- [26] LỆNH CHUYỂN KHO LIÊN KHO: Điều chuyển đơn hàng giữa kho nguồn và kho đích qua Shipper liên kho
CREATE TABLE [LenhChuyenKho] (
    [MaLenhChuyen] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhoNguon] nvarchar(20) NOT NULL,
    [MaKhoDich] nvarchar(20) NOT NULL,
    [MaShipperLienKho] nvarchar(20) NOT NULL,
    [MaPhanCongCa] nvarchar(20) NULL,
    [MaNguoiTao] nvarchar(20) NOT NULL,
    [SoThuTuChang] int NOT NULL,
    [MaLenhTruoc] nvarchar(20) NULL,
    [ThoiGianTao] datetime2 NOT NULL,
    [TrangThai] nvarchar(50) NOT NULL,
    [GhiChu] nvarchar(255) NULL,
    [SoKienXuat] int NULL,
    [SoKienShipperNhan] int NULL,
    [SoKienBanGiaoThucTe] int NULL,
    [SoKienNhapKhoThucTe] int NULL,
    [ThoiGianXuatKho] datetime2 NULL,
    [ThoiGianNhanVanChuyen] datetime2 NULL,
    [ThoiGianBanGiao] datetime2 NULL,
    [ThoiGianNhapKhoDich] datetime2 NULL,
    [MaNguoiXuatKho] nvarchar(20) NULL,
    [MaNguoiNhapKhoDich] nvarchar(20) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_LenhChuyenKho] PRIMARY KEY ([MaLenhChuyen]),
    CONSTRAINT [CK_LenhChuyenKho_KhoNguonKhacKhoDich] CHECK ([MaKhoNguon] <> [MaKhoDich]),
    CONSTRAINT [CK_LenhChuyenKho_SoKien] CHECK (([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0) AND ([SoKienNhapKhoThucTe] IS NULL OR [SoKienNhapKhoThucTe] >= 0)),
    CONSTRAINT [CK_LenhChuyenKho_SoThuTuChang] CHECK ([SoThuTuChang] > 0),
    CONSTRAINT [FK_LenhChuyenKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_KhoHang_MaKhoDich] FOREIGN KEY ([MaKhoDich]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_KhoHang_MaKhoNguon] FOREIGN KEY ([MaKhoNguon]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_LenhChuyenKho_MaLenhTruoc] FOREIGN KEY ([MaLenhTruoc]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiNhapKhoDich] FOREIGN KEY ([MaNguoiNhapKhoDich]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiTao] FOREIGN KEY ([MaNguoiTao]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiXuatKho] FOREIGN KEY ([MaNguoiXuatKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaShipperLienKho] FOREIGN KEY ([MaShipperLienKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);
GO


-- [27] SAI LỆCH BÀN GIAO LIÊN KHO: Biên bản ghi nhận thiếu/thừa/hư hỏng kiện hàng khi xuất/nhận chuyển kho và hướng xử lý
CREATE TABLE [SaiLechBanGiao] (
    [MaSaiLech] nvarchar(20) NOT NULL,
    [MaLenhChuyen] nvarchar(20) NOT NULL,
    [GiaiDoan] nvarchar(30) NOT NULL DEFAULT N'Bàn giao',
    [SoKienDuKien] int NOT NULL,
    [SoKienThucNhan] int NOT NULL,
    [ChenhLech] int NOT NULL,
    [LoaiSaiLech] nvarchar(20) NOT NULL,
    [MoTa] nvarchar(255) NULL,
    [HuongXuLy] nvarchar(255) NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [ThoiGianGhiNhan] datetime2 NOT NULL,
    [ThoiGianXuLy] datetime2 NULL,
    [MaNguoiXuLy] nvarchar(20) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_SaiLechBanGiao] PRIMARY KEY ([MaSaiLech]),
    CONSTRAINT [CK_SaiLechBanGiao_ChenhLech] CHECK ([ChenhLech] = [SoKienThucNhan] - [SoKienDuKien] AND [ChenhLech] <> 0 AND [SoKienDuKien] > 0 AND [SoKienThucNhan] >= 0),
    CONSTRAINT [CK_SaiLechBanGiao_GiaiDoan] CHECK ([GiaiDoan] IN (N'Nhận vận chuyển', N'Bàn giao', N'Nhập kho đích')),
    CONSTRAINT [FK_SaiLechBanGiao_LenhChuyenKho_MaLenhChuyen] FOREIGN KEY ([MaLenhChuyen]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION,
    CONSTRAINT [FK_SaiLechBanGiao_NhanVien_MaNguoiXuLy] FOREIGN KEY ([MaNguoiXuLy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [28] BÀN GIAO NHIỆM VỤ & HOÀN NHẬP CA: Bàn giao hàng thực địa giữa các Shipper hoặc kiểm đếm hoàn nhập cuối ca về kho
CREATE TABLE [BanGiaoNhiemVu] (
    [MaBanGiao] nvarchar(20) NOT NULL,
    [Loai] nvarchar(20) NOT NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [MaHanhTrinhNguon] nvarchar(20) NOT NULL,
    [MaShipperGiao] nvarchar(20) NOT NULL,
    [MaShipperNhan] nvarchar(20) NULL,
    [MaCaNhan] nvarchar(20) NULL,
    [MaNguoiDuyet] nvarchar(20) NULL,
    [MaNguoiNhanKho] nvarchar(20) NULL,
    [MaHanhTrinhMoi] nvarchar(20) NULL,
    [SoKienDuKien] int NOT NULL,
    [SoKienThucNhan] int NULL,
    [LyDo] nvarchar(500) NOT NULL,
    [GhiChuKiemDem] nvarchar(500) NULL,
    [ChapNhanSaiLech] bit NOT NULL,
    [ThoiGianTao] datetime2 NOT NULL,
    [ThoiGianDuyet] datetime2 NULL,
    [ThoiGianGiao] datetime2 NULL,
    [ThoiGianNhan] datetime2 NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_BanGiaoNhiemVu] PRIMARY KEY ([MaBanGiao]),
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiDuyet] FOREIGN KEY ([MaNguoiDuyet]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiNhanKho] FOREIGN KEY ([MaNguoiNhanKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperGiao] FOREIGN KEY ([MaShipperGiao]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperNhan] FOREIGN KEY ([MaShipperNhan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_PhanCongCa_MaCaNhan] FOREIGN KEY ([MaCaNhan]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);
GO


-- [29] HÀNH TRÌNH ĐƠN HÀNG: Theo dõi từng lượt giao khách/hoàn người gửi, ảnh minh chứng, lý do thất bại và trạng thái xử lý
CREATE TABLE [HanhTrinhDonHang] (
    [MaHanhTrinh] nvarchar(20) NOT NULL,
    [LoaiNhiemVu] nvarchar(20) NOT NULL DEFAULT N'GiaoKhach',
    [LanGiao] int NULL,
    [NguoiNhanThucTe] nvarchar(100) NULL,
    [MaXuatKhoNguon] nvarchar(20) NULL,
    [LyDoTuChoiNhan] nvarchar(255) NULL,
    [SoKienTuChoiNhan] int NULL,
    [ThoiGianTuChoiNhan] datetime2 NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaDotGiaoHang] nvarchar(20) NULL,
    [MaTuyen] nvarchar(20) NULL,
    [ThoiGianTiepNhan] datetime2 NOT NULL,
    [ThoiGianNhanHang] datetime2 NULL,
    [SoKienThucNhan] int NULL,
    [RowVersion] rowversion NOT NULL,
    [ThoiGianHoanThanh] datetime2 NULL,
    [TrangThai] nvarchar(50) NOT NULL,
    [ViTriHienTai] nvarchar(255) NULL,
    [LyDoThatBai] nvarchar(255) NULL,
    [HinhAnhThucTe] nvarchar(255) NULL,
    [TrangThaiXuLyThatBai] nvarchar(30) NULL,
    [MaKhoHoan] nvarchar(20) NULL,
    [MaNguoiXuLyThatBai] nvarchar(20) NULL,
    [ThoiGianXuLyThatBai] datetime2 NULL,
    CONSTRAINT [PK_HanhTrinhDonHang] PRIMARY KEY ([MaHanhTrinh]),
    CONSTRAINT [FK_HanhTrinhDonHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HanhTrinhDonHang_DotGiaoHang_MaDotGiaoHang] FOREIGN KEY ([MaDotGiaoHang]) REFERENCES [DotGiaoHang] ([MaDotGiaoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HanhTrinhDonHang_KhoHang_MaKhoHoan] FOREIGN KEY ([MaKhoHoan]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HanhTrinhDonHang_NhanVien_MaNguoiXuLyThatBai] FOREIGN KEY ([MaNguoiXuLyThatBai]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HanhTrinhDonHang_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE,
    CONSTRAINT [FK_HanhTrinhDonHang_TuyenGiao_MaTuyen] FOREIGN KEY ([MaTuyen]) REFERENCES [TuyenGiao] ([MaTuyen]) ON DELETE NO ACTION
);
GO


-- [30] PHIẾU NHẬP KHO & HOÀN KHO: Chứng từ tiếp nhận hàng mới vào kho hoặc hoàn nhập đơn giao thất bại
CREATE TABLE [NhapKho] (
    [MaNhapKho] nvarchar(20) NOT NULL,
    [MaBanGiaoNhiemVu] nvarchar(20) NULL,
    [MaHanhTrinhThuHoi] nvarchar(20) NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [ThoiGianNhap] datetime2 NOT NULL,
    [ViTriLuuTru] nvarchar(100) NULL,
    [TrangThaiKho] nvarchar(100) NULL,
    [KhoiLuongThucTe] decimal(10,2) NULL,
    [SoLuongKienHang] int NULL,
    [TinhTrangDonHang] nvarchar(255) NULL,
    CONSTRAINT [PK_NhapKho] PRIMARY KEY ([MaNhapKho]),
    CONSTRAINT [FK_NhapKho_BanGiaoNhiemVu_MaBanGiaoNhiemVu] FOREIGN KEY ([MaBanGiaoNhiemVu]) REFERENCES [BanGiaoNhiemVu] ([MaBanGiao]) ON DELETE NO ACTION,
    CONSTRAINT [FK_NhapKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_NhapKho_HanhTrinhDonHang_MaHanhTrinhThuHoi] FOREIGN KEY ([MaHanhTrinhThuHoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_NhapKho_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE CASCADE,
    CONSTRAINT [FK_NhapKho_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);
GO


-- [31] SỔ THANH TOÁN & THU HỘ COD: Theo dõi số tiền phải thu, thực thu, trạng thái đối soát và chi trả COD theo từng đơn
CREATE TABLE [ThanhToan] (
    [MaThanhToan] nvarchar(20) NOT NULL,
    [CodExpected] decimal(18,2) NULL,
    [CodCollected] decimal(18,2) NULL,
    [CodJourneyId] nvarchar(20) NULL,
    [CodRevision] int NOT NULL,
    [RowVersion] rowversion NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaShipper] nvarchar(20) NULL,
    [SoTienThanhToan] decimal(18,2) NOT NULL,
    [PhuongThucThanhToan] nvarchar(50) NULL,
    [ThoiGianThanhToan] datetime2 NOT NULL,
    [TrangThaiThanhToan] nvarchar(50) NULL,
    [MaNguoiNhanNop] nvarchar(20) NULL,
    [ThoiGianNop] datetime2 NULL,
    [MaNguoiDoiSoat] nvarchar(20) NULL,
    [ThoiGianDoiSoat] datetime2 NULL,
    CONSTRAINT [PK_ThanhToan] PRIMARY KEY ([MaThanhToan]),
    CONSTRAINT [FK_ThanhToan_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ThanhToan_HanhTrinhDonHang_CodJourneyId] FOREIGN KEY ([CodJourneyId]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ThanhToan_NhanVien_MaNguoiDoiSoat] FOREIGN KEY ([MaNguoiDoiSoat]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ThanhToan_NhanVien_MaNguoiNhanNop] FOREIGN KEY ([MaNguoiNhanNop]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [32] PHIẾU XUẤT KHO: Chứng từ xuất kho giao khách, xuất chuyển liên kho hoặc trả hàng tại quầy
CREATE TABLE [XuatKho] (
    [MaXuatKho] nvarchar(20) NOT NULL,
    [GhiChu] nvarchar(500) NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaHanhTrinh] nvarchar(20) NULL,
    [MaLenhChuyen] nvarchar(20) NULL,
    [ThoiGianXuat] datetime2 NOT NULL,
    [SoLuongKienHang] int NOT NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_XuatKho] PRIMARY KEY ([MaXuatKho]),
    CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh] CHECK (([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N'Trả người gửi tại kho')),
    CONSTRAINT [FK_XuatKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_XuatKho_HanhTrinhDonHang_MaHanhTrinh] FOREIGN KEY ([MaHanhTrinh]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_XuatKho_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_XuatKho_LenhChuyenKho_MaLenhChuyen] FOREIGN KEY ([MaLenhChuyen]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION,
    CONSTRAINT [FK_XuatKho_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);
GO


-- [33] PHÂN BỔ CHỨNG TỪ COD: Liên kết chi tiết số tiền phân bổ giữa ChungTuCOD và từng dòng ThanhToan
CREATE TABLE [PhanBoCOD] (
    [Id] int NOT NULL IDENTITY,
    [DocumentId] nvarchar(20) NOT NULL,
    [PaymentId] nvarchar(20) NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Actual] decimal(18,2) NULL,
    [Revision] int NOT NULL,
    CONSTRAINT [PK_PhanBoCOD] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_PhanBoCOD_ChungTuCOD_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [ChungTuCOD] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PhanBoCOD_ThanhToan_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [ThanhToan] ([MaThanhToan]) ON DELETE NO ACTION
);
GO


-- ============================================================================
-- PHẦN 2: CHỈ MỤC TỐI ƯU TRUY VẤN & RÀNG BUỘC DUY NHẤT (INDEX / UNIQUE INDEX)
-- Bao gồm các Filtered Unique Index bảo vệ quy tắc nghiệp vụ cốt lõi:
--   * Mỗi đơn chỉ có tối đa 1 tồn kho đang ở trạng thái Trong kho / Tạm giữ
--   * Mỗi đơn chỉ có tối đa 1 hành trình đang hoạt động tại một thời điểm
--   * Mỗi ca của Shipper chỉ có tối đa 1 đợt giao đang mở / đang giao
--   * Mỗi đơn COD chỉ có tối đa 1 sổ thanh toán COD
-- ============================================================================
CREATE INDEX [IX_BanGiaoNhiemVu_MaCaNhan] ON [BanGiaoNhiemVu] ([MaCaNhan]);
GO


CREATE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhMoi] ON [BanGiaoNhiemVu] ([MaHanhTrinhMoi]);
GO


CREATE UNIQUE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhNguon] ON [BanGiaoNhiemVu] ([MaHanhTrinhNguon]) WHERE [TrangThai] IN (N'Chờ bàn giao kho', N'Đã duyệt', N'Chờ nhận');
GO


CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiDuyet] ON [BanGiaoNhiemVu] ([MaNguoiDuyet]);
GO


CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiNhanKho] ON [BanGiaoNhiemVu] ([MaNguoiNhanKho]);
GO


CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperGiao] ON [BanGiaoNhiemVu] ([MaShipperGiao]);
GO


CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperNhan] ON [BanGiaoNhiemVu] ([MaShipperNhan]);
GO


CREATE INDEX [IX_ChiTietDonHang_MaDonHang] ON [ChiTietDonHang] ([MaDonHang]);
GO


CREATE INDEX [IX_ChungTuCOD_ConfirmedBy] ON [ChungTuCOD] ([ConfirmedBy]);
GO


CREATE INDEX [IX_ChungTuCOD_CreatedBy] ON [ChungTuCOD] ([CreatedBy]);
GO


CREATE UNIQUE INDEX [IX_ChungTuCOD_RequestId] ON [ChungTuCOD] ([RequestId]);
GO


CREATE INDEX [IX_DonHang_MaKhachHang] ON [DonHang] ([MaKhachHang]);
GO


CREATE INDEX [IX_DonHang_MaPhanLoaiHang] ON [DonHang] ([MaPhanLoaiHang]);
GO


CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang] ([MaPhanCongCa]) WHERE [TrangThai] IN (N'Đang nhận đơn', N'Đang giao');
GO


CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa_SoThuTu] ON [DotGiaoHang] ([MaPhanCongCa], [SoThuTu]);
GO


CREATE INDEX [IX_HangHoa_MaNhomHang] ON [HangHoa] ([MaNhomHang]);
GO


CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao');
GO


CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDotGiaoHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDotGiaoHang], [MaDonHang]) WHERE [MaDotGiaoHang] IS NOT NULL;
GO


CREATE INDEX [IX_HanhTrinhDonHang_MaKhoHoan] ON [HanhTrinhDonHang] ([MaKhoHoan]);
GO


CREATE INDEX [IX_HanhTrinhDonHang_MaNguoiXuLyThatBai] ON [HanhTrinhDonHang] ([MaNguoiXuLyThatBai]);
GO


CREATE INDEX [IX_HanhTrinhDonHang_MaNhanVien] ON [HanhTrinhDonHang] ([MaNhanVien]);
GO


CREATE INDEX [IX_HanhTrinhDonHang_MaTuyen] ON [HanhTrinhDonHang] ([MaTuyen]);
GO


CREATE INDEX [IX_HanhTrinhDonHang_MaXuatKhoNguon] ON [HanhTrinhDonHang] ([MaXuatKhoNguon]);
GO


CREATE UNIQUE INDEX [IX_KhachHang_SoDienThoai] ON [KhachHang] ([SoDienThoai]);
GO


CREATE UNIQUE INDEX [IX_KhachHang_UserId] ON [KhachHang] ([UserId]) WHERE [UserId] IS NOT NULL;
GO


CREATE UNIQUE INDEX [IX_KiemDinhHang_MaDonHang_PhienBan] ON [KiemDinhHang] ([MaDonHang], [PhienBan]);
GO


CREATE INDEX [IX_KiemDinhHang_MaKhoHang] ON [KiemDinhHang] ([MaKhoHang]);
GO


CREATE INDEX [IX_KiemDinhHang_MaNhanVien] ON [KiemDinhHang] ([MaNhanVien]);
GO


CREATE UNIQUE INDEX [IX_LenhChuyenKho_MaDonHang] ON [LenhChuyenKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ xác nhận xuất kho', N'Chờ Shipper liên kho nhận', N'Đang vận chuyển', N'Chờ xử lý sai lệch', N'Chờ nhập kho đích');
GO


CREATE INDEX [IX_LenhChuyenKho_MaKhoDich] ON [LenhChuyenKho] ([MaKhoDich]);
GO


CREATE INDEX [IX_LenhChuyenKho_MaKhoNguon] ON [LenhChuyenKho] ([MaKhoNguon]);
GO


CREATE UNIQUE INDEX [IX_LenhChuyenKho_MaLenhTruoc] ON [LenhChuyenKho] ([MaLenhTruoc]) WHERE [MaLenhTruoc] IS NOT NULL;
GO


CREATE INDEX [IX_LenhChuyenKho_MaNguoiNhapKhoDich] ON [LenhChuyenKho] ([MaNguoiNhapKhoDich]);
GO


CREATE INDEX [IX_LenhChuyenKho_MaNguoiTao] ON [LenhChuyenKho] ([MaNguoiTao]);
GO


CREATE INDEX [IX_LenhChuyenKho_MaNguoiXuatKho] ON [LenhChuyenKho] ([MaNguoiXuatKho]);
GO


CREATE INDEX [IX_LenhChuyenKho_MaPhanCongCa] ON [LenhChuyenKho] ([MaPhanCongCa]);
GO


CREATE INDEX [IX_LenhChuyenKho_MaShipperLienKho] ON [LenhChuyenKho] ([MaShipperLienKho]);
GO


CREATE INDEX [EmailIndex] ON [NguoiDung] ([EmailChuanHoa]);
GO


CREATE UNIQUE INDEX [UserNameIndex] ON [NguoiDung] ([TenDangNhapChuanHoa]) WHERE [TenDangNhapChuanHoa] IS NOT NULL;
GO


CREATE INDEX [IX_NguoiDung_Claim_UserId] ON [NguoiDung_Claim] ([UserId]);
GO


CREATE INDEX [IX_NguoiDung_DangNhap_UserId] ON [NguoiDung_DangNhap] ([UserId]);
GO


CREATE INDEX [IX_NguoiDung_VaiTro_RoleId] ON [NguoiDung_VaiTro] ([RoleId]);
GO


CREATE UNIQUE INDEX [IX_NhanVien_SoDienThoai] ON [NhanVien] ([SoDienThoai]) WHERE [SoDienThoai] IS NOT NULL;
GO


CREATE UNIQUE INDEX [IX_NhanVien_UserId] ON [NhanVien] ([UserId]) WHERE [UserId] IS NOT NULL;
GO


CREATE UNIQUE INDEX [IX_NhapKho_MaBanGiaoNhiemVu] ON [NhapKho] ([MaBanGiaoNhiemVu]) WHERE [MaBanGiaoNhiemVu] IS NOT NULL;
GO


CREATE INDEX [IX_NhapKho_MaDonHang] ON [NhapKho] ([MaDonHang]);
GO


CREATE UNIQUE INDEX [IX_NhapKho_MaHanhTrinhThuHoi] ON [NhapKho] ([MaHanhTrinhThuHoi]) WHERE [MaHanhTrinhThuHoi] IS NOT NULL;
GO


CREATE INDEX [IX_NhapKho_MaKhoHang] ON [NhapKho] ([MaKhoHang]);
GO


CREATE INDEX [IX_NhapKho_MaNhanVien] ON [NhapKho] ([MaNhanVien]);
GO


CREATE INDEX [IX_NhatKyHeThong_MaNhanVien] ON [NhatKyHeThong] ([MaNhanVien]);
GO


CREATE INDEX [IX_NhatKyHeThong_UserId] ON [NhatKyHeThong] ([UserId]);
GO


CREATE UNIQUE INDEX [IX_PhanBoCOD_DocumentId_PaymentId] ON [PhanBoCOD] ([DocumentId], [PaymentId]);
GO


CREATE INDEX [IX_PhanBoCOD_PaymentId] ON [PhanBoCOD] ([PaymentId]);
GO


CREATE UNIQUE INDEX [IX_PhanCongCa_MaCa_MaNhanVien_NgayLam] ON [PhanCongCa] ([MaCa], [MaNhanVien], [NgayLam]);
GO


CREATE INDEX [IX_PhanCongCa_MaNguoiChot] ON [PhanCongCa] ([MaNguoiChot]);
GO


CREATE INDEX [IX_PhanCongCa_MaNguoiGiaHan] ON [PhanCongCa] ([MaNguoiGiaHan]);
GO


CREATE INDEX [IX_PhanCongCa_MaNhanVien] ON [PhanCongCa] ([MaNhanVien]);
GO


CREATE INDEX [IX_PhanCongKho_MaKhoHang] ON [PhanCongKho] ([MaKhoHang]);
GO


CREATE UNIQUE INDEX [IX_PhanCongKho_MaNhanVien_MaKhoHang_NgayBatDau] ON [PhanCongKho] ([MaNhanVien], [MaKhoHang], [NgayBatDau]);
GO


CREATE INDEX [IX_PhanCongTuyen_MaNhanVien] ON [PhanCongTuyen] ([MaNhanVien]);
GO


CREATE INDEX [IX_PhanCongTuyen_MaTuyen] ON [PhanCongTuyen] ([MaTuyen]);
GO


CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao] ([MaLenhChuyen]) WHERE [TrangThai] = N'Chờ xử lý';
GO


CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen_GiaiDoan] ON [SaiLechBanGiao] ([MaLenhChuyen], [GiaiDoan]);
GO


CREATE INDEX [IX_SaiLechBanGiao_MaNguoiXuLy] ON [SaiLechBanGiao] ([MaNguoiXuLy]);
GO


CREATE INDEX [IX_ThanhToan_CodJourneyId] ON [ThanhToan] ([CodJourneyId]);
GO


CREATE UNIQUE INDEX [IX_ThanhToan_MaDonHang] ON [ThanhToan] ([MaDonHang]) WHERE [PhuongThucThanhToan] IN (N'COD', N'Tiền mặt (COD)');
GO


CREATE INDEX [IX_ThanhToan_MaNguoiDoiSoat] ON [ThanhToan] ([MaNguoiDoiSoat]);
GO


CREATE INDEX [IX_ThanhToan_MaNguoiNhanNop] ON [ThanhToan] ([MaNguoiNhanNop]);
GO


CREATE UNIQUE INDEX [IX_TonKho_MaDonHang] ON [TonKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Trong kho', N'Tạm giữ');
GO


CREATE INDEX [IX_TuyenGiao_MaKhoHang] ON [TuyenGiao] ([MaKhoHang]);
GO


CREATE UNIQUE INDEX [RoleNameIndex] ON [VaiTro] ([TenVaiTroChuanHoa]) WHERE [TenVaiTroChuanHoa] IS NOT NULL;
GO


CREATE INDEX [IX_VaiTro_Claim_RoleId] ON [VaiTro_Claim] ([RoleId]);
GO


CREATE INDEX [IX_XuatKho_MaDonHang] ON [XuatKho] ([MaDonHang]);
GO


CREATE UNIQUE INDEX [IX_XuatKho_MaHanhTrinh] ON [XuatKho] ([MaHanhTrinh]) WHERE [MaHanhTrinh] IS NOT NULL;
GO


CREATE INDEX [IX_XuatKho_MaKhoHang] ON [XuatKho] ([MaKhoHang]);
GO


CREATE UNIQUE INDEX [IX_XuatKho_MaLenhChuyen] ON [XuatKho] ([MaLenhChuyen]) WHERE [MaLenhChuyen] IS NOT NULL;
GO


CREATE INDEX [IX_XuatKho_MaNhanVien] ON [XuatKho] ([MaNhanVien]);
GO


ALTER TABLE [BanGiaoNhiemVu] ADD CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhMoi] FOREIGN KEY ([MaHanhTrinhMoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
GO


ALTER TABLE [BanGiaoNhiemVu] ADD CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhNguon] FOREIGN KEY ([MaHanhTrinhNguon]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
GO


ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_XuatKho_MaXuatKhoNguon] FOREIGN KEY ([MaXuatKhoNguon]) REFERENCES [XuatKho] ([MaXuatKho]) ON DELETE NO ACTION;
GO



-- Ghi nhận đầy đủ 27 EF Core Migrations để đồng bộ với DatabaseSchemaGuard
IF OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260514042848_InitialCreate')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260514042848_InitialCreate', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260520004458_VietHoaDatabase')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260520004458_VietHoaDatabase', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260520051631_VietHoaToanBoDatabase')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260520051631_VietHoaToanBoDatabase', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260521052334_AddTuyenGiaoAndPhanCongTuyen')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260521052334_AddTuyenGiaoAndPhanCongTuyen', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260522154828_UpgradeDatabaseForNewERD')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260522154828_UpgradeDatabaseForNewERD', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260523052923_UpdateQuanLyKhoAndNewERD')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260523052923_UpdateQuanLyKhoAndNewERD', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260523080022_UpdateDatabaseToFinal16Tables')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260523080022_UpdateDatabaseToFinal16Tables', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260529084416_AutoMigration')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260529084416_AutoMigration', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260815174033_UpdateAddressFields')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260815174033_UpdateAddressFields', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20260815181055_AddAddressDetailAndNote')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20260815181055_AddAddressDetailAndNote', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261116052700_RemoveNhanVienPlaintextPassword')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261116052700_RemoveNhanVienPlaintextPassword', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261116082800_SecureOrderDeliveryFlow')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261116082800_SecureOrderDeliveryFlow', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261119073104_WarehouseInventoryControls')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261119073104_WarehouseInventoryControls', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261119074201_SecureAccountsAndProfiles')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261119074201_SecureAccountsAndProfiles', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261123090000_ReplaceLegacyShipperRoles')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261123090000_ReplaceLegacyShipperRoles', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261123091000_AddWarehouseTransferOrders')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261123091000_AddWarehouseTransferOrders', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261126033243_CompleteInterWarehouseTransferFlow')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261126033243_CompleteInterWarehouseTransferFlow', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130044725_AddDeliveryBatches')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261130044725_AddDeliveryBatches', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130045927_AddFailedDeliveryAndCodSettlement')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261130045927_AddFailedDeliveryAndCodSettlement', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261130105517_AddExplicitDeliveryRoute')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261130105517_AddExplicitDeliveryRoute', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261201155742_AddDeliveryBatchDispatchPhase')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261201155742_AddDeliveryBatchDispatchPhase', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261203092534_AddTransferStageDiscrepancies')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261203092534_AddTransferStageDiscrepancies', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261207075150_AddWarehouseInspectionAndFeeApproval', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261208074418_CompleteDeliveryShiftOperations', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261210035421_CompleteCodFinancialLedger', N'10.0.16');
IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261217131911_LinkRouteToWarehouse')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261217131911_LinkRouteToWarehouse', N'10.0.16');
GO


-- ============================================================================
-- PHẦN 3: DỮ LIỆU KHỞI TẠO DANH MỤC & DỮ LIỆU VẬN HÀNH MẪU (IDEMPOTENT)
-- Toàn bộ câu lệnh đều kiểm tra IF NOT EXISTS để có thể chạy lại an toàn.
-- ============================================================================

-- 3.1 Vai trò hệ thống (ASP.NET Core Identity Roles)
IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'ADMIN')
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
    VALUES (N'ROLE_ADMIN', N'Admin', N'ADMIN', N'role-admin-stamp-01');
IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'SHIPPER')
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
    VALUES (N'ROLE_SHIPPER', N'Shipper', N'SHIPPER', N'role-shipper-stamp-01');
IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'CUSTOMER')
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
    VALUES (N'ROLE_CUSTOMER', N'Customer', N'CUSTOMER', N'role-customer-stamp-01');
GO

-- 3.2 Nhóm hàng & Phân loại kiểm định kho (khớp WarehouseRules.Classifications)
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_THUONG')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_THUONG', N'Hàng thông thường', N'Hàng hóa tiêu chuẩn không yêu cầu điều kiện bảo quản đặc biệt');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_DEVO')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_DEVO', N'Hàng dễ vỡ', N'Gốm sứ, thủy tinh, màn hình cần chống sốc');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_LONG')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_LONG', N'Hàng chất lỏng', N'Mỹ phẩm, dung dịch, thực phẩm dạng lỏng cần niêm phong kín');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_CONGKENH')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_CONGKENH', N'Hàng cồng kềnh', N'Thiết bị gia dụng, nội thất kích thước lớn');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_GIATRI')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_GIATRI', N'Hàng giá trị cao', N'Điện thoại, laptop, linh kiện điện tử giá trị cao');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'XL_BAOQUAN')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'XL_BAOQUAN', N'Hàng cần điều kiện bảo quản đặc biệt', N'Dược phẩm, thực phẩm khô, thiết bị nhạy cảm nhiệt độ');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'DT')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'DT', N'Hàng Điện Tử', N'Điện thoại, Laptop, Máy tính bảng, Phụ kiện công nghệ');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'DV')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'DV', N'Hàng Dễ Vỡ', N'Gốm sứ trang trí, đồ thủy tinh pha lê');
IF NOT EXISTS (SELECT 1 FROM [NhomHang] WHERE [MaNhomHang] = N'TC')
    INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa]) VALUES (N'TC', N'Hàng Cồng Kềnh', N'Thiết bị điện gia dụng kích thước lớn');
GO

-- 3.3 Kho bãi / Bưu cục trọng điểm 3 miền (KhoHang)
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K01')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K01', N'Kho Trung Chuyển Miền Nam (TP. HCM)', N'55 Lê Lợi, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh', 5000.00, 10000, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K02')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K02', N'Kho Trung Chuyển Miền Bắc (Hà Nội)', N'202 Cầu Giấy, Phường Quan Hoa, Quận Cầu Giấy, Hà Nội', 4500.00, 9000, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K03')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K03', N'Kho Trung Chuyển Miền Trung (Đà Nẵng)', N'120 Nguyễn Văn Linh, Quận Hải Châu, Đà Nẵng', 3200.00, 6500, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K04')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K04', N'Kho Bưu Cục Cần Thơ', N'88 Đường 30/4, Quận Ninh Kiều, Cần Thơ', 2200.00, 4500, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K05')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K05', N'Kho Bưu Cục Hải Phòng', N'45 Lạch Tray, Quận Ngô Quyền, Hải Phòng', 2400.00, 5000, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K06')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K06', N'Kho Bưu Cục Bình Dương', N'230 Đại lộ Bình Dương, TP. Thủ Dầu Một, Bình Dương', 2800.00, 6000, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K07')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K07', N'Kho Bưu Cục Đồng Nai', N'15 Phạm Văn Thuận, TP. Biên Hòa, Đồng Nai', 2600.00, 5500, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [KhoHang] WHERE [MaKhoHang] = N'K08')
    INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
    VALUES (N'K08', N'Kho Bưu Cục Thừa Thiên Huế', N'32 Hùng Vương, TP. Huế, Thừa Thiên Huế', 1800.00, 3500, N'Hoạt động');
GO

-- 3.4 Tuyến giao hàng (TuyenGiao — liên kết khóa ngoại MaKhoHang)
IF NOT EXISTS (SELECT 1 FROM [TuyenGiao] WHERE [MaTuyen] = N'TG01')
    INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa], [MaKhoHang])
    VALUES (N'TG01', N'Tuyến Quận 1 - Trung tâm TP. HCM', N'Quận 1, TP. Hồ Chí Minh', N'Phụ trách các trục Lê Lợi, Nguyễn Huệ, Đồng Khởi, Hàm Nghi', N'K01');
IF NOT EXISTS (SELECT 1 FROM [TuyenGiao] WHERE [MaTuyen] = N'TG02')
    INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa], [MaKhoHang])
    VALUES (N'TG02', N'Tuyến Thủ Đức - Bình Thạnh', N'TP. Thủ Đức & Bình Thạnh, TP. HCM', N'Tuyến giao khu Đông TP. Hồ Chí Minh', N'K01');
IF NOT EXISTS (SELECT 1 FROM [TuyenGiao] WHERE [MaTuyen] = N'TG03')
    INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa], [MaKhoHang])
    VALUES (N'TG03', N'Tuyến Cầu Giấy - Đống Đa', N'Cầu Giấy, Hà Nội', N'Tuyến giao nội thành khu Tây Hà Nội', N'K02');
IF NOT EXISTS (SELECT 1 FROM [TuyenGiao] WHERE [MaTuyen] = N'TG04')
    INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa], [MaKhoHang])
    VALUES (N'TG04', N'Tuyến Hải Châu - Thanh Khê', N'Hải Châu, Đà Nẵng', N'Tuyến giao trung tâm TP. Đà Nẵng', N'K03');
IF NOT EXISTS (SELECT 1 FROM [TuyenGiao] WHERE [MaTuyen] = N'TG05')
    INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa], [MaKhoHang])
    VALUES (N'TG05', N'Tuyến Ninh Kiều - Cần Thơ', N'Ninh Kiều, Cần Thơ', N'Tuyến giao khu vực trung tâm Cần Thơ', N'K04');
GO

-- 3.5 Ca làm việc (CaLamViec)
IF NOT EXISTS (SELECT 1 FROM [CaLamViec] WHERE [MaCa] = N'CA_SANG')
    INSERT INTO [CaLamViec] ([MaCa], [TenCa], [GioBatDau], [GioKetThuc])
    VALUES (N'CA_SANG', N'Ca Sáng (08:00 - 12:00)', '2026-01-01T08:00:00', '2026-01-01T12:00:00');
IF NOT EXISTS (SELECT 1 FROM [CaLamViec] WHERE [MaCa] = N'CA_CHIEU')
    INSERT INTO [CaLamViec] ([MaCa], [TenCa], [GioBatDau], [GioKetThuc])
    VALUES (N'CA_CHIEU', N'Ca Chiều (13:00 - 17:00)', '2026-01-01T13:00:00', '2026-01-01T17:00:00');
IF NOT EXISTS (SELECT 1 FROM [CaLamViec] WHERE [MaCa] = N'CA_TOI')
    INSERT INTO [CaLamViec] ([MaCa], [TenCa], [GioBatDau], [GioKetThuc])
    VALUES (N'CA_TOI', N'Ca Tối (18:00 - 22:00)', '2026-01-01T18:00:00', '2026-01-01T22:00:00');
GO

-- 3.6 Danh mục Hàng hóa mẫu (HangHoa)
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_DT_01')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_DT_01', N'DT', N'iPhone 15 Pro Max', N'Cái', 0.25, N'16 x 8 x 2 cm', N'Điện thoại thông minh nguyên seal');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_DT_02')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_DT_02', N'DT', N'Laptop Dell XPS 15', N'Cái', 1.96, N'35 x 24 x 3 cm', N'Máy tính xách tay kèm sạc');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_DT_03')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_DT_03', N'DT', N'Tai nghe AirPods Pro', N'Hộp', 0.15, N'10 x 10 x 5 cm', N'Phụ kiện âm thanh không dây');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_DV_01')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_DV_01', N'DV', N'Bộ ấm chén Bát Tràng', N'Bộ', 1.40, N'30 x 20 x 15 cm', N'Gốm sứ dễ vỡ đã bọc chống sốc');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_DV_02')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_DV_02', N'DV', N'Bình hoa thủy tinh', N'Cái', 0.90, N'15 x 15 x 28 cm', N'Thủy tinh trang trí dễ vỡ');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_TC_01')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_TC_01', N'TC', N'Lò vi sóng Sharp 23L', N'Chiếc', 12.50, N'51 x 38 x 30 cm', N'Thiết bị gia dụng nguyên thùng');
IF NOT EXISTS (SELECT 1 FROM [HangHoa] WHERE [MaHangHoa] = N'HH_TH_01')
    INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
    VALUES (N'HH_TH_01', N'XL_THUONG', N'Áo khoác thời trang', N'Cái', 0.60, N'30 x 25 x 5 cm', N'Hàng may mặc tiêu chuẩn');
GO

-- 3.7 Hồ sơ Nhân viên mẫu (NhanVien — UserId để NULL để không nhúng mật khẩu cứng)
IF NOT EXISTS (SELECT 1 FROM [NhanVien] WHERE [MaNhanVien] = N'NV001')
    INSERT INTO [NhanVien] ([MaNhanVien], [HoTen], [GioiTinh], [NgaySinh], [ChucVu], [SoDienThoai], [DiaChi], [Email], [TrangThaiLamViec], [UserId])
    VALUES (N'NV001', N'Nguyễn Quản Trị', N'Nam', '1992-05-15', N'Admin', N'0901000001', N'55 Lê Lợi, Quận 1, TP. HCM', N'admin@sdms.com', N'Đang làm việc', NULL);
IF NOT EXISTS (SELECT 1 FROM [NhanVien] WHERE [MaNhanVien] = N'NV002')
    INSERT INTO [NhanVien] ([MaNhanVien], [HoTen], [GioiTinh], [NgaySinh], [ChucVu], [SoDienThoai], [DiaChi], [Email], [TrangThaiLamViec], [UserId])
    VALUES (N'NV002', N'Nguyễn Văn Shipper', N'Nam', '1995-08-20', N'Shipper', N'0901000002', N'120 Điện Biên Phủ, Bình Thạnh, TP. HCM', N'shipper1@sdms.com', N'Đang làm việc', NULL);
IF NOT EXISTS (SELECT 1 FROM [NhanVien] WHERE [MaNhanVien] = N'NV003')
    INSERT INTO [NhanVien] ([MaNhanVien], [HoTen], [GioiTinh], [NgaySinh], [ChucVu], [SoDienThoai], [DiaChi], [Email], [TrangThaiLamViec], [UserId])
    VALUES (N'NV003', N'Trần Văn Bưu Tá', N'Nam', '1996-03-12', N'Shipper', N'0901000003', N'88 Xuân Thủy, Cầu Giấy, Hà Nội', N'shipper2@sdms.com', N'Đang làm việc', NULL);
IF NOT EXISTS (SELECT 1 FROM [NhanVien] WHERE [MaNhanVien] = N'NV004')
    INSERT INTO [NhanVien] ([MaNhanVien], [HoTen], [GioiTinh], [NgaySinh], [ChucVu], [SoDienThoai], [DiaChi], [Email], [TrangThaiLamViec], [UserId])
    VALUES (N'NV004', N'Lê Minh Trung Chuyển', N'Nam', '1994-11-02', N'Shipper', N'0901000004', N'45 Nguyễn Văn Linh, Hải Châu, Đà Nẵng', N'shipper3@sdms.com', N'Đang làm việc', NULL);
GO

-- 3.8 Hồ sơ Khách hàng mẫu (KhachHang)
IF NOT EXISTS (SELECT 1 FROM [KhachHang] WHERE [MaKhachHang] = N'KH001')
    INSERT INTO [KhachHang] ([MaKhachHang], [HoTen], [SoDienThoai], [DiaChi], [Email], [UserId])
    VALUES (N'KH001', N'Lê Thị Minh Anh', N'0912345678', N'456 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh', N'minhanh@example.com', NULL);
IF NOT EXISTS (SELECT 1 FROM [KhachHang] WHERE [MaKhachHang] = N'KH002')
    INSERT INTO [KhachHang] ([MaKhachHang], [HoTen], [SoDienThoai], [DiaChi], [Email], [UserId])
    VALUES (N'KH002', N'Nguyễn Văn Long', N'0938472910', N'18 Tôn Đức Thắng, Quận 1, TP. Hồ Chí Minh', N'longnv@example.com', NULL);
IF NOT EXISTS (SELECT 1 FROM [KhachHang] WHERE [MaKhachHang] = N'KH003')
    INSERT INTO [KhachHang] ([MaKhachHang], [HoTen], [SoDienThoai], [DiaChi], [Email], [UserId])
    VALUES (N'KH003', N'Hoàng Bích Ngọc', N'0977112233', N'12 Xuân Thủy, Quận Cầu Giấy, Hà Nội', N'ngochb@example.com', NULL);
IF NOT EXISTS (SELECT 1 FROM [KhachHang] WHERE [MaKhachHang] = N'KH004')
    INSERT INTO [KhachHang] ([MaKhachHang], [HoTen], [SoDienThoai], [DiaChi], [Email], [UserId])
    VALUES (N'KH004', N'Phạm Minh Hoàng', N'0908123456', N'75 Bạch Đằng, Quận Hải Châu, Đà Nẵng', N'hoangpm@example.com', NULL);
GO

-- 3.9 Phân công Kho, Tuyến & Ca làm việc cho Shipper
IF NOT EXISTS (SELECT 1 FROM [PhanCongKho] WHERE [MaPhanCongKho] = N'PCK001')
    INSERT INTO [PhanCongKho] ([MaPhanCongKho], [MaNhanVien], [MaKhoHang], [NgayBatDau], [NgayKetThuc], [TrangThai])
    VALUES (N'PCK001', N'NV002', N'K01', '2026-12-01T00:00:00', NULL, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [PhanCongKho] WHERE [MaPhanCongKho] = N'PCK002')
    INSERT INTO [PhanCongKho] ([MaPhanCongKho], [MaNhanVien], [MaKhoHang], [NgayBatDau], [NgayKetThuc], [TrangThai])
    VALUES (N'PCK002', N'NV003', N'K02', '2026-12-01T00:00:00', NULL, N'Hoạt động');
IF NOT EXISTS (SELECT 1 FROM [PhanCongKho] WHERE [MaPhanCongKho] = N'PCK003')
    INSERT INTO [PhanCongKho] ([MaPhanCongKho], [MaNhanVien], [MaKhoHang], [NgayBatDau], [NgayKetThuc], [TrangThai])
    VALUES (N'PCK003', N'NV004', N'K03', '2026-12-01T00:00:00', NULL, N'Hoạt động');

IF NOT EXISTS (SELECT 1 FROM [PhanCongTuyen] WHERE [MaPhanCongTuyen] = N'PCT001')
    INSERT INTO [PhanCongTuyen] ([MaPhanCongTuyen], [MaNhanVien], [MaTuyen], [NgayBatDau], [NgayKetThuc])
    VALUES (N'PCT001', N'NV002', N'TG01', '2026-12-01T00:00:00', NULL);
IF NOT EXISTS (SELECT 1 FROM [PhanCongTuyen] WHERE [MaPhanCongTuyen] = N'PCT002')
    INSERT INTO [PhanCongTuyen] ([MaPhanCongTuyen], [MaNhanVien], [MaTuyen], [NgayBatDau], [NgayKetThuc])
    VALUES (N'PCT002', N'NV003', N'TG03', '2026-12-01T00:00:00', NULL);
IF NOT EXISTS (SELECT 1 FROM [PhanCongTuyen] WHERE [MaPhanCongTuyen] = N'PCT003')
    INSERT INTO [PhanCongTuyen] ([MaPhanCongTuyen], [MaNhanVien], [MaTuyen], [NgayBatDau], [NgayKetThuc])
    VALUES (N'PCT003', N'NV004', N'TG04', '2026-12-01T00:00:00', NULL);

IF NOT EXISTS (SELECT 1 FROM [PhanCongCa] WHERE [MaPhanCongCa] = N'PCC001')
    INSERT INTO [PhanCongCa] ([MaPhanCongCa], [MaCa], [MaNhanVien], [NgayLam], [TrangThai], [GioVaoThucTe], [GioRaThucTe], [GioiHanKhoiLuong])
    VALUES (N'PCC001', N'CA_SANG', N'NV002', '2026-12-20T00:00:00', N'Đã hoàn thành', '2026-12-20T07:55:00', '2026-12-20T12:05:00', 80.00);
IF NOT EXISTS (SELECT 1 FROM [PhanCongCa] WHERE [MaPhanCongCa] = N'PCC002')
    INSERT INTO [PhanCongCa] ([MaPhanCongCa], [MaCa], [MaNhanVien], [NgayLam], [TrangThai], [GioVaoThucTe], [GioRaThucTe], [GioiHanKhoiLuong])
    VALUES (N'PCC002', N'CA_SANG', N'NV002', '2026-12-22T00:00:00', N'Đang làm việc', '2026-12-22T08:00:00', NULL, 80.00);
IF NOT EXISTS (SELECT 1 FROM [PhanCongCa] WHERE [MaPhanCongCa] = N'PCC003')
    INSERT INTO [PhanCongCa] ([MaPhanCongCa], [MaCa], [MaNhanVien], [NgayLam], [TrangThai], [GioVaoThucTe], [GioRaThucTe], [GioiHanKhoiLuong])
    VALUES (N'PCC003', N'CA_CHIEU', N'NV003', '2026-12-22T00:00:00', N'Đã phân công', NULL, NULL, 75.00);
GO

-- 3.10 Đơn hàng mẫu đa trạng thái (DonHang)
IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260001')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [KhoiLuongThucTe], [KhoiLuongTinhCuoc], [PhiTamTinh], [PhiChinhThuc], [TrangThaiXacNhanPhi], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [MaPhanLoaiHang], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao])
    VALUES (N'DH20260001', N'KH001', N'Trần Quốc Bảo', N'0903111222', N'123 Lê Lợi, Quận 1, TP. Hồ Chí Minh', N'123 Lê Lợi', N'TP. Hồ Chí Minh', 0.25, 22000, 0.25, 0.25, 0.25, 22000, 22000, N'Không cần xác nhận', 1, 1, 0, N'XL_GIATRI', 1500000, N'COD', N'Giao hàng thành công', '2026-12-20T17:00:00', '2026-12-20T10:30:00', '2026-12-19T09:00:00');

IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260002')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [KhoiLuongThucTe], [KhoiLuongTinhCuoc], [PhiTamTinh], [PhiChinhThuc], [TrangThaiXacNhanPhi], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [MaPhanLoaiHang], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao])
    VALUES (N'DH20260002', N'KH002', N'Phạm Thanh Trúc', N'0903222333', N'88 Đồng Khởi, Quận 1, TP. Hồ Chí Minh', N'88 Đồng Khởi', N'TP. Hồ Chí Minh', 1.40, 25000, 1.40, 1.40, 1.40, 25000, 25000, N'Không cần xác nhận', 1, 1, 0, N'XL_DEVO', 450000, N'COD', N'Đang giao', '2026-12-22T17:00:00', NULL, '2026-12-21T14:20:00');

IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260003')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [KhoiLuongThucTe], [KhoiLuongTinhCuoc], [PhiTamTinh], [PhiChinhThuc], [TrangThaiXacNhanPhi], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [MaPhanLoaiHang], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao])
    VALUES (N'DH20260003', N'KH001', N'Đặng Minh Quân', N'0903333444', N'45 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh', N'45 Nguyễn Huệ', N'TP. Hồ Chí Minh', 1.96, 28000, 1.96, 1.96, 1.96, 28000, 28000, N'Không cần xác nhận', 1, 0, 0, N'XL_GIATRI', 0, N'Chuyển khoản', N'Trong kho', '2026-12-23T17:00:00', NULL, '2026-12-22T08:15:00');

IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260004')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [KhoiLuongThucTe], [KhoiLuongTinhCuoc], [PhiTamTinh], [PhiChinhThuc], [TrangThaiXacNhanPhi], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [MaPhanLoaiHang], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao])
    VALUES (N'DH20260004', N'KH003', N'Vũ Hải Nam', N'0903444555', N'202 Cầu Giấy, Quận Cầu Giấy, Hà Nội', N'202 Cầu Giấy', N'Hà Nội', 12.50, 95000, 10.00, 12.50, 12.50, 80000, 95000, N'Chờ khách xác nhận', 1, 0, 0, N'XL_CONGKENH', 1200000, N'COD', N'Chờ xác nhận phí', '2026-12-24T17:00:00', NULL, '2026-12-22T09:00:00');

IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260005')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [PhiTamTinh], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [ThoiGianTao])
    VALUES (N'DH20260005', N'KH004', N'Ngô Lan Phương', N'0903555666', N'150 Lê Duẩn, Quận Hải Châu, Đà Nẵng', N'150 Lê Duẩn', N'Đà Nẵng', 0.60, 22000, 0.60, 22000, 0, 0, 0, 320000, N'COD', N'Mới tạo', '2026-12-25T17:00:00', '2026-12-22T10:30:00');

IF NOT EXISTS (SELECT 1 FROM [DonHang] WHERE [MaDonHang] = N'DH20260006')
    INSERT INTO [DonHang] ([MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], [AddressDetail], [ProvinceName], [TongKhoiLuong], [PhiGiaoHang], [KhoiLuongKhaiBao], [KhoiLuongThucTe], [KhoiLuongTinhCuoc], [PhiTamTinh], [PhiChinhThuc], [TrangThaiXacNhanPhi], [PhienBanPhi], [SoLanGiaoKhach], [MienPhiHoan], [MaPhanLoaiHang], [SoTienCOD], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [ThoiGianTao])
    VALUES (N'DH20260006', N'KH002', N'Lê Gia Huy', N'0903666777', N'75 Nguyễn Văn Linh, Quận Hải Châu, Đà Nẵng', N'75 Nguyễn Văn Linh', N'Đà Nẵng', 0.90, 32000, 0.90, 0.90, 0.90, 32000, 32000, N'Không cần xác nhận', 1, 0, 0, N'XL_DEVO', 580000, N'COD', N'Đang chuyển kho', '2026-12-24T17:00:00', '2026-12-21T16:00:00');
GO

-- 3.11 Chi tiết đơn hàng (ChiTietDonHang)
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_DT_01' AND [MaDonHang] = N'DH20260001')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_DT_01', N'DH20260001', 1, N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_DV_01' AND [MaDonHang] = N'DH20260002')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_DV_01', N'DH20260002', 1, N'Bọc chống sốc kỹ');
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_DT_02' AND [MaDonHang] = N'DH20260003')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_DT_02', N'DH20260003', 1, N'Nguyên hộp');
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_TC_01' AND [MaDonHang] = N'DH20260004')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_TC_01', N'DH20260004', 1, N'Nguyên thùng xốp');
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_TH_01' AND [MaDonHang] = N'DH20260005')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_TH_01', N'DH20260005', 1, N'Đóng túi niêm phong');
IF NOT EXISTS (SELECT 1 FROM [ChiTietDonHang] WHERE [MaHangHoa] = N'HH_DV_02' AND [MaDonHang] = N'DH20260006')
    INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa]) VALUES (N'HH_DV_02', N'DH20260006', 1, N'Đóng thùng chống sốc');
GO

-- 3.12 Kiểm định, Nhập kho & Tồn kho (KiemDinhHang, NhapKho, TonKho)
IF NOT EXISTS (SELECT 1 FROM [KiemDinhHang] WHERE [MaKiemDinh] = N'KD20260001')
    INSERT INTO [KiemDinhHang] ([MaKiemDinh], [MaDonHang], [MaNhanVien], [MaKhoHang], [MaPhanLoaiHang], [SoKien], [KhoiLuong], [KetQua], [BaoBi], [TinhTrang], [GhiChu], [LuuYXuLy], [DaGiuHang], [PhienBan], [ThoiGian], [PhiChinhThuc])
    VALUES (N'KD20260001', N'DH20260003', N'NV001', N'K01', N'XL_GIATRI', 1, 1.96, N'Đạt', N'Nguyên vẹn', N'Bình thường', N'Đủ kiện, đúng khối lượng khai báo', N'Hàng giá trị cao, bàn giao tận tay', 1, 1, '2026-12-22T08:30:00', 28000);
IF NOT EXISTS (SELECT 1 FROM [KiemDinhHang] WHERE [MaKiemDinh] = N'KD20260002')
    INSERT INTO [KiemDinhHang] ([MaKiemDinh], [MaDonHang], [MaNhanVien], [MaKhoHang], [MaPhanLoaiHang], [SoKien], [KhoiLuong], [KetQua], [BaoBi], [TinhTrang], [GhiChu], [LuuYXuLy], [DaGiuHang], [PhienBan], [ThoiGian], [PhiChinhThuc])
    VALUES (N'KD20260002', N'DH20260004', N'NV001', N'K02', N'XL_CONGKENH', 1, 12.50, N'Đạt', N'Nguyên vẹn', N'Bình thường', N'Cân thực tế tăng 2.5kg so với khai báo', N'Chờ khách xác nhận cước phí mới', 1, 1, '2026-12-22T09:20:00', 95000);

IF NOT EXISTS (SELECT 1 FROM [NhapKho] WHERE [MaNhapKho] = N'NK20260001')
    INSERT INTO [NhapKho] ([MaNhapKho], [MaDonHang], [MaKhoHang], [MaNhanVien], [ThoiGianNhap], [ViTriLuuTru], [TrangThaiKho], [KhoiLuongThucTe], [SoLuongKienHang], [TinhTrangDonHang])
    VALUES (N'NK20260001', N'DH20260003', N'K01', N'NV001', '2026-12-22T08:35:00', N'Kệ A1-01', N'Đã nhập kho', 1.96, 1, N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM [NhapKho] WHERE [MaNhapKho] = N'NK20260002')
    INSERT INTO [NhapKho] ([MaNhapKho], [MaDonHang], [MaKhoHang], [MaNhanVien], [ThoiGianNhap], [ViTriLuuTru], [TrangThaiKho], [KhoiLuongThucTe], [SoLuongKienHang], [TinhTrangDonHang])
    VALUES (N'NK20260002', N'DH20260004', N'K02', N'NV001', '2026-12-22T09:25:00', N'Kệ B2-04', N'Chờ xác nhận phí', 12.50, 1, N'Nguyên thùng');

IF NOT EXISTS (SELECT 1 FROM [TonKho] WHERE [MaKhoHang] = N'K01' AND [MaDonHang] = N'DH20260003')
    INSERT INTO [TonKho] ([MaKhoHang], [MaDonHang], [SoLuongKienHang], [KhoiLuongThucTe], [ViTriLuuTru], [TrangThai], [ThoiGianCapNhat])
    VALUES (N'K01', N'DH20260003', 1, 1.96, N'Kệ A1-01', N'Trong kho', '2026-12-22T08:35:00');
IF NOT EXISTS (SELECT 1 FROM [TonKho] WHERE [MaKhoHang] = N'K02' AND [MaDonHang] = N'DH20260004')
    INSERT INTO [TonKho] ([MaKhoHang], [MaDonHang], [SoLuongKienHang], [KhoiLuongThucTe], [ViTriLuuTru], [TrangThai], [ThoiGianCapNhat])
    VALUES (N'K02', N'DH20260004', 1, 12.50, N'Kệ B2-04', N'Tạm giữ', '2026-12-22T09:25:00');
GO

-- 3.13 Đợt giao hàng, Hành trình giao, Xuất kho & Lệnh chuyển kho
IF NOT EXISTS (SELECT 1 FROM [DotGiaoHang] WHERE [MaDotGiaoHang] = N'DOT20260001')
    INSERT INTO [DotGiaoHang] ([MaDotGiaoHang], [MaPhanCongCa], [SoThuTu], [TrangThai], [ThoiGianMo], [ThoiGianXuatPhat], [ThoiGianDong])
    VALUES (N'DOT20260001', N'PCC001', 1, N'Đã đóng', '2026-12-20T08:00:00', '2026-12-20T08:30:00', '2026-12-20T12:00:00');
IF NOT EXISTS (SELECT 1 FROM [DotGiaoHang] WHERE [MaDotGiaoHang] = N'DOT20260002')
    INSERT INTO [DotGiaoHang] ([MaDotGiaoHang], [MaPhanCongCa], [SoThuTu], [TrangThai], [ThoiGianMo], [ThoiGianXuatPhat], [ThoiGianDong])
    VALUES (N'DOT20260002', N'PCC002', 1, N'Đang giao', '2026-12-22T08:05:00', '2026-12-22T08:40:00', NULL);

IF NOT EXISTS (SELECT 1 FROM [HanhTrinhDonHang] WHERE [MaHanhTrinh] = N'HT20260001')
    INSERT INTO [HanhTrinhDonHang] ([MaHanhTrinh], [LoaiNhiemVu], [LanGiao], [NguoiNhanThucTe], [MaDonHang], [MaNhanVien], [MaDotGiaoHang], [MaTuyen], [ThoiGianTiepNhan], [ThoiGianNhanHang], [SoKienThucNhan], [ThoiGianHoanThanh], [TrangThai], [ViTriHienTai])
    VALUES (N'HT20260001', N'GiaoKhach', 1, N'Trần Quốc Bảo', N'DH20260001', N'NV002', N'DOT20260001', N'TG01', '2026-12-20T08:10:00', '2026-12-20T08:20:00', 1, '2026-12-20T10:30:00', N'Giao hàng thành công', N'123 Lê Lợi, Quận 1, TP. Hồ Chí Minh');
IF NOT EXISTS (SELECT 1 FROM [HanhTrinhDonHang] WHERE [MaHanhTrinh] = N'HT20260002')
    INSERT INTO [HanhTrinhDonHang] ([MaHanhTrinh], [LoaiNhiemVu], [LanGiao], [MaDonHang], [MaNhanVien], [MaDotGiaoHang], [MaTuyen], [ThoiGianTiepNhan], [ThoiGianNhanHang], [SoKienThucNhan], [TrangThai], [ViTriHienTai])
    VALUES (N'HT20260002', N'GiaoKhach', 1, N'DH20260002', N'NV002', N'DOT20260002', N'TG01', '2026-12-22T08:15:00', '2026-12-22T08:30:00', 1, N'Đang giao', N'Khu vực Quận 1, TP. Hồ Chí Minh');

IF NOT EXISTS (SELECT 1 FROM [XuatKho] WHERE [MaXuatKho] = N'XK20260001')
    INSERT INTO [XuatKho] ([MaXuatKho], [GhiChu], [MaDonHang], [MaKhoHang], [MaNhanVien], [MaHanhTrinh], [MaLenhChuyen], [ThoiGianXuat], [SoLuongKienHang], [TrangThai])
    VALUES (N'XK20260001', N'Xuất kho bàn giao Shipper đợt 1', N'DH20260002', N'K01', N'NV001', N'HT20260002', NULL, '2026-12-22T08:25:00', 1, N'Đã bàn giao');

IF NOT EXISTS (SELECT 1 FROM [LenhChuyenKho] WHERE [MaLenhChuyen] = N'LCK20260001')
    INSERT INTO [LenhChuyenKho] ([MaLenhChuyen], [MaDonHang], [MaKhoNguon], [MaKhoDich], [MaShipperLienKho], [MaPhanCongCa], [MaNguoiTao], [SoThuTuChang], [ThoiGianTao], [TrangThai], [GhiChu], [SoKienXuat], [ThoiGianXuatKho], [MaNguoiXuatKho])
    VALUES (N'LCK20260001', N'DH20260006', N'K01', N'K03', N'NV004', N'PCC002', N'NV001', 1, '2026-12-21T16:30:00', N'Đang vận chuyển', N'Trung chuyển chặng TP. HCM -> Đà Nẵng', 1, '2026-12-21T17:00:00', N'NV001');
GO

-- 3.14 Thanh toán COD & Nhật ký hệ thống (ThanhToan, NhatKyHeThong)
IF NOT EXISTS (SELECT 1 FROM [ThanhToan] WHERE [MaThanhToan] = N'TT20260001')
    INSERT INTO [ThanhToan] ([MaThanhToan], [CodExpected], [CodCollected], [CodJourneyId], [CodRevision], [MaDonHang], [MaShipper], [SoTienThanhToan], [PhuongThucThanhToan], [ThoiGianThanhToan], [TrangThaiThanhToan])
    VALUES (N'TT20260001', 1500000, 1500000, N'HT20260001', 1, N'DH20260001', N'NV002', 1500000, N'COD', '2026-12-20T10:30:00', N'Shipper đã thu');

IF NOT EXISTS (SELECT 1 FROM [NhatKyHeThong] WHERE [MaNhatKy] = N'NKHT0001')
    INSERT INTO [NhatKyHeThong] ([MaNhatKy], [MaNhanVien], [HanhDong], [DuLieuTacDong], [ThoiGian])
    VALUES (N'NKHT0001', N'NV001', N'Khởi tạo dữ liệu hệ thống', N'Danh mục 8 kho, 5 tuyến, 6 đơn hàng mẫu', '2026-12-22T08:00:00');
IF NOT EXISTS (SELECT 1 FROM [NhatKyHeThong] WHERE [MaNhatKy] = N'NKHT0002')
    INSERT INTO [NhatKyHeThong] ([MaNhatKy], [MaNhanVien], [HanhDong], [DuLieuTacDong], [ThoiGian])
    VALUES (N'NKHT0002', N'NV001', N'Kiểm định & nhập kho', N'DH20260003 (K01), DH20260004 (K02)', '2026-12-22T09:25:00');
GO
