SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- 1. TẠO CƠ SỞ DỮ LIỆU MỚI NẾU CHƯA TỒN TẠI
IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = N'SDMS_DB')
BEGIN
    CREATE DATABASE [SDMS_DB];
END;
GO

USE [SDMS_DB];
GO

-- 2. DỌN DẸP TOÀN BỘ BẢNG CŨ NẾU CÓ (Theo thứ tự khóa ngoại từ chi tiết đến bảng cha)
BEGIN TRANSACTION;

IF OBJECT_ID(N'[PhanCongCa]', N'U') IS NOT NULL DROP TABLE [PhanCongCa];
IF OBJECT_ID(N'[PhanCongTuyen]', N'U') IS NOT NULL DROP TABLE [PhanCongTuyen];
IF OBJECT_ID(N'[CaLamViec]', N'U') IS NOT NULL DROP TABLE [CaLamViec];
IF OBJECT_ID(N'[TuyenGiao]', N'U') IS NOT NULL DROP TABLE [TuyenGiao];
IF OBJECT_ID(N'[NhatKyHeThong]', N'U') IS NOT NULL DROP TABLE [NhatKyHeThong];
IF OBJECT_ID(N'[ThanhToan]', N'U') IS NOT NULL DROP TABLE [ThanhToan];
IF OBJECT_ID(N'[HanhTrinhDonHang]', N'U') IS NOT NULL DROP TABLE [HanhTrinhDonHang];
IF OBJECT_ID(N'[NhapKho]', N'U') IS NOT NULL DROP TABLE [NhapKho];
IF OBJECT_ID(N'[ChiTietDonHang]', N'U') IS NOT NULL DROP TABLE [ChiTietDonHang];
IF OBJECT_ID(N'[DonHang]', N'U') IS NOT NULL DROP TABLE [DonHang];
IF OBJECT_ID(N'[KhoHang]', N'U') IS NOT NULL DROP TABLE [KhoHang];
IF OBJECT_ID(N'[NhanVien]', N'U') IS NOT NULL DROP TABLE [NhanVien];
IF OBJECT_ID(N'[KhachHang]', N'U') IS NOT NULL DROP TABLE [KhachHang];
IF OBJECT_ID(N'[HangHoa]', N'U') IS NOT NULL DROP TABLE [HangHoa];
IF OBJECT_ID(N'[NhomHang]', N'U') IS NOT NULL DROP TABLE [NhomHang];

-- Dọn dẹp các bảng phụ của Identity
IF OBJECT_ID(N'[NguoiDung_Token]', N'U') IS NOT NULL DROP TABLE [NguoiDung_Token];
IF OBJECT_ID(N'[NguoiDung_DangNhap]', N'U') IS NOT NULL DROP TABLE [NguoiDung_DangNhap];
IF OBJECT_ID(N'[NguoiDung_Claim]', N'U') IS NOT NULL DROP TABLE [NguoiDung_Claim];
IF OBJECT_ID(N'[VaiTro_Claim]', N'U') IS NOT NULL DROP TABLE [VaiTro_Claim];
IF OBJECT_ID(N'[NguoiDung_VaiTro]', N'U') IS NOT NULL DROP TABLE [NguoiDung_VaiTro];
IF OBJECT_ID(N'[NguoiDung]', N'U') IS NOT NULL DROP TABLE [NguoiDung];
IF OBJECT_ID(N'[VaiTro]', N'U') IS NOT NULL DROP TABLE [VaiTro];

IF OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NOT NULL DROP TABLE [__EFMigrationsHistory];

COMMIT;
GO

-- 3. TẠO CÁC BẢNG LƯU TRỮ VÀ RÀNG BUỘC KỸ THUẬT (DDL)
BEGIN TRANSACTION;

-- A. Các bảng cấu trúc phân quyền tài khoản (ASP.NET Core Identity Việt hóa)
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

CREATE TABLE [VaiTro] (
    [MaVaiTro] nvarchar(450) NOT NULL,
    [TenVaiTro] nvarchar(256) NULL,
    [TenVaiTroChuanHoa] nvarchar(256) NULL,
    [DauDongThoi] nvarchar(max) NULL,
    CONSTRAINT [PK_VaiTro] PRIMARY KEY ([MaVaiTro])
);

CREATE TABLE [NguoiDung_VaiTro] (
    [UserId] nvarchar(450) NOT NULL,
    [RoleId] nvarchar(450) NOT NULL,
    CONSTRAINT [PK_NguoiDung_VaiTro] PRIMARY KEY ([UserId], [RoleId]),
    CONSTRAINT [FK_NguoiDung_VaiTro_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE,
    CONSTRAINT [FK_NguoiDung_VaiTro_VaiTro_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [VaiTro] ([MaVaiTro]) ON DELETE CASCADE
);

CREATE TABLE [NguoiDung_Claim] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [UserId] nvarchar(450) NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_NguoiDung_Claim] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_NguoiDung_Claim_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);

CREATE TABLE [VaiTro_Claim] (
    [Id] int IDENTITY(1,1) NOT NULL,
    [RoleId] nvarchar(450) NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_VaiTro_Claim] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VaiTro_Claim_VaiTro_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [VaiTro] ([MaVaiTro]) ON DELETE CASCADE
);

