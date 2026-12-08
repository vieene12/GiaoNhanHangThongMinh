BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [XuatKho] DROP CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    DROP INDEX [IX_TonKho_MaDonHang] ON [TonKho];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [XuatKho] ADD [GhiChu] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[NhatKyHeThong]') AND [c].[name] = N'MaNhanVien');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [NhatKyHeThong] ALTER COLUMN [MaNhanVien] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [NhatKyHeThong] ADD [UserId] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [LyDoTuChoiNhan] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [SoKienTuChoiNhan] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianTuChoiNhan] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [CanCuTinhPhi] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [KhoiLuongKhaiBao] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [KhoiLuongThucTe] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [KhoiLuongTinhCuoc] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [LuuYXuLy] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [MaPhanLoaiHang] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [PhiChinhThuc] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [PhiTamTinh] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [PhienBanPhi] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [ThoiGianXacNhanPhi] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD [TrangThaiXacNhanPhi] nvarchar(30) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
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
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    EXEC(N'ALTER TABLE [XuatKho] ADD CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh] CHECK (([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N''Trả người gửi tại kho''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TonKho_MaDonHang] ON [TonKho] ([MaDonHang]) WHERE [TrangThai] IN (N''Trong kho'', N''Tạm giữ'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    CREATE INDEX [IX_NhatKyHeThong_UserId] ON [NhatKyHeThong] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    CREATE INDEX [IX_DonHang_MaPhanLoaiHang] ON [DonHang] ([MaPhanLoaiHang]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    CREATE UNIQUE INDEX [IX_KiemDinhHang_MaDonHang_PhienBan] ON [KiemDinhHang] ([MaDonHang], [PhienBan]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    CREATE INDEX [IX_KiemDinhHang_MaKhoHang] ON [KiemDinhHang] ([MaKhoHang]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    CREATE INDEX [IX_KiemDinhHang_MaNhanVien] ON [KiemDinhHang] ([MaNhanVien]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [DonHang] ADD CONSTRAINT [FK_DonHang_NhomHang_MaPhanLoaiHang] FOREIGN KEY ([MaPhanLoaiHang]) REFERENCES [NhomHang] ([MaNhomHang]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_THUONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_THUONG',N'Hàng thông thường',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_DEVO') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_DEVO',N'Hàng dễ vỡ',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_LONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_LONG',N'Hàng chất lỏng',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CONGKENH') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CONGKENH',N'Hàng cồng kềnh',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_GIATRI') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_GIATRI',N'Hàng giá trị cao',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_BAOQUAN') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_BAOQUAN',N'Hàng cần điều kiện bảo quản đặc biệt',N'Phân loại xử lý; chưa có phụ phí');
    IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CAM') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CAM',N'Hàng không được phép vận chuyển',N'Phân loại xử lý; chưa có phụ phí');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207075150_AddWarehouseInspectionAndFeeApproval'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207075150_AddWarehouseInspectionAndFeeApproval', N'10.0.8');
END;

COMMIT;
GO

