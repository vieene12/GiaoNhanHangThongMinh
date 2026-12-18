-- ============================================================================
-- SMARTDELIVERY (SDMS) - FULL SQL SERVER DATABASE SCRIPT (SCHEMA HIỆN TẠI)
-- Đồng bộ 100% theo mô hình hiện tại (27 EF Core Migrations, mới nhất: 20261217131911_LinkRouteToWarehouse)
-- Không chứa mật khẩu cứng. Chạy trực tiếp trên SQL Server / SQLEXPRESS.
--
-- HƯỚNG DẪN KHỞI TẠO SAU KHI CHẠY SCRIPT:
--   1. Tạo tài khoản Admin đầu tiên:  dotnet run -- --bootstrap-admin
--   2. (Tuỳ chọn) Tạo dữ liệu mẫu:    dotnet run -- --seed-demo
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