CREATE TABLE [NguoiDung_DangNhap] (
    [LoginProvider] nvarchar(450) NOT NULL,
    [ProviderKey] nvarchar(450) NOT NULL,
    [ProviderDisplayName] nvarchar(max) NULL,
    [UserId] nvarchar(450) NOT NULL,
    CONSTRAINT [PK_NguoiDung_DangNhap] PRIMARY KEY ([LoginProvider], [ProviderKey]),
    CONSTRAINT [FK_NguoiDung_DangNhap_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);

CREATE TABLE [NguoiDung_Token] (
    [UserId] nvarchar(450) NOT NULL,
    [LoginProvider] nvarchar(450) NOT NULL,
    [Name] nvarchar(450) NOT NULL,
    [Value] nvarchar(max) NULL,
    CONSTRAINT [PK_NguoiDung_Token] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
    CONSTRAINT [FK_NguoiDung_Token_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE CASCADE
);

-- B. Bảng Nhóm hàng & Hàng hóa
CREATE TABLE [NhomHang] (
    [MaNhomHang] nvarchar(20) NOT NULL,
    [TenNhomHang] nvarchar(100) NOT NULL,
    [MoTa] nvarchar(200) NULL,
    CONSTRAINT [PK_NhomHang] PRIMARY KEY ([MaNhomHang])
);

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

-- C. Bảng Khách hàng & Nhân viên
CREATE TABLE [KhachHang] (
    [MaKhachHang] nvarchar(20) NOT NULL,
    [HoTen] nvarchar(100) NOT NULL,
    [SoDienThoai] nvarchar(15) NOT NULL,
    [DiaChi] nvarchar(255) NULL,
    [Email] nvarchar(100) NULL,
    [UserId] nvarchar(450) NULL,
    CONSTRAINT [PK_KhachHang] PRIMARY KEY ([MaKhachHang]),
    CONSTRAINT [FK_KhachHang_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE SET NULL
);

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
    [MatKhau] nvarchar(255) NOT NULL DEFAULT N'123456',
    [UserId] nvarchar(450) NULL,
    CONSTRAINT [PK_NhanVien] PRIMARY KEY ([MaNhanVien]),
    CONSTRAINT [FK_NhanVien_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE SET NULL
);

-- D. Bảng Kho bãi
CREATE TABLE [KhoHang] (
    [MaKhoHang] nvarchar(20) NOT NULL,
    [TenKho] nvarchar(100) NOT NULL,
    [DiaChiKho] nvarchar(255) NULL,
    [DienTichKho] decimal(10,2) NOT NULL,
    [SucChuaKho] int NOT NULL,
    [TrangThai] nvarchar(50) NOT NULL DEFAULT N'Hoạt động',
    CONSTRAINT [PK_KhoHang] PRIMARY KEY ([MaKhoHang])
);

-- E. Bảng Đơn hàng & Chi tiết Đơn hàng
CREATE TABLE [DonHang] (
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhachHang] nvarchar(20) NOT NULL,
    [TenNguoiNhan] nvarchar(100) NOT NULL,
    [SoDienThoaiNguoiNhan] nvarchar(15) NOT NULL,
    [DiaChiNguoiNhan] nvarchar(255) NULL,
    [TongKhoiLuong] decimal(10,2) NOT NULL,
    [PhiGiaoHang] decimal(18,2) NOT NULL,
    [HinhThucThanhToan] nvarchar(50) NULL,
    [TrangThaiDonHang] nvarchar(50) NOT NULL DEFAULT N'Mới tạo',
    [NgayGiaoDuKien] datetime2 NULL,
    [NgayHoanThanh] datetime2 NULL,
    [ThoiGianTao] datetime2 NOT NULL DEFAULT GETDATE(),
    CONSTRAINT [PK_DonHang] PRIMARY KEY ([MaDonHang]),
    CONSTRAINT [FK_DonHang_KhachHang_MaKhachHang] FOREIGN KEY ([MaKhachHang]) REFERENCES [KhachHang] ([MaKhachHang]) ON DELETE CASCADE
);

CREATE TABLE [ChiTietDonHang] (
    [MaHangHoa] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [SoLuong] int NOT NULL,
    [TinhTrangHangHoa] nvarchar(255) NULL,
    CONSTRAINT [PK_ChiTietDonHang] PRIMARY KEY ([MaHangHoa], [MaDonHang]),
    CONSTRAINT [FK_ChiTietDonHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE CASCADE,
    CONSTRAINT [FK_ChiTietDonHang_HangHoa_MaHangHoa] FOREIGN KEY ([MaHangHoa]) REFERENCES [HangHoa] ([MaHangHoa]) ON DELETE CASCADE
);

-- F. Bảng Nhập kho kiểm định
CREATE TABLE [NhapKho] (
    [MaNhapKho] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [ThoiGianNhap] datetime2 NOT NULL DEFAULT GETDATE(),
    [ViTriLuuTru] nvarchar(100) NULL,
    [TrangThaiKho] nvarchar(100) NULL,
    [KhoiLuongThucTe] decimal(10,2) NULL,
    [SoLuongKienHang] int NULL,
    [TinhTrangDonHang] nvarchar(255) NULL,
    CONSTRAINT [PK_NhapKho] PRIMARY KEY ([MaNhapKho]),
    CONSTRAINT [FK_NhapKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_NhapKho_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE CASCADE,
    CONSTRAINT [FK_NhapKho_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);

-- G. Bảng Hành trình vận chuyển
CREATE TABLE [HanhTrinhDonHang] (
    [MaHanhTrinh] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [ThoiGianTiepNhan] datetime2 NOT NULL DEFAULT GETDATE(),
    [ThoiGianHoanThanh] datetime2 NULL,
    [TrangThai] nvarchar(50) NOT NULL DEFAULT N'Chờ shipper lấy',
    [ViTriHienTai] nvarchar(255) NULL,
    [LyDoThatBai] nvarchar(255) NULL,
    [HinhAnhThucTe] nvarchar(255) NULL,
    CONSTRAINT [PK_HanhTrinhDonHang] PRIMARY KEY ([MaHanhTrinh]),
    CONSTRAINT [FK_HanhTrinhDonHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HanhTrinhDonHang_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);

-- H. Bảng Thanh toán (COD/Banking)
CREATE TABLE [ThanhToan] (
    [MaThanhToan] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaShipper] nvarchar(20) NULL,
    [SoTienThanhToan] decimal(18,2) NOT NULL,
    [PhuongThucThanhToan] nvarchar(50) NULL,
    [ThoiGianThanhToan] datetime2 NOT NULL DEFAULT GETDATE(),
    [TrangThaiThanhToan] nvarchar(50) NULL,
    CONSTRAINT [PK_ThanhToan] PRIMARY KEY ([MaThanhToan]),
    CONSTRAINT [FK_ThanhToan_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION
);

-- I. Bảng Nhật ký hệ thống (Audit Logs)
CREATE TABLE [NhatKyHeThong] (
    [MaNhatKy] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [HanhDong] nvarchar(100) NOT NULL,
    [DuLieuTacDong] nvarchar(100) NULL,
    [ThoiGian] datetime2 NOT NULL DEFAULT GETDATE(),
    CONSTRAINT [PK_NhatKyHeThong] PRIMARY KEY ([MaNhatKy]),
    CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);

-- J. Bảng Tuyến giao & Phân công tuyến
CREATE TABLE [TuyenGiao] (
    [MaTuyen] nvarchar(20) NOT NULL,
    [TenTuyen] nvarchar(100) NOT NULL,
    [KhuVuc] nvarchar(100) NOT NULL,
    [MoTa] nvarchar(255) NULL,
    CONSTRAINT [PK_TuyenGiao] PRIMARY KEY ([MaTuyen])
);

CREATE TABLE [PhanCongTuyen] (
    [MaPhanCongTuyen] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaTuyen] nvarchar(20) NOT NULL,
    [NgayBatDau] datetime2 NOT NULL DEFAULT GETDATE(),
    [NgayKetThuc] datetime2 NULL,
    CONSTRAINT [PK_PhanCongTuyen] PRIMARY KEY ([MaPhanCongTuyen]),
    CONSTRAINT [FK_PhanCongTuyen_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE,
    CONSTRAINT [FK_PhanCongTuyen_TuyenGiao_MaTuyen] FOREIGN KEY ([MaTuyen]) REFERENCES [TuyenGiao] ([MaTuyen]) ON DELETE CASCADE
);

-- K. Bảng Ca làm việc & Điểm danh
CREATE TABLE [CaLamViec] (
    [MaCa] nvarchar(20) NOT NULL,
    [TenCa] nvarchar(100) NOT NULL,
    [GioBatDau] datetime2 NOT NULL,
    [GioKetThuc] datetime2 NOT NULL,
    CONSTRAINT [PK_CaLamViec] PRIMARY KEY ([MaCa])
);

CREATE TABLE [PhanCongCa] (
    [MaPhanCongCa] nvarchar(20) NOT NULL,
    [MaCa] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [NgayLam] datetime2 NOT NULL,
    [TrangThai] nvarchar(100) NOT NULL,
    [GioVaoThucTe] datetime2 NULL,
    CONSTRAINT [PK_PhanCongCa] PRIMARY KEY ([MaPhanCongCa]),
    CONSTRAINT [FK_PhanCongCa_CaLamViec_MaCa] FOREIGN KEY ([MaCa]) REFERENCES [CaLamViec] ([MaCa]) ON DELETE CASCADE,
    CONSTRAINT [FK_PhanCongCa_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE CASCADE
);

-- L. EF Migrations History
CREATE TABLE [__EFMigrationsHistory] (
    [MigrationId] nvarchar(150) NOT NULL,
    [ProductVersion] nvarchar(32) NOT NULL,
    CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
);

COMMIT;
GO

-- 4. TẠO CÁC CHỈ MỤC (INDEXES) ĐỂ TỐI ƯU HÓA TRUY VẤN
BEGIN TRANSACTION;

CREATE UNIQUE INDEX [UserNameIndex] ON [NguoiDung] ([TenDangNhapChuanHoa]) WHERE [TenDangNhapChuanHoa] IS NOT NULL;
CREATE INDEX [EmailIndex] ON [NguoiDung] ([EmailChuanHoa]);
CREATE UNIQUE INDEX [RoleNameIndex] ON [VaiTro] ([TenVaiTroChuanHoa]) WHERE [TenVaiTroChuanHoa] IS NOT NULL;

CREATE INDEX [IX_NguoiDung_VaiTro_RoleId] ON [NguoiDung_VaiTro] ([RoleId]);
CREATE INDEX [IX_NguoiDung_Claim_UserId] ON [NguoiDung_Claim] ([UserId]);
CREATE INDEX [IX_VaiTro_Claim_RoleId] ON [VaiTro_Claim] ([RoleId]);
CREATE INDEX [IX_NguoiDung_DangNhap_UserId] ON [NguoiDung_DangNhap] ([UserId]);

CREATE INDEX [IX_KhachHang_UserId] ON [KhachHang] ([UserId]);
CREATE INDEX [IX_NhanVien_UserId] ON [NhanVien] ([UserId]);
CREATE INDEX [IX_HangHoa_MaNhomHang] ON [HangHoa] ([MaNhomHang]);
CREATE INDEX [IX_DonHang_MaKhachHang] ON [DonHang] ([MaKhachHang]);
CREATE INDEX [IX_ChiTietDonHang_MaDonHang] ON [ChiTietDonHang] ([MaDonHang]);

CREATE INDEX [IX_NhapKho_MaDonHang] ON [NhapKho] ([MaDonHang]);
CREATE INDEX [IX_NhapKho_MaKhoHang] ON [NhapKho] ([MaKhoHang]);
CREATE INDEX [IX_NhapKho_MaNhanVien] ON [NhapKho] ([MaNhanVien]);

CREATE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]);
CREATE INDEX [IX_HanhTrinhDonHang_MaNhanVien] ON [HanhTrinhDonHang] ([MaNhanVien]);

CREATE INDEX [IX_ThanhToan_MaDonHang] ON [ThanhToan] ([MaDonHang]);
CREATE INDEX [IX_NhatKyHeThong_MaNhanVien] ON [NhatKyHeThong] ([MaNhanVien]);

CREATE INDEX [IX_PhanCongTuyen_MaNhanVien] ON [PhanCongTuyen] ([MaNhanVien]);
CREATE INDEX [IX_PhanCongTuyen_MaTuyen] ON [PhanCongTuyen] ([MaTuyen]);
CREATE INDEX [IX_PhanCongCa_MaCa] ON [PhanCongCa] ([MaCa]);
CREATE INDEX [IX_PhanCongCa_MaNhanVien] ON [PhanCongCa] ([MaNhanVien]);

COMMIT;
GO


-- 5. CHÈN DỮ LIỆU SEED KIỂM THỬ BAN ĐẦU ĐẦY ĐỦ VÀ PHONG PHÚ (DML)
BEGIN TRANSACTION;

-- A. Seed các vai trò cốt lõi trong hệ thống (VaiTro)
INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
VALUES 
('admin-role-id', 'Admin', 'ADMIN', NEWID()),
('warehouse-role-id', 'WarehouseStaff', 'WAREHOUSESTAFF', NEWID()),
('shipper-role-id', 'Shipper', 'SHIPPER', NEWID()),
('customer-role-id', 'Customer', 'CUSTOMER', NEWID());

-- Mật khẩu mã hóa cho chuỗi 'Admin@123' mặc định
DECLARE @DefaultPasswordHash nvarchar(max) = 'AQAAAAIAAYagAAAAEG3g1H5qR+w1cTqI4lA5gO0h/8nQ+Z1p/0gA5rB7o4W/3kF6g9z5gG9g+u0G9g==';

-- B. Seed các tài khoản người dùng mẫu (NguoiDung)
INSERT INTO [NguoiDung] (
    [MaNguoiDung], [TenDangNhap], [TenDangNhapChuanHoa], [Email], [EmailChuanHoa], 
    [XacNhanEmail], [MatKhauHash], [DauBanMat], [DauDongThoi], [SoDienThoai], 
    [XacNhanSoDienThoai], [KichHoatHaiLop], [ThoiGianKhoa], [ChoPhepKhoa], [SoLanDangNhapSai],
    [HoTen], [DiaChi]
)
VALUES 
('admin-test-id', 'admin@sdms.com', 'ADMIN@SDMS.COM', 'admin@sdms.com', 'ADMIN@SDMS.COM', 1, @DefaultPasswordHash, NEWID(), NEWID(), '0900000001', 1, 0, NULL, 1, 0, N'System Administrator', N'Văn phòng Ocean Tech, TP. HCM'),
('warehouse-staff-id-01', 'warehouse@sdms.com', 'WAREHOUSE@SDMS.COM', 'warehouse@sdms.com', 'WAREHOUSE@SDMS.COM', 1, @DefaultPasswordHash, NEWID(), NEWID(), '0933333333', 1, 0, NULL, 1, 0, N'Phạm Thị Thủ Kho', N'456 Võ Văn Tần, Quận 3, TP. HCM'),
('shipper-test-id', 'shipper@sdms.com', 'SHIPPER@SDMS.COM', 'shipper@sdms.com', 'SHIPPER@SDMS.COM', 1, @DefaultPasswordHash, NEWID(), NEWID(), '0987654321', 1, 0, NULL, 1, 0, N'Nguyễn Văn Shipper', N'123 Nguyễn Huệ, Quận 1, TP. HCM'),
('shipper-staff-id-02', 'shipper2@sdms.com', 'SHIPPER2@SDMS.COM', 'shipper2@sdms.com', 'SHIPPER2@SDMS.COM', 1, @DefaultPasswordHash, NEWID(), NEWID(), '0922222222', 1, 0, NULL, 1, 0, N'Trần Văn Bưu Tá', N'789 Cách Mạng Tháng 8, Quận 10, TP. HCM'),
('customer-test-id', 'customer@sdms.com', 'CUSTOMER@SDMS.COM', 'customer@sdms.com', 'CUSTOMER@SDMS.COM', 1, @DefaultPasswordHash, NEWID(), NEWID(), '0909090909', 1, 0, NULL, 1, 0, N'Lê Thị Khách Hàng', N'78 Lê Lợi, Quận 1, TP. HCM');

-- C. Gán vai trò tài khoản người dùng (NguoiDung_VaiTro)
INSERT INTO [NguoiDung_VaiTro] ([UserId], [RoleId])
VALUES 
('admin-test-id', 'admin-role-id'),
('warehouse-staff-id-01', 'warehouse-role-id'),
('shipper-test-id', 'shipper-role-id'),
('shipper-staff-id-02', 'shipper-role-id'),
('customer-test-id', 'customer-role-id');

-- D. Tạo hồ sơ Nhân viên (NhanVien)
INSERT INTO [NhanVien] (
    [MaNhanVien], [HoTen], [GioiTinh], [NgaySinh], [ChucVu], 
    [SoDienThoai], [DiaChi], [Email], [TrangThaiLamViec], [MatKhau], [UserId]
)
VALUES 
('NV001', N'System Administrator', N'Nam', '1990-01-01', 'Admin', '0900000001', N'Văn phòng Ocean Tech, TP. HCM', 'admin@sdms.com', N'Đang làm việc', 'Admin@123', 'admin-test-id'),
('NV_WAREHOUSE_01', N'Phạm Thị Thủ Kho', N'Nữ', '1992-08-20', 'WarehouseStaff', '0933333333', N'456 Võ Văn Tần, Quận 3, TP. HCM', 'warehouse@sdms.com', N'Đang làm việc', 'Admin@123', 'warehouse-staff-id-01'),
('NV_SHIPPER_TEST', N'Nguyễn Văn Shipper', N'Nam', '1995-05-15', 'Shipper', '0987654321', N'123 Nguyễn Huệ, Quận 1, TP. HCM', 'shipper@sdms.com', N'Đang làm việc', 'Admin@123', 'shipper-test-id'),
('NV_SHIPPER_02', N'Trần Văn Bưu Tá', N'Nam', '1997-11-02', 'Shipper', '0922222222', N'789 Cách Mạng Tháng 8, Quận 10, TP. HCM', 'shipper2@sdms.com', N'Đang làm việc', 'Admin@123', 'shipper-staff-id-02');

-- E. Tạo danh sách Khách hàng kiểm thử (KhachHang)
INSERT INTO [KhachHang] ([MaKhachHang], [HoTen], [SoDienThoai], [DiaChi], [Email], [UserId])
VALUES 
('KH_TEST_01', N'Lê Thị Khách Hàng', '0909090909', N'Quận 1, TP. HCM', 'customer@sdms.com', 'customer-test-id'),
('KH_TEST_02', N'Nguyễn Văn An', '0901234567', N'22 Hàng Tre, Hoàn Kiếm, Hà Nội', 'an.nguyen@gmail.com', NULL),
('KH_TEST_03', N'Trần Thị Bình', '0902345678', N'120 Hai Bà Trưng, Quận 1, TP. HCM', 'binh.tran@gmail.com', NULL),
('KH_TEST_04', N'Lê Văn Cường', '0903456789', N'34 Nguyễn Thị Minh Khai, Quận 3, TP. HCM', 'cuong.le@gmail.com', NULL);

-- F. Tạo kho bãi trung chuyển (KhoHang)
INSERT INTO [KhoHang] ([MaKhoHang], [TenKho], [DiaChiKho], [DienTichKho], [SucChuaKho], [TrangThai])
VALUES 
('K01', N'Kho Quận 1', N'Quận 1, TP. HCM', 1000.00, 5000, N'Hoạt động'),
('K02', N'Kho Trung Chuyển Miền Bắc', N'Hà Nội', 4500.00, 9000, N'Hoạt động');

-- G. Tạo các Nhóm hàng phân loại (NhomHang)
INSERT INTO [NhomHang] ([MaNhomHang], [TenNhomHang], [MoTa])
VALUES 
('DT', N'Điện tử', N'Điện thoại, máy tính, phụ kiện công nghệ'),
('DV', N'Dễ vỡ', N'Gốm sứ, thủy tinh, vật liệu mỹ nghệ'),
('TC', N'Cồng kềnh', N'Tủ lạnh, máy giặt, đồ nội thất lớn');

-- H. Tạo danh sách các Hàng hóa cụ thể (HangHoa)
INSERT INTO [HangHoa] ([MaHangHoa], [MaNhomHang], [TenHangHoa], [DonViTinh], [KhoiLuong], [KichThuoc], [MoTaChiTiet])
VALUES 
('HH_TEST_01', 'DT', N'iPhone 15 Pro Max', N'Cái', 0.25, '15x8x1 cm', N'Điện thoại thông minh Apple'),
('HH_TEST_02', 'DT', N'Laptop Dell XPS 13', N'Cái', 1.80, '30x20x2 cm', N'Máy tính xách tay văn phòng cao cấp'),
('HH_TEST_03', 'DV', N'Bộ Ly Thủy Tinh (6 cái)', N'Hộp', 0.60, '25x15x10 cm', N'Sản phẩm thủy tinh dễ vỡ'),
('HH_TEST_04', 'TC', N'Tủ Lạnh LG Smart Inverter', N'Cái', 75.00, '180x80x75 cm', N'Thiết bị gia dụng bảo quản lạnh');

-- I. Thiết lập Tuyến đường giao hàng địa lý (TuyenGiao)
INSERT INTO [TuyenGiao] ([MaTuyen], [TenTuyen], [KhuVuc], [MoTa])
VALUES 
('TG_Q1', N'Quận 1', N'TP. Hồ Chí Minh', N'Tuyến giao bưu cục Quận 1 - Trung tâm tài chính'),
('TG_Q3', N'Quận 3', N'TP. Hồ Chí Minh', N'Tuyến giao bưu cục Quận 3 - Nội thành'),
('TG_HN_DD', N'Đống Đa', N'Hà Nội', N'Tuyến bưu cục Hà Nội quận Đống Đa');

-- J. Phân công Tuyến vận hành cho shipper (PhanCongTuyen)
INSERT INTO [PhanCongTuyen] ([MaPhanCongTuyen], [MaNhanVien], [MaTuyen], [NgayBatDau], [NgayKetThuc])
VALUES 
('PCT_TEST_01', 'NV_SHIPPER_TEST', 'TG_Q1', GETDATE(), DATEADD(year, 1, GETDATE())),
('PCT_TEST_02', 'NV_SHIPPER_02', 'TG_Q3', GETDATE(), DATEADD(year, 1, GETDATE()));

-- K. Tạo Ca làm việc (CaLamViec)
INSERT INTO [CaLamViec] ([MaCa], [TenCa], [GioBatDau], [GioKetThuc])
VALUES 
('CA_SANG', N'Ca Sáng', '2026-05-22 08:00:00', '2026-05-22 12:00:00'),
('CA_CHIEU', N'Ca Chiều', '2026-05-22 13:30:00', '2026-05-22 17:30:00');

-- L. Phân công Ca làm việc cho nhân sự (PhanCongCa)
INSERT INTO [PhanCongCa] ([MaPhanCongCa], [MaCa], [MaNhanVien], [NgayLam], [TrangThai], [GioVaoThucTe])
VALUES 
('PCC_TEST_01', 'CA_SANG', 'NV_SHIPPER_TEST', GETDATE(), N'Đã điểm danh', '2026-05-22 07:55:00'),
('PCC_TEST_02', 'CA_SANG', 'NV_SHIPPER_02', GETDATE(), N'Đã điểm danh', '2026-05-22 07:50:00');

-- M. Tạo Đơn hàng kiểm thử mẫu đa dạng trạng thái (DonHang & ChiTietDonHang)

-- Đơn hàng 1: Chờ shipper lấy hàng (Giao Quận 1)
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_01', 'KH_TEST_01', N'Người nhận Q1', '0911222333', N'78 Lê Lợi, Bến Nghé, Quận 1, TP. HCM',
    0.25, 30000.00, N'COD', N'Chờ shipper lấy hàng', DATEADD(day, 2, GETDATE()), NULL, GETDATE()
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_01', 'DH_TEST_01', 1, N'Mới nguyên seal bọc nilong');

-- Đơn hàng 2: Chờ shipper lấy hàng (Giao Quận 3) - Sai tuyến với shipper 1 nhưng hợp shipper 2
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_02', 'KH_TEST_01', N'Người nhận Q3', '0922333444', N'456 Lê Văn Sỹ, Phường 14, Quận 3, TP. HCM',
    0.25, 35000.00, N'COD', N'Chờ shipper lấy hàng', DATEADD(day, 2, GETDATE()), NULL, GETDATE()
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_01', 'DH_TEST_02', 1, N'Mới nguyên seal');

-- Đơn hàng 3: Giao thành công (Quận 1)
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_03', 'KH_TEST_02', N'Trần Thị Hoàng Yến', '0912233445', N'15 Nguyễn Trãi, Quận 1, TP. HCM',
    1.80, 45000.00, N'COD', N'Giao hàng thành công', DATEADD(day, -1, GETDATE()), GETDATE(), DATEADD(day, -3, GETDATE())
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_02', 'DH_TEST_03', 1, N'Mới nguyên seal, nguyên thùng gỗ');

-- Đơn hàng 4: Giao thành công (Quận 3)
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_04', 'KH_TEST_03', N'Phạm Minh Hoàng', '0913344556', N'789 Điện Biên Phủ, Phường 10, Quận 3, TP. HCM',
    0.60, 30000.00, N'COD', N'Giao hàng thành công', DATEADD(day, -1, GETDATE()), GETDATE(), DATEADD(day, -2, GETDATE())
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_03', 'DH_TEST_04', 1, N'Hộp nguyên vẹn bọc bong bóng xốp');

-- Đơn hàng 5: Giao thất bại
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_05', 'KH_TEST_04', N'Lê Minh Cường', '0914455667', N'12 Mạc Đĩnh Chi, Đa Kao, Quận 1, TP. HCM',
    75.00, 250000.00, N'Chuyển khoản', N'Giao hàng thất bại', DATEADD(day, -1, GETDATE()), GETDATE(), DATEADD(day, -4, GETDATE())
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_04', 'DH_TEST_05', 1, N'Hàng đóng khung chống trầy xước');

-- Đơn hàng 6: Mới tạo (Chờ xử lý kho bãi)
INSERT INTO [DonHang] (
    [MaDonHang], [MaKhachHang], [TenNguoiNhan], [SoDienThoaiNguoiNhan], [DiaChiNguoiNhan], 
    [TongKhoiLuong], [PhiGiaoHang], [HinhThucThanhToan], [TrangThaiDonHang], [NgayGiaoDuKien], [NgayHoanThanh], [ThoiGianTao]
)
VALUES (
    'DH_TEST_06', 'KH_TEST_02', N'Vũ Hoàng Nam', '0915566778', N'45 Hai Bà Trưng, Đa Kao, Quận 1, TP. HCM',
    0.25, 30000.00, N'COD', N'Mới tạo', DATEADD(day, 2, GETDATE()), NULL, GETDATE()
);
INSERT INTO [ChiTietDonHang] ([MaHangHoa], [MaDonHang], [SoLuong], [TinhTrangHangHoa])
VALUES ('HH_TEST_01', 'DH_TEST_06', 1, N'Hộp nguyên vẹn');


-- N. Seed thông tin Nhập kho thực tế (NhapKho)
INSERT INTO [NhapKho] (
    [MaNhapKho], [MaDonHang], [MaKhoHang], [MaNhanVien], [ThoiGianNhap], 
    [ViTriLuuTru], [TrangThaiKho], [KhoiLuongThucTe], [SoLuongKienHang], [TinhTrangDonHang]
)
VALUES 
('NK_TEST_01', 'DH_TEST_01', 'K01', 'NV001', GETDATE(), N'Kệ hàng Quận 1', N'Đã nhập kho', 0.25, 1, N'Nguyên seal hộp'),
('NK_TEST_02', 'DH_TEST_02', 'K01', 'NV001', GETDATE(), N'Kệ hàng Quận 3', N'Đã nhập kho', 0.25, 1, N'Móp nhẹ góc hộp'),
('NK_TEST_03', 'DH_TEST_03', 'K01', 'NV_WAREHOUSE_01', DATEADD(day, -2, GETDATE()), N'Kệ điện tử A-12', N'Đã nhập kho', 1.85, 1, N'Nguyên seal'),
('NK_TEST_04', 'DH_TEST_04', 'K01', 'NV_WAREHOUSE_01', DATEADD(day, -1, GETDATE()), N'Kệ dễ vỡ B-04', N'Đã nhập kho', 0.60, 1, N'Hộp bọc xốp chống shock'),
('NK_TEST_05', 'DH_TEST_05', 'K01', 'NV_WAREHOUSE_01', DATEADD(day, -3, GETDATE()), N'Kệ cồng kềnh C-01', N'Đã nhập kho', 76.50, 1, N'Hơi trầy xước nhẹ');


-- O. Seed thông tin Phân công bưu tá & Hành trình thực tế (HanhTrinhDonHang)
INSERT INTO [HanhTrinhDonHang] (
    [MaHanhTrinh], [MaDonHang], [MaNhanVien], [ThoiGianTiepNhan], [ThoiGianHoanThanh], 
    [TrangThai], [ViTriHienTai], [LyDoThatBai], [HinhAnhThucTe]
)
VALUES 
('HTGH_TEST_01', 'DH_TEST_01', 'NV_SHIPPER_TEST', GETDATE(), NULL, N'Chờ shipper lấy hàng', N'Kho Quận 1', NULL, NULL),
('HTGH_TEST_02', 'DH_TEST_02', 'NV_SHIPPER_TEST', GETDATE(), NULL, N'Chờ shipper lấy hàng', N'Kho Quận 1', NULL, NULL),
('HTGH_TEST_03', 'DH_TEST_03', 'NV_SHIPPER_TEST', DATEADD(day, -1, GETDATE()), GETDATE(), N'Giao hàng thành công', N'15 Nguyễn Trãi, Quận 1, TP. HCM', NULL, N'/images/proof_DH_TEST_03.jpg'),
('HTGH_TEST_04', 'DH_TEST_04', 'NV_SHIPPER_02', DATEADD(day, -1, GETDATE()), GETDATE(), N'Giao hàng thành công', N'789 Điện Biên Phủ, Quận 3, TP. HCM', NULL, N'/images/proof_DH_TEST_04.jpg'),
('HTGH_TEST_05', 'DH_TEST_05', 'NV_SHIPPER_TEST', DATEADD(day, -1, GETDATE()), GETDATE(), N'Giao hàng thất bại', N'12 Mạc Đĩnh Chi, Quận 1, TP. HCM', N'Khách đi công tác hẹn giao lại tuần sau', N'/images/proof_fail_DH_TEST_05.jpg');


-- P. Seed thông tin Thanh toán thực tế của đơn thành công (ThanhToan)
INSERT INTO [ThanhToan] (
    [MaThanhToan], [MaDonHang], [MaShipper], [SoTienThanhToan], [PhuongThucThanhToan], 
    [ThoiGianThanhToan], [TrangThaiThanhToan]
)
VALUES 
('PAY_TEST_03', 'DH_TEST_03', 'NV_SHIPPER_TEST', 25045000.00, N'Tiền mặt (COD)', GETDATE(), N'Đã thu hộ'),
('PAY_TEST_04', 'DH_TEST_04', 'NV_SHIPPER_02', 1230000.00, N'Tiền mặt (COD)', GETDATE(), N'Đã thu hộ');


-- Q. Seed Nhật ký hoạt động mẫu (NhatKyHeThong)
INSERT INTO [NhatKyHeThong] ([MaNhatKy], [HanhDong], [DuLieuTacDong], [ThoiGian], [MaNhanVien])
VALUES 
('LOG_TEST_01', N'Khởi tạo bưu cục bãi', N'Kho Quận 1 (K01)', DATEADD(day, -5, GETDATE()), 'NV001'),
('LOG_TEST_02', N'Tạo tài khoản Shipper mới', N'Nguyễn Văn Shipper (NV_SHIPPER_TEST)', DATEADD(day, -4, GETDATE()), 'NV001'),
('LOG_TEST_03', N'Kiểm định & Nhập kho đơn hàng', N'Nhập kho đơn hàng DH_TEST_03', DATEADD(day, -2, GETDATE()), 'NV_WAREHOUSE_01'),
('LOG_TEST_04', N'Điểm danh ca làm việc', N'Check-in ca sáng Shipper 1', DATEADD(hour, -2, GETDATE()), 'NV_SHIPPER_TEST');

-- R. Insert EF Migrations History record to prevent EF from complaining about outstanding migrations
INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES 
(N'20260514042848_InitialCreate', N'10.0.8'),
(N'20260520004458_VietHoaDatabase', N'10.0.8'),
(N'20260520051631_VietHoaToanBoDatabase', N'10.0.8'),
(N'20260521051534_AddTuyenGiaoAndPhanCongTuyen', N'10.0.8'),
(N'20260522133500_UpgradeDatabaseForNewERD', N'10.0.8'),
(N'20260523000000_AddWarehouseInspectionFields', N'10.0.8');

-- S. Bổ sung dữ liệu seed mở rộng (từ seed_more_data.sql)
-- Bổ sung KhoHang
IF NOT EXISTS (SELECT 1 FROM KhoHang WHERE MaKhoHang = N'K03')
    INSERT INTO KhoHang (MaKhoHang, TenKho, DiaChiKho, DienTichKho, SucChuaKho, TrangThai)
    VALUES (N'K03', N'Kho Quận 7 - Phú Mỹ Hưng', N'18 Nguyễn Lương Bằng, Tân Phú, Quận 7, TP. HCM', 850.0, 4200, N'Hoạt động');

IF NOT EXISTS (SELECT 1 FROM KhoHang WHERE MaKhoHang = N'K04')
    INSERT INTO KhoHang (MaKhoHang, TenKho, DiaChiKho, DienTichKho, SucChuaKho, TrangThai)
    VALUES (N'K04', N'Kho Bình Dương - Thuận An', N'KCN Việt Hương, Thuận An, Bình Dương', 2500.0, 12000, N'Hoạt động');

IF NOT EXISTS (SELECT 1 FROM KhoHang WHERE MaKhoHang = N'K05')
    INSERT INTO KhoHang (MaKhoHang, TenKho, DiaChiKho, DienTichKho, SucChuaKho, TrangThai)
    VALUES (N'K05', N'Kho Hà Nội - Long Biên', N'KCN Đài Tư, Phường Đài Tư, Long Biên, Hà Nội', 1800.0, 8500, N'Hoạt động');

IF NOT EXISTS (SELECT 1 FROM KhoHang WHERE MaKhoHang = N'K06')
    INSERT INTO KhoHang (MaKhoHang, TenKho, DiaChiKho, DienTichKho, SucChuaKho, TrangThai)
    VALUES (N'K06', N'Kho Đà Nẵng - Hải Châu', N'15 Lê Duẩn, Thạch Thang, Hải Châu, Đà Nẵng', 600.0, 3000, N'Bảo trì');

-- Bổ sung NhomHang
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang = N'TP')
    INSERT INTO NhomHang (MaNhomHang, TenNhomHang, MoTa)
    VALUES (N'TP', N'Thực phẩm', N'Hàng thực phẩm khô, đóng gói, không yêu cầu làm lạnh');

IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang = N'MY')
    INSERT INTO NhomHang (MaNhomHang, TenNhomHang, MoTa)
    VALUES (N'MY', N'Mỹ phẩm & Chăm sóc cá nhân', N'Son môi, kem dưỡng, nước hoa, sữa tắm và các sản phẩm làm đẹp');

IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang = N'QA')
    INSERT INTO NhomHang (MaNhomHang, TenNhomHang, MoTa)
    VALUES (N'QA', N'Quần áo & Thời trang', N'Hàng may mặc, giày dép, phụ kiện thời trang');

IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang = N'GS')
    INSERT INTO NhomHang (MaNhomHang, TenNhomHang, MoTa)
    VALUES (N'GS', N'Gia dụng & Nội thất', N'Đồ dùng gia đình, nội thất, dụng cụ bếp');

IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang = N'YT')
    INSERT INTO NhomHang (MaNhomHang, TenNhomHang, MoTa)
    VALUES (N'YT', N'Y tế & Dược phẩm', N'Thiết bị y tế, thuốc, thực phẩm chức năng - cần xử lý đặc biệt');

