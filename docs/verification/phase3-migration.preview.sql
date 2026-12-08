BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [ChoPhepNhanDen] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [CodDangGiuLucChot] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [GhiChuBanGiao] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [GioRaThucTe] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [GioiHanKhoiLuong] decimal(10,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [LyDoGiaHan] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [MaNguoiChot] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [MaNguoiGiaHan] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD [ThoiGianChot] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [NhapKho] ADD [MaBanGiaoNhiemVu] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [LanGiao] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [LoaiNhiemVu] nvarchar(20) NOT NULL DEFAULT N'GiaoKhach';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [MaXuatKhoNguon] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [NguoiNhanThucTe] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DotGiaoHang] ADD [CodDangGiuKhiDong] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DotGiaoHang] ADD [MaNguoiDong] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DotGiaoHang] ADD [ThoiGianXuatPhat] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [DiaChiHoanNguoiGui] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [GioiHanLanGiao] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [LyDoHoanNguoiGui] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [MienPhiHoan] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [PhiHoanNguoiGui] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [SoDienThoaiNhanHoan] nvarchar(15) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [SoLanGiaoKhach] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [DonHang] ADD [TenNguoiNhanHoan] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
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
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_PhanCongCa_MaNguoiChot] ON [PhanCongCa] ([MaNguoiChot]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_PhanCongCa_MaNguoiGiaHan] ON [PhanCongCa] ([MaNguoiGiaHan]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_NhapKho_MaBanGiaoNhiemVu] ON [NhapKho] ([MaBanGiaoNhiemVu]) WHERE [MaBanGiaoNhiemVu] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_HanhTrinhDonHang_MaXuatKhoNguon] ON [HanhTrinhDonHang] ([MaXuatKhoNguon]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaCaNhan] ON [BanGiaoNhiemVu] ([MaCaNhan]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhMoi] ON [BanGiaoNhiemVu] ([MaHanhTrinhMoi]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhNguon] ON [BanGiaoNhiemVu] ([MaHanhTrinhNguon]) WHERE [TrangThai] IN (N''Chờ bàn giao kho'', N''Đã duyệt'', N''Chờ nhận'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiDuyet] ON [BanGiaoNhiemVu] ([MaNguoiDuyet]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiNhanKho] ON [BanGiaoNhiemVu] ([MaNguoiNhanKho]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperGiao] ON [BanGiaoNhiemVu] ([MaShipperGiao]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperNhan] ON [BanGiaoNhiemVu] ([MaShipperNhan]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_XuatKho_MaXuatKhoNguon] FOREIGN KEY ([MaXuatKhoNguon]) REFERENCES [XuatKho] ([MaXuatKho]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_BanGiaoNhiemVu_MaBanGiaoNhiemVu] FOREIGN KEY ([MaBanGiaoNhiemVu]) REFERENCES [BanGiaoNhiemVu] ([MaBanGiao]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiChot] FOREIGN KEY ([MaNguoiChot]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiGiaHan] FOREIGN KEY ([MaNguoiGiaHan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    UPDATE d SET SoLanGiaoKhach = c.Attempts
    FROM DonHang d JOIN (SELECT MaDonHang,COUNT(*) AS Attempts FROM HanhTrinhDonHang
        WHERE TrangThai IN (N'Giao hàng thành công',N'Giao hàng thất bại') GROUP BY MaDonHang) c ON c.MaDonHang=d.MaDonHang;
    WITH attempts AS (SELECT MaHanhTrinh,ROW_NUMBER() OVER (PARTITION BY MaDonHang ORDER BY ThoiGianTiepNhan,MaHanhTrinh) AS Attempt
        FROM HanhTrinhDonHang WHERE TrangThai IN (N'Giao hàng thành công',N'Giao hàng thất bại'))
    UPDATE h SET LanGiao=a.Attempt FROM HanhTrinhDonHang h JOIN attempts a ON a.MaHanhTrinh=h.MaHanhTrinh;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208074418_CompleteDeliveryShiftOperations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261208074418_CompleteDeliveryShiftOperations', N'10.0.8');
END;

COMMIT;
GO

