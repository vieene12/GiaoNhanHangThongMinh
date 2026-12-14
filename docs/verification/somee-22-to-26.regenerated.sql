BEGIN TRANSACTION;
IF EXISTS (SELECT [MaDonHang] FROM [HanhTrinhDonHang]
    WHERE [TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao')
    GROUP BY [MaDonHang] HAVING COUNT_BIG(*) > 1)
    THROW 51000, N'Duplicate active journeys; review manually before creating the unique index.', 1;

DROP INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang];

ALTER TABLE [NhapKho] ADD [MaHanhTrinhThuHoi] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [MaPhanCongCa] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [RowVersion] rowversion NOT NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [SoKienThucNhan] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianNhanHang] datetime2 NULL;

ALTER TABLE [DotGiaoHang] ADD [RowVersion] rowversion NOT NULL;

CREATE TABLE [LuuTruChuyenDoiVaiTro] (
    [Id] bigint NOT NULL IDENTITY,
    [LoaiDuLieu] nvarchar(30) NOT NULL,
    [KhoaDuLieu] nvarchar(1000) NOT NULL,
    [DuLieuJson] nvarchar(max) NOT NULL,
    [ThoiGian] datetime2 NOT NULL,
    CONSTRAINT [PK_LuuTruChuyenDoiVaiTro] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_NhapKho_MaHanhTrinhThuHoi] ON [NhapKho] ([MaHanhTrinhThuHoi]) WHERE [MaHanhTrinhThuHoi] IS NOT NULL;

CREATE INDEX [IX_LenhChuyenKho_MaPhanCongCa] ON [LenhChuyenKho] ([MaPhanCongCa]);

CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao');

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION;

ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_HanhTrinhDonHang_MaHanhTrinhThuHoi] FOREIGN KEY ([MaHanhTrinhThuHoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;

IF EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] IS NULL OR [TenVaiTroChuanHoa] NOT IN
    (N'ADMIN', N'CUSTOMER', N'SHIPPER', N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF'))
    THROW 51000, N'Có vai trò ngoài phạm vi chuyển đổi. Kiểm tra trước khi tiếp tục.', 1;

IF EXISTS (SELECT [TenVaiTroChuanHoa] FROM [VaiTro]
    GROUP BY [TenVaiTroChuanHoa] HAVING COUNT_BIG(*) > 1)
    THROW 51000, N'Duplicate normalized roles; manual review required.', 1;
IF EXISTS (SELECT 1 FROM [VaiTro] WHERE
    ([MaVaiTro] = N'SDMS_ROLE_SHIPPER' AND [TenVaiTroChuanHoa] <> N'SHIPPER') OR
    ([MaVaiTro] = N'SDMS_ROLE_ADMIN' AND [TenVaiTroChuanHoa] <> N'ADMIN') OR
    ([MaVaiTro] = N'SDMS_ROLE_CUSTOMER' AND [TenVaiTroChuanHoa] <> N'CUSTOMER'))
    THROW 51000, N'Fixed role ID collision; manual review required.', 1;

DECLARE @Legacy TABLE ([Id] nvarchar(450) PRIMARY KEY);
INSERT INTO @Legacy SELECT [MaVaiTro] FROM [VaiTro]
    WHERE [TenVaiTroChuanHoa] IN (N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF');
DECLARE @Shippers TABLE ([Id] nvarchar(450) PRIMARY KEY);
INSERT INTO @Shippers SELECT DISTINCT ur.[UserId] FROM [NguoiDung_VaiTro] ur
    JOIN [VaiTro] r ON r.[MaVaiTro] = ur.[RoleId]
    WHERE r.[TenVaiTroChuanHoa] IN (N'SHIPPER', N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF');

IF EXISTS (SELECT 1 FROM [NhanVien] WHERE [UserId] IS NULL
    AND [ChucVu] IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper'))
    THROW 51000, N'Warehouse/shipper employee has no linked user; manual review required.', 1;
IF EXISTS (SELECT 1 FROM @Shippers s WHERE NOT EXISTS
    (SELECT 1 FROM [NhanVien] n WHERE n.[UserId] = s.[Id]))
    THROW 51000, N'Shipper user has no employee profile; manual review required.', 1;

IF EXISTS (SELECT 1 FROM [NguoiDung_VaiTro] ur JOIN [VaiTro] r ON r.[MaVaiTro] = ur.[RoleId]
    WHERE ur.[UserId] IN (SELECT [Id] FROM @Shippers) AND r.[TenVaiTroChuanHoa] IN (N'ADMIN', N'CUSTOMER'))
    THROW 51000, N'Tài khoản có đồng thời quyền Shipper và Admin/Customer. Cần duyệt thủ công, không tự nâng quyền.', 1;
IF EXISTS (SELECT 1 FROM [NhanVien] n WHERE n.[UserId] IS NOT NULL AND
    (n.[ChucVu] IS NULL
    OR n.[ChucVu] NOT IN (N'Admin', N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper')
    OR (n.[ChucVu] = N'Admin' AND NOT EXISTS
        (SELECT 1 FROM [NguoiDung_VaiTro] ur JOIN [VaiTro] r ON r.[MaVaiTro] = ur.[RoleId]
         WHERE ur.[UserId] = n.[UserId] AND r.[TenVaiTroChuanHoa] = N'ADMIN'))
    OR (n.[ChucVu] IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper')
        AND n.[UserId] NOT IN (SELECT [Id] FROM @Shippers))
    OR (n.[UserId] IN (SELECT [Id] FROM @Shippers)
        AND n.[ChucVu] NOT IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper'))))
    THROW 51000, N'Chức vụ và quyền tài khoản chưa đồng bộ. Cần đối chiếu trước migration.', 1;
IF EXISTS (SELECT 1 FROM [HanhTrinhDonHang] h
    WHERE h.[TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng')
    AND (EXISTS (SELECT 1 FROM [XuatKho] x WHERE x.[MaHanhTrinh] = h.[MaHanhTrinh])
        OR NOT EXISTS (SELECT 1 FROM [DonHang] d WHERE d.[MaDonHang] = h.[MaDonHang] AND d.[TrangThaiDonHang] = N'Đã phân công')))
    THROW 51000, N'Hành trình chờ nhận cũ không khớp đơn/phiếu xuất. Không tự sửa lịch sử.', 1;

INSERT INTO [LuuTruChuyenDoiVaiTro] ([LoaiDuLieu], [KhoaDuLieu], [DuLieuJson], [ThoiGian])
SELECT N'Role', r.[MaVaiTro],
    (SELECT r.[MaVaiTro], r.[TenVaiTro], r.[TenVaiTroChuanHoa], r.[DauDongThoi]
     FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME() FROM [VaiTro] r;
INSERT INTO [LuuTruChuyenDoiVaiTro] ([LoaiDuLieu], [KhoaDuLieu], [DuLieuJson], [ThoiGian])
SELECT N'Membership', ur.[UserId] + N'|' + ur.[RoleId],
    (SELECT ur.[UserId], ur.[RoleId] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME()
    FROM [NguoiDung_VaiTro] ur;
INSERT INTO [LuuTruChuyenDoiVaiTro] ([LoaiDuLieu], [KhoaDuLieu], [DuLieuJson], [ThoiGian])
SELECT N'RoleClaim', CONVERT(nvarchar(1000), c.[Id]),
    (SELECT c.[Id], c.[RoleId], c.[ClaimType], c.[ClaimValue] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME()
    FROM [VaiTro_Claim] c;
INSERT INTO [LuuTruChuyenDoiVaiTro] ([LoaiDuLieu], [KhoaDuLieu], [DuLieuJson], [ThoiGian])
SELECT N'Employee', n.[MaNhanVien],
    (SELECT n.[MaNhanVien], n.[UserId], n.[ChucVu] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME()
    FROM [NhanVien] n WHERE n.[ChucVu] IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper');
INSERT INTO [LuuTruChuyenDoiVaiTro] ([LoaiDuLieu], [KhoaDuLieu], [DuLieuJson], [ThoiGian])
SELECT N'JourneyState', h.[MaHanhTrinh],
    (SELECT h.[MaHanhTrinh], h.[TrangThai], h.[ThoiGianTiepNhan] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), SYSUTCDATETIME()
    FROM [HanhTrinhDonHang] h WHERE h.[TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng');

DECLARE @RoleId nvarchar(450) = (SELECT [MaVaiTro] FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'SHIPPER');
IF @RoleId IS NULL
BEGIN
    SET @RoleId = N'SDMS_ROLE_SHIPPER';
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
        VALUES (@RoleId, N'Shipper', N'SHIPPER', CONVERT(nvarchar(36), NEWID()));
END;
INSERT INTO [NguoiDung_VaiTro] ([UserId], [RoleId])
    SELECT s.[Id], @RoleId FROM @Shippers s
    WHERE NOT EXISTS (SELECT 1 FROM [NguoiDung_VaiTro] ur WHERE ur.[UserId] = s.[Id] AND ur.[RoleId] = @RoleId);
DELETE FROM [NguoiDung_VaiTro] WHERE [RoleId] IN (SELECT [Id] FROM @Legacy);
DELETE FROM [VaiTro_Claim] WHERE [RoleId] IN (SELECT [Id] FROM @Legacy);
DELETE FROM [VaiTro] WHERE [MaVaiTro] IN (SELECT [Id] FROM @Legacy);
UPDATE [NhanVien] SET [ChucVu] = N'Shipper'
    WHERE [ChucVu] IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff');
UPDATE [NguoiDung] SET [DauBanMat] = CONVERT(nvarchar(36), NEWID()), [DauDongThoi] = CONVERT(nvarchar(36), NEWID())
    WHERE [MaNguoiDung] IN (SELECT [Id] FROM @Shippers);
UPDATE [HanhTrinhDonHang] SET [TrangThai] = N'Chờ Admin xuất kho'
    WHERE [TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng');

IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'ADMIN')
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
        VALUES (N'SDMS_ROLE_ADMIN', N'Admin', N'ADMIN', CONVERT(nvarchar(36), NEWID()));
IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'CUSTOMER')
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
        VALUES (N'SDMS_ROLE_CUSTOMER', N'Customer', N'CUSTOMER', CONVERT(nvarchar(36), NEWID()));

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
IF EXISTS (SELECT [MaDonHang] FROM [TonKho]
    WHERE [TrangThai] IN (N'Trong kho', N'Tạm giữ')
    GROUP BY [MaDonHang] HAVING COUNT_BIG(*) > 1)
    THROW 51000, N'Duplicate held inventory; review manually before creating the unique index.', 1;

ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien];

ALTER TABLE [XuatKho] DROP CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh];

DROP INDEX [IX_TonKho_MaDonHang] ON [TonKho];

ALTER TABLE [XuatKho] ADD [GhiChu] nvarchar(500) NULL;

DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[NhatKyHeThong]') AND [c].[name] = N'MaNhanVien');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [NhatKyHeThong] ALTER COLUMN [MaNhanVien] nvarchar(20) NULL;

ALTER TABLE [NhatKyHeThong] ADD [UserId] nvarchar(450) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LyDoTuChoiNhan] nvarchar(255) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [SoKienTuChoiNhan] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianTuChoiNhan] datetime2 NULL;

ALTER TABLE [DonHang] ADD [CanCuTinhPhi] nvarchar(2000) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongKhaiBao] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongThucTe] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongTinhCuoc] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [LuuYXuLy] nvarchar(500) NULL;

ALTER TABLE [DonHang] ADD [MaPhanLoaiHang] nvarchar(20) NULL;

ALTER TABLE [DonHang] ADD [PhiChinhThuc] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [PhiTamTinh] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [PhienBanPhi] int NOT NULL DEFAULT 0;

ALTER TABLE [DonHang] ADD [ThoiGianXacNhanPhi] datetime2 NULL;

ALTER TABLE [DonHang] ADD [TrangThaiXacNhanPhi] nvarchar(30) NULL;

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

ALTER TABLE [XuatKho] ADD CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh] CHECK (([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N'Trả người gửi tại kho'));

CREATE UNIQUE INDEX [IX_TonKho_MaDonHang] ON [TonKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Trong kho', N'Tạm giữ');

CREATE INDEX [IX_NhatKyHeThong_UserId] ON [NhatKyHeThong] ([UserId]);

CREATE INDEX [IX_DonHang_MaPhanLoaiHang] ON [DonHang] ([MaPhanLoaiHang]);

CREATE UNIQUE INDEX [IX_KiemDinhHang_MaDonHang_PhienBan] ON [KiemDinhHang] ([MaDonHang], [PhienBan]);

CREATE INDEX [IX_KiemDinhHang_MaKhoHang] ON [KiemDinhHang] ([MaKhoHang]);

CREATE INDEX [IX_KiemDinhHang_MaNhanVien] ON [KiemDinhHang] ([MaNhanVien]);

ALTER TABLE [DonHang] ADD CONSTRAINT [FK_DonHang_NhomHang_MaPhanLoaiHang] FOREIGN KEY ([MaPhanLoaiHang]) REFERENCES [NhomHang] ([MaNhomHang]) ON DELETE NO ACTION;

ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE NO ACTION;

ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]);

IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_THUONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_THUONG',N'Hàng thông thường',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_DEVO') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_DEVO',N'Hàng dễ vỡ',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_LONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_LONG',N'Hàng chất lỏng',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CONGKENH') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CONGKENH',N'Hàng cồng kềnh',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_GIATRI') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_GIATRI',N'Hàng giá trị cao',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_BAOQUAN') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_BAOQUAN',N'Hàng cần điều kiện bảo quản đặc biệt',N'Phân loại xử lý; chưa có phụ phí');
IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CAM') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CAM',N'Hàng không được phép vận chuyển',N'Phân loại xử lý; chưa có phụ phí');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207075150_AddWarehouseInspectionAndFeeApproval', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM [HanhTrinhDonHang] WHERE [TrangThai] IS NULL OR [TrangThai] NOT IN
    (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao',
     N'Giao hàng thành công', N'Giao hàng thất bại', N'Thành công', N'Đã thu hồi phân công'))
    THROW 51000, N'Unrecognized historical journey state; manual review required before counting attempts.', 1;
IF EXISTS (SELECT 1 FROM [HanhTrinhDonHang]
    WHERE [TrangThai] IN (N'Giao hàng thành công', N'Giao hàng thất bại', N'Thành công')
    AND [ThoiGianTiepNhan] IS NULL)
    THROW 51000, N'Historical outcome has no acceptance time; manual review required before ordering attempts.', 1;

ALTER TABLE [PhanCongCa] ADD [ChoPhepNhanDen] datetime2 NULL;

ALTER TABLE [PhanCongCa] ADD [CodDangGiuLucChot] decimal(18,2) NULL;

ALTER TABLE [PhanCongCa] ADD [GhiChuBanGiao] nvarchar(500) NULL;

ALTER TABLE [PhanCongCa] ADD [GioRaThucTe] datetime2 NULL;

ALTER TABLE [PhanCongCa] ADD [GioiHanKhoiLuong] decimal(10,2) NULL;

ALTER TABLE [PhanCongCa] ADD [LyDoGiaHan] nvarchar(255) NULL;

ALTER TABLE [PhanCongCa] ADD [MaNguoiChot] nvarchar(20) NULL;

ALTER TABLE [PhanCongCa] ADD [MaNguoiGiaHan] nvarchar(20) NULL;

ALTER TABLE [PhanCongCa] ADD [RowVersion] rowversion NOT NULL;

ALTER TABLE [PhanCongCa] ADD [ThoiGianChot] datetime2 NULL;

ALTER TABLE [NhapKho] ADD [MaBanGiaoNhiemVu] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LanGiao] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LoaiNhiemVu] nvarchar(20) NOT NULL DEFAULT N'GiaoKhach';