-- Bổ sung TuyenGiao
IF NOT EXISTS (SELECT 1 FROM TuyenGiao WHERE MaTuyen = N'TG_Q7')
    INSERT INTO TuyenGiao (MaTuyen, TenTuyen, KhuVuc, MoTa)
    VALUES (N'TG_Q7', N'Quận 7', N'TP. Hồ Chí Minh', N'Khu đô thị Phú Mỹ Hưng, đường Nguyễn Lương Bằng, Nguyễn Văn Linh');

IF NOT EXISTS (SELECT 1 FROM TuyenGiao WHERE MaTuyen = N'TG_Q5')
    INSERT INTO TuyenGiao (MaTuyen, TenTuyen, KhuVuc, MoTa)
    VALUES (N'TG_Q5', N'Quận 5', N'TP. Hồ Chí Minh', N'Khu vực Chợ Lớn, Trần Hưng Đạo, Nguyễn Trãi');

IF NOT EXISTS (SELECT 1 FROM TuyenGiao WHERE MaTuyen = N'TG_BD')
    INSERT INTO TuyenGiao (MaTuyen, TenTuyen, KhuVuc, MoTa)
    VALUES (N'TG_BD', N'Bình Dương', N'Bình Dương', N'KCN Việt Hương, các phường Thuận An, Dĩ An');

IF NOT EXISTS (SELECT 1 FROM TuyenGiao WHERE MaTuyen = N'TG_DN')
    INSERT INTO TuyenGiao (MaTuyen, TenTuyen, KhuVuc, MoTa)
    VALUES (N'TG_DN', N'Đà Nẵng', N'Đà Nẵng', N'Trung tâm thành phố Đà Nẵng, quận Hải Châu và Thanh Khê');

IF NOT EXISTS (SELECT 1 FROM TuyenGiao WHERE MaTuyen = N'TG_HN_HK')
    INSERT INTO TuyenGiao (MaTuyen, TenTuyen, KhuVuc, MoTa)
    VALUES (N'TG_HN_HK', N'Hoàn Kiếm', N'Hà Nội', N'Quận Hoàn Kiếm, phố cổ Hà Nội, khu vực trung tâm');

-- Bổ sung CaLamViec
IF NOT EXISTS (SELECT 1 FROM CaLamViec WHERE MaCa = N'CA_TOI')
    INSERT INTO CaLamViec (MaCa, TenCa, GioBatDau, GioKetThuc)
    VALUES (N'CA_TOI', N'Ca Tối', '2026-01-01 17:30:00', '2026-01-01 22:00:00');

IF NOT EXISTS (SELECT 1 FROM CaLamViec WHERE MaCa = N'CA_DEM')
    INSERT INTO CaLamViec (MaCa, TenCa, GioBatDau, GioKetThuc)
    VALUES (N'CA_DEM', N'Ca Đêm', '2026-01-01 22:00:00', '2026-01-02 06:00:00');