ALTER TABLE [HanhTrinhDonHang] ADD [MaXuatKhoNguon] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [NguoiNhanThucTe] nvarchar(100) NULL;

ALTER TABLE [DotGiaoHang] ADD [CodDangGiuKhiDong] decimal(18,2) NULL;

ALTER TABLE [DotGiaoHang] ADD [MaNguoiDong] nvarchar(20) NULL;

ALTER TABLE [DotGiaoHang] ADD [ThoiGianXuatPhat] datetime2 NULL;

ALTER TABLE [DonHang] ADD [DiaChiHoanNguoiGui] nvarchar(255) NULL;

ALTER TABLE [DonHang] ADD [GioiHanLanGiao] int NULL;

ALTER TABLE [DonHang] ADD [LyDoHoanNguoiGui] nvarchar(255) NULL;

ALTER TABLE [DonHang] ADD [MienPhiHoan] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [DonHang] ADD [PhiHoanNguoiGui] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [SoDienThoaiNhanHoan] nvarchar(15) NULL;

ALTER TABLE [DonHang] ADD [SoLanGiaoKhach] int NOT NULL DEFAULT 0;

ALTER TABLE [DonHang] ADD [TenNguoiNhanHoan] nvarchar(100) NULL;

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
    CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhMoi] FOREIGN KEY ([MaHanhTrinhMoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhNguon] FOREIGN KEY ([MaHanhTrinhNguon]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiDuyet] FOREIGN KEY ([MaNguoiDuyet]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiNhanKho] FOREIGN KEY ([MaNguoiNhanKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperGiao] FOREIGN KEY ([MaShipperGiao]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperNhan] FOREIGN KEY ([MaShipperNhan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_PhanCongCa_MaCaNhan] FOREIGN KEY ([MaCaNhan]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);

CREATE INDEX [IX_PhanCongCa_MaNguoiChot] ON [PhanCongCa] ([MaNguoiChot]);

CREATE INDEX [IX_PhanCongCa_MaNguoiGiaHan] ON [PhanCongCa] ([MaNguoiGiaHan]);

CREATE UNIQUE INDEX [IX_NhapKho_MaBanGiaoNhiemVu] ON [NhapKho] ([MaBanGiaoNhiemVu]) WHERE [MaBanGiaoNhiemVu] IS NOT NULL;

CREATE INDEX [IX_HanhTrinhDonHang_MaXuatKhoNguon] ON [HanhTrinhDonHang] ([MaXuatKhoNguon]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaCaNhan] ON [BanGiaoNhiemVu] ([MaCaNhan]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhMoi] ON [BanGiaoNhiemVu] ([MaHanhTrinhMoi]);

CREATE UNIQUE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhNguon] ON [BanGiaoNhiemVu] ([MaHanhTrinhNguon]) WHERE [TrangThai] IN (N'Chờ bàn giao kho', N'Đã duyệt', N'Chờ nhận');

CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiDuyet] ON [BanGiaoNhiemVu] ([MaNguoiDuyet]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiNhanKho] ON [BanGiaoNhiemVu] ([MaNguoiNhanKho]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperGiao] ON [BanGiaoNhiemVu] ([MaShipperGiao]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperNhan] ON [BanGiaoNhiemVu] ([MaShipperNhan]);

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_XuatKho_MaXuatKhoNguon] FOREIGN KEY ([MaXuatKhoNguon]) REFERENCES [XuatKho] ([MaXuatKho]) ON DELETE NO ACTION;

ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_BanGiaoNhiemVu_MaBanGiaoNhiemVu] FOREIGN KEY ([MaBanGiaoNhiemVu]) REFERENCES [BanGiaoNhiemVu] ([MaBanGiao]) ON DELETE NO ACTION;

ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiChot] FOREIGN KEY ([MaNguoiChot]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiGiaHan] FOREIGN KEY ([MaNguoiGiaHan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

EXEC(N'
UPDATE d SET SoLanGiaoKhach = c.Attempts
FROM DonHang d JOIN (SELECT MaDonHang,COUNT(*) AS Attempts FROM HanhTrinhDonHang
    WHERE TrangThai IN (N''Giao hàng thành công'',N''Giao hàng thất bại'',N''Thành công'') GROUP BY MaDonHang) c ON c.MaDonHang=d.MaDonHang;
WITH attempts AS (SELECT MaHanhTrinh,ROW_NUMBER() OVER (PARTITION BY MaDonHang ORDER BY ThoiGianTiepNhan,MaHanhTrinh) AS Attempt
    FROM HanhTrinhDonHang WHERE TrangThai IN (N''Giao hàng thành công'',N''Giao hàng thất bại'',N''Thành công''))
UPDATE h SET LanGiao=a.Attempt FROM HanhTrinhDonHang h JOIN attempts a ON a.MaHanhTrinh=h.MaHanhTrinh;
');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261208074418_CompleteDeliveryShiftOperations', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [ThanhToan] ADD [CodCollected] decimal(18,2) NULL;

ALTER TABLE [ThanhToan] ADD [CodExpected] decimal(18,2) NULL;

ALTER TABLE [ThanhToan] ADD [CodJourneyId] nvarchar(20) NULL;

ALTER TABLE [ThanhToan] ADD [CodRevision] int NOT NULL DEFAULT 0;

ALTER TABLE [ThanhToan] ADD [RowVersion] rowversion NOT NULL;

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

CREATE INDEX [IX_ThanhToan_CodJourneyId] ON [ThanhToan] ([CodJourneyId]);

CREATE INDEX [IX_ChungTuCOD_ConfirmedBy] ON [ChungTuCOD] ([ConfirmedBy]);

CREATE INDEX [IX_ChungTuCOD_CreatedBy] ON [ChungTuCOD] ([CreatedBy]);

CREATE UNIQUE INDEX [IX_ChungTuCOD_RequestId] ON [ChungTuCOD] ([RequestId]);

CREATE UNIQUE INDEX [IX_PhanBoCOD_DocumentId_PaymentId] ON [PhanBoCOD] ([DocumentId], [PaymentId]);

CREATE INDEX [IX_PhanBoCOD_PaymentId] ON [PhanBoCOD] ([PaymentId]);

ALTER TABLE [ThanhToan] ADD CONSTRAINT [FK_ThanhToan_HanhTrinhDonHang_CodJourneyId] FOREIGN KEY ([CodJourneyId]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261210035421_CompleteCodFinancialLedger', N'10.0.16');

COMMIT;
GO