-- Bổ sung KhachHang
IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH005')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH005', N'Phạm Thanh Hoa', N'0904567890', N'hoa.pham@gmail.com', N'55 Đinh Tiên Hoàng, Đa Kao, Quận 1, TP. HCM');

IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH006')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH006', N'Nguyễn Minh Tuấn', N'0905678901', N'tuan.nguyen@company.vn', N'102 Hai Bà Trưng, Phường 6, Quận 3, TP. HCM');

IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH007')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH007', N'Trần Thị Thu Hiền', N'0906789012', N'thuhien.tran@outlook.com', N'34 Lê Lợi, Hải Châu, Đà Nẵng');

IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH008')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH008', N'Lê Hoàng Phúc', N'0907890123', N'phuc.le@yahoo.com', N'88 Trần Hưng Đạo, Hoàn Kiếm, Hà Nội');

IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH009')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH009', N'Võ Thị Mỹ Linh', N'0908901234', N'mylinh.vo@gmail.com', N'12 Nguyễn Huệ, Bến Nghé, Quận 1, TP. HCM');

IF NOT EXISTS (SELECT 1 FROM KhachHang WHERE MaKhachHang = N'KH010')
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai, Email, DiaChi)
    VALUES (N'KH010', N'Đặng Quốc Hùng', N'0909012345', N'hung.dang@business.vn', N'45 Cách Mạng Tháng 8, Phường 6, Quận 3, TP. HCM');

-- Bổ sung HangHoa
IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH005')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH005', N'Túi xách da thời trang', 0.45, N'30x20x10 cm', N'QA');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH006')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH006', N'Bộ mỹ phẩm dưỡng da SK-II', 0.80, N'25x20x15 cm', N'MY');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH007')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH007', N'Thực phẩm khô Hải sản sấy', 2.50, N'40x30x20 cm', N'TP');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH008')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH008', N'Đèn LED thông minh Philips Hue', 1.20, N'20x15x10 cm', N'GS');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH009')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH009', N'Giày Sneaker Nike Air Force 1', 1.10, N'35x20x15 cm', N'QA');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH010')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH010', N'Nồi chiên không khí Philips', 5.50, N'38x34x31 cm', N'GS');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH011')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH011', N'Vitamin C 1000mg Nature Made (300 viên)', 0.65, N'15x10x10 cm', N'YT');

IF NOT EXISTS (SELECT 1 FROM HangHoa WHERE MaHangHoa = N'HH012')
    INSERT INTO HangHoa (MaHangHoa, TenHangHoa, KhoiLuong, KichThuoc, MaNhomHang)
    VALUES (N'HH012', N'Đồng hồ Garmin Forerunner 255', 0.30, N'15x12x8 cm', N'DT');

-- Bổ sung DonHang
IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026001')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026001',N'KH_TEST_01',N'Nguyễn Bảo Châu',N'0911111111',N'15 Bùi Thị Xuân, Bến Thành, Quận 1, TP. HCM',0.45,29000,N'COD',N'Mới tạo','2026-05-01 08:30:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026002')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026002',N'KH_TEST_02',N'Trần Hữu Nghĩa',N'0922222222',N'88 Lý Tự Trọng, Bến Nghé, Quận 1, TP. HCM',1.80,35000,N'Đã thanh toán online',N'Mới tạo','2026-05-02 09:15:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026003')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026003',N'KH005',N'Lê Thị Diễm Trinh',N'0933333333',N'22 Võ Văn Tần, Phường 5, Quận 3, TP. HCM',5.50,55000,N'COD',N'Mới tạo','2026-05-02 10:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026004')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026004',N'KH_TEST_03',N'Phạm Quốc Bảo',N'0944444444',N'45 Phan Văn Trị, Phường 10, Bình Thạnh, TP. HCM',0.80,30000,N'COD',N'Chờ shipper lấy hàng','2026-05-05 07:45:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026005')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026005',N'KH006',N'Nguyễn Thị Thu Thảo',N'0955555555',N'110 Đinh Bộ Lĩnh, Phường 26, Bình Thạnh, TP. HCM',2.50,42000,N'Đã thanh toán online',N'Chờ shipper lấy hàng','2026-05-06 08:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026006')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026006',N'KH007',N'Đỗ Minh Khôi',N'0966666666',N'78 Trần Phú, Hải Châu, Đà Nẵng',1.10,48000,N'COD',N'Đã nhập kho','2026-05-07 06:30:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026007')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026007',N'KH008',N'Lý Thị Bảo Ngân',N'0977777777',N'23 Đinh Tiên Hoàng, Hoàn Kiếm, Hà Nội',0.30,150000,N'COD',N'Đã nhập kho','2026-05-08 09:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026008')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026008',N'KH009',N'Võ Hoàng Long',N'0988888888',N'56 Lê Thị Hồng Gấm, Quận 1, TP. HCM',0.65,29000,N'Đã thanh toán online',N'Đã nhập kho','2026-05-09 10:15:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026009')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026009',N'KH010',N'Hồ Sỹ Hùng',N'0999999999',N'12 Phan Chu Trinh, Hoàn Kiếm, Hà Nội',1.20,130000,N'COD',N'Đang giao hàng','2026-05-10 07:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026010')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026010',N'KH_TEST_04',N'Đinh Thùy Dương',N'0900111222',N'99 Nguyễn Cư Trinh, Quận 1, TP. HCM',0.80,35000,N'COD',N'Đang giao hàng','2026-05-11 08:30:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026011')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026011',N'KH005',N'Bùi Thị Lan Anh',N'0900222333',N'67 Lê Hồng Phong, Quận 10, TP. HCM',5.50,45000,N'Đã thanh toán online',N'Đang giao hàng','2026-05-12 09:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026012')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026012',N'KH006',N'Chu Thị Ngọc Bích',N'0900333444',N'34 Đinh Lễ, Hoàn Kiếm, Hà Nội',0.45,120000,N'COD',N'Giao hàng thành công','2026-05-13 07:30:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026013')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026013',N'KH007',N'Phan Trung Hiếu',N'0900444555',N'190 Nguyễn Tri Phương, Quận 5, TP. HCM',1.10,35000,N'COD',N'Giao hàng thành công','2026-05-14 08:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026014')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026014',N'KH008',N'Dương Thị Huyền My',N'0900555666',N'28 Trần Quý Cáp, Bình Thạnh, TP. HCM',2.50,38000,N'Đã thanh toán online',N'Giao hàng thành công','2026-05-14 09:30:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026015')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026015',N'KH009',N'Lưu Bá Hải',N'0900666777',N'55 Lý Thường Kiệt, Hoàn Kiếm, Hà Nội',0.30,100000,N'COD',N'Giao hàng thành công','2026-05-15 07:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026016')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026016',N'KH010',N'Mạc Thị Phương Thảo',N'0900777888',N'33 Lê Lai, Bến Thành, Quận 1, TP. HCM',1.20,32000,N'COD',N'Giao hàng thành công','2026-05-16 10:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026017')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026017',N'KH_TEST_01',N'Tống Ngọc Hân',N'0900888999',N'78 Nguyễn Bỉnh Khiêm, Đa Kao, Quận 1, TP. HCM',0.65,29000,N'Đã thanh toán online',N'Giao hàng thành công','2026-05-17 08:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026018')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026018',N'KH_TEST_02',N'Ngô Thị Kim Cúc',N'0900900011',N'12 Tôn Đức Thắng, Bến Nghé, Quận 1, TP. HCM',5.50,50000,N'COD',N'Giao hàng thành công','2026-05-18 11:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026019')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026019',N'KH_TEST_03',N'Cao Đình Trọng',N'0900011022',N'45 Bà Huyện Thanh Quan, Quận 3, TP. HCM',0.80,35000,N'COD',N'Giao hàng thất bại','2026-05-19 09:00:00');

IF NOT EXISTS (SELECT 1 FROM DonHang WHERE MaDonHang = N'DH2026020')
    INSERT INTO DonHang (MaDonHang,MaKhachHang,TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,TongKhoiLuong,PhiGiaoHang,HinhThucThanhToan,TrangThaiDonHang,ThoiGianTao)
    VALUES (N'DH2026020',N'KH_TEST_04',N'Trịnh Thị Bảo Châu',N'0900122033',N'200 Lý Chính Thắng, Phường 9, Quận 3, TP. HCM',1.10,32000,N'COD',N'Giao hàng thất bại','2026-05-19 14:00:00');

-- Bổ sung ChiTietDonHang
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026001')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH006',N'DH2026001',1,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026002')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH005',N'DH2026002',1,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026003')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH010',N'DH2026003',1,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026006')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH009',N'DH2026006',1,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026007')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH012',N'DH2026007',1,N'Nguyên vẹn - hàng giá trị cao');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026008')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH011',N'DH2026008',2,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026009')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH008',N'DH2026009',3,N'Nguyên vẹn');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026012')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH006',N'DH2026012',1,N'Nguyên vẹn - đã giao');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026013')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH009',N'DH2026013',1,N'Nguyên vẹn - đã giao');
IF NOT EXISTS (SELECT 1 FROM ChiTietDonHang WHERE MaDonHang=N'DH2026015')
    INSERT INTO ChiTietDonHang (MaHangHoa,MaDonHang,SoLuong,TinhTrangHangHoa)
    VALUES (N'HH012',N'DH2026015',1,N'Nguyên vẹn - đã giao');

-- Bổ sung NhapKho
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026006')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026006',N'DH2026006',N'K06',N'NV_WAREHOUSE_01','2026-05-08 07:00:00',N'A3-R5-S2',1.10,1,N'Tốt - Nguyên đai nguyên kiện',N'Đang lưu kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026007')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026007',N'DH2026007',N'K05',N'NV_WAREHOUSE_01','2026-05-09 06:30:00',N'B1-R2-S1',0.30,1,N'Tốt - Hàng giá trị cao - đã niêm phong',N'Đang lưu kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026008')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026008',N'DH2026008',N'K01',N'NV_WAREHOUSE_01','2026-05-10 09:00:00',N'C2-R1-S4',0.65,2,N'Tốt',N'Đang lưu kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026009')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026009',N'DH2026009',N'K05',N'NV_WAREHOUSE_01','2026-05-10 10:00:00',N'A1-R1-S1',1.20,1,N'Tốt - Đã bàn giao shipper',N'Đã xuất kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026010')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026010',N'DH2026010',N'K01',N'NV_WAREHOUSE_01','2026-05-11 07:00:00',N'C1-R3-S2',0.80,1,N'Tốt - Đã bàn giao shipper',N'Đã xuất kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026012')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026012',N'DH2026012',N'K05',N'NV_WAREHOUSE_01','2026-05-13 06:00:00',N'B2-R2-S3',0.45,1,N'Tốt - Đã giao thành công',N'Đã xuất kho');
IF NOT EXISTS (SELECT 1 FROM NhapKho WHERE MaNhapKho=N'NK2026015')
    INSERT INTO NhapKho (MaNhapKho,MaDonHang,MaKhoHang,MaNhanVien,ThoiGianNhap,ViTriLuuTru,KhoiLuongThucTe,SoLuongKienHang,TinhTrangDonHang,TrangThaiKho)
    VALUES (N'NK2026015',N'DH2026015',N'K05',N'NV_WAREHOUSE_01','2026-05-15 06:00:00',N'A2-R1-S2',0.30,1,N'Tốt - Đã giao thành công',N'Đã xuất kho');

-- Bổ sung HanhTrinhDonHang
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026009')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai,ViTriHienTai)
    VALUES (N'HT2026009',N'DH2026009',N'NV_SHIPPER_02','2026-05-10 11:00:00',N'Đang giao hàng',N'Đang trên đường - Hoàn Kiếm, Hà Nội');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026010')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai,ViTriHienTai)
    VALUES (N'HT2026010',N'DH2026010',N'NV_SHIPPER_TEST','2026-05-11 08:00:00',N'Đang giao hàng',N'Đang trên đường - Quận 1, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026011')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,TrangThai,ViTriHienTai)
    VALUES (N'HT2026011',N'DH2026011',N'NV_SHIPPER_TEST','2026-05-12 09:30:00',N'Đang giao hàng',N'Đang trên đường - Quận 10, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026012')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026012',N'DH2026012',N'NV_SHIPPER_02','2026-05-13 07:00:00','2026-05-13 10:30:00',N'Giao hàng thành công',N'34 Đinh Lễ, Hoàn Kiếm, Hà Nội');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026013')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026013',N'DH2026013',N'NV_SHIPPER_TEST','2026-05-14 08:30:00','2026-05-14 11:00:00',N'Giao hàng thành công',N'190 Nguyễn Tri Phương, Quận 5, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026014')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026014',N'DH2026014',N'NV_SHIPPER_TEST','2026-05-14 10:00:00','2026-05-14 14:00:00',N'Giao hàng thành công',N'28 Trần Quý Cáp, Bình Thạnh, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026015')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026015',N'DH2026015',N'NV_SHIPPER_02','2026-05-15 07:30:00','2026-05-15 10:00:00',N'Giao hàng thành công',N'55 Lý Thường Kiệt, Hoàn Kiếm, Hà Nội');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026016')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026016',N'DH2026016',N'NV_SHIPPER_TEST','2026-05-16 10:30:00','2026-05-16 13:00:00',N'Giao hàng thành công',N'33 Lê Lai, Bến Thành, Quận 1, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026017')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026017',N'DH2026017',N'NV_SHIPPER_TEST','2026-05-17 08:30:00','2026-05-17 11:30:00',N'Giao hàng thành công',N'78 Nguyễn Bỉnh Khiêm, Quận 1, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026018')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai)
    VALUES (N'HT2026018',N'DH2026018',N'NV_SHIPPER_02','2026-05-18 11:30:00','2026-05-18 14:30:00',N'Giao hàng thành công',N'12 Tôn Đức Thắng, Quận 1, TP. HCM');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026019')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai,LyDoThatBai)
    VALUES (N'HT2026019',N'DH2026019',N'NV_SHIPPER_TEST','2026-05-19 09:30:00','2026-05-19 11:00:00',N'Giao hàng thất bại',N'45 Bà Huyện Thanh Quan, Quận 3, TP. HCM',N'Gọi điện 3 lần không có người nghe. Không có người nhận tại địa chỉ.');
IF NOT EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDonHang=N'DH2026020')
    INSERT INTO HanhTrinhDonHang (MaHanhTrinh,MaDonHang,MaNhanVien,ThoiGianTiepNhan,ThoiGianHoanThanh,TrangThai,ViTriHienTai,LyDoThatBai)
    VALUES (N'HT2026020',N'DH2026020',N'NV_SHIPPER_02','2026-05-19 14:30:00','2026-05-19 16:00:00',N'Giao hàng thất bại',N'200 Lý Chính Thắng, Quận 3, TP. HCM',N'Địa chỉ không chính xác - tòa nhà không tồn tại tại số này.');

-- Bổ sung ThanhToan
IF NOT EXISTS (SELECT 1 FROM ThanhToan WHERE MaThanhToan=N'TT2026012')
    INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
    VALUES (N'TT2026012',N'DH2026012',N'NV_SHIPPER_02',120000,N'Tiền mặt COD','2026-05-13 10:30:00',N'Đã thanh toán');
IF NOT EXISTS (SELECT 1 FROM ThanhToan WHERE MaThanhToan=N'TT2026013')
    INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
    VALUES (N'TT2026013',N'DH2026013',N'NV_SHIPPER_TEST',35000,N'Tiền mặt COD','2026-05-14 11:00:00',N'Đã thanh toán');
IF NOT EXISTS (SELECT 1 FROM ThanhToan WHERE MaThanhToan=N'TT2026015')
    INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
    VALUES (N'TT2026015',N'DH2026015',N'NV_SHIPPER_02',100000,N'Tiền mặt COD','2026-05-15 10:00:00',N'Đã thanh toán');
IF NOT EXISTS (SELECT 1 FROM ThanhToan WHERE MaThanhToan=N'TT2026016')
    INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
    VALUES (N'TT2026016',N'DH2026016',N'NV_SHIPPER_TEST',32000,N'Tiền mặt COD','2026-05-16 13:00:00',N'Đã thanh toán');
IF NOT EXISTS (SELECT 1 FROM ThanhToan WHERE MaThanhToan=N'TT2026018')
    INSERT INTO ThanhToan (MaThanhToan,MaDonHang,MaShipper,SoTienThanhToan,PhuongThucThanhToan,ThoiGianThanhToan,TrangThaiThanhToan)
    VALUES (N'TT2026018',N'DH2026018',N'NV_SHIPPER_02',50000,N'Tiền mặt COD','2026-05-18 14:30:00',N'Đã thanh toán');

-- Bổ sung NhatKyHeThong
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026001')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026001',N'NV001',N'Thêm kho hàng',N'Thêm mới: Kho Quận 7 - Phú Mỹ Hưng (K03)','2026-05-01 09:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026002')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026002',N'NV001',N'Thêm tuyến giao',N'Thêm mới tuyến: Bình Dương - Thuận An (TG_BD)','2026-05-02 08:30:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026003')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026003',N'NV_WAREHOUSE_01',N'Nhập kho',N'Nhập kho thành công 8 kiện hàng - Kho K01','2026-05-05 08:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026004')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026004',N'NV_SHIPPER_TEST',N'Giao hàng thành công',N'Hoàn thành giao DH2026013 - Quận 5, TP. HCM','2026-05-14 11:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026005')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026005',N'NV_SHIPPER_02',N'Giao hàng thành công',N'Hoàn thành giao DH2026015 - Hoàn Kiếm, Hà Nội','2026-05-15 10:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026006')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026006',N'NV001',N'Thêm nhóm hàng',N'Thêm nhóm: Y tế & Dược phẩm (YT)','2026-05-16 08:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026007')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026007',N'NV_SHIPPER_TEST',N'Giao hàng thất bại',N'Thất bại DH2026019 - Khách không nghe máy - Quận 3','2026-05-19 11:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026008')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026008',N'NV001',N'Cập nhật kho',N'Cập nhật trạng thái: Kho Đà Nẵng (K06) -> Bảo trì','2026-05-20 09:00:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026009')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026009',N'NV_WAREHOUSE_01',N'Xuất kho',N'Bàn giao 5 kiện hàng cho shipper Nguyễn Văn Shipper - Ca sáng','2026-05-22 08:30:00');
IF NOT EXISTS (SELECT 1 FROM NhatKyHeThong WHERE MaNhatKy=N'LOG2026010')
    INSERT INTO NhatKyHeThong (MaNhatKy,MaNhanVien,HanhDong,DuLieuTacDong,ThoiGian)
    VALUES (N'LOG2026010',N'NV001',N'Thêm nhân viên',N'Đăng ký nhân viên mới: Phạm Thị Thủ Kho (NV_WAREHOUSE_01)','2026-05-28 10:00:00');

COMMIT TRANSACTION;
PRINT N'Đã chèn dữ liệu seed kiểm thử và bưu cục logistics mẫu thành công (Bao gồm dữ liệu seed mở rộng)!';
GO
