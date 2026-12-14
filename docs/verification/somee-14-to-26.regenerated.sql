BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM [VaiTro_Claim] c JOIN [VaiTro] r ON r.[MaVaiTro]=c.[RoleId]
    WHERE r.[TenVaiTroChuanHoa] IN (N'WAREHOUSESTAFF',N'SHIPPER'))
    THROW 51000,N'Legacy role claims require manual archival review before migration 15; do not discard permission history.',1;

DECLARE @ExistingTargetRoleId nvarchar(450) =
    (SELECT TOP (1) [MaVaiTro] FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'WAREHOUSESHIPPER');
DECLARE @WarehouseStaffRoleId nvarchar(450) =
    (SELECT TOP (1) [MaVaiTro] FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'WAREHOUSESTAFF');
DECLARE @ShipperRoleId nvarchar(450) =
    (SELECT TOP (1) [MaVaiTro] FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'SHIPPER');
DECLARE @TargetRoleId nvarchar(450) = COALESCE(@ExistingTargetRoleId, @WarehouseStaffRoleId, @ShipperRoleId);

IF @TargetRoleId IS NULL
BEGIN
    SET @TargetRoleId = N'SDMS_ROLE_WAREHOUSE_SHIPPER';
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
    VALUES (@TargetRoleId, N'WarehouseShipper', N'WAREHOUSESHIPPER', CONVERT(nvarchar(36), NEWID()));
END
IF @WarehouseStaffRoleId IS NOT NULL AND @WarehouseStaffRoleId <> @TargetRoleId
BEGIN
    DELETE sourceAssignment
    FROM [NguoiDung_VaiTro] sourceAssignment
    WHERE sourceAssignment.[RoleId] = @WarehouseStaffRoleId
      AND EXISTS
      (
          SELECT 1 FROM [NguoiDung_VaiTro] targetAssignment
          WHERE targetAssignment.[UserId] = sourceAssignment.[UserId]
            AND targetAssignment.[RoleId] = @TargetRoleId
      );
    UPDATE [NguoiDung_VaiTro] SET [RoleId] = @TargetRoleId WHERE [RoleId] = @WarehouseStaffRoleId;
    DELETE FROM [VaiTro] WHERE [MaVaiTro] = @WarehouseStaffRoleId;
END

IF @ShipperRoleId IS NOT NULL AND @ShipperRoleId <> @TargetRoleId
BEGIN
    DELETE sourceAssignment
    FROM [NguoiDung_VaiTro] sourceAssignment
    WHERE sourceAssignment.[RoleId] = @ShipperRoleId
      AND EXISTS
      (
          SELECT 1 FROM [NguoiDung_VaiTro] targetAssignment
          WHERE targetAssignment.[UserId] = sourceAssignment.[UserId]
            AND targetAssignment.[RoleId] = @TargetRoleId
      );
    UPDATE [NguoiDung_VaiTro] SET [RoleId] = @TargetRoleId WHERE [RoleId] = @ShipperRoleId;
    DELETE FROM [VaiTro] WHERE [MaVaiTro] = @ShipperRoleId;
END

UPDATE [VaiTro]
SET [TenVaiTro] = N'WarehouseShipper',
    [TenVaiTroChuanHoa] = N'WAREHOUSESHIPPER',
    [DauDongThoi] = CONVERT(nvarchar(36), NEWID())
WHERE [MaVaiTro] = @TargetRoleId;

IF NOT EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] = N'INTERWAREHOUSESHIPPER')
BEGIN
    INSERT INTO [VaiTro] ([MaVaiTro], [TenVaiTro], [TenVaiTroChuanHoa], [DauDongThoi])
    VALUES (N'SDMS_ROLE_INTERWAREHOUSE_SHIPPER', N'InterWarehouseShipper', N'INTERWAREHOUSESHIPPER', CONVERT(nvarchar(36), NEWID()));
END;

UPDATE [NhanVien]
SET [ChucVu] = N'WarehouseShipper'
WHERE [ChucVu] IN (N'WarehouseStaff', N'Shipper');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261123090000_ReplaceLegacyShipperRoles', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [LenhChuyenKho] (
    [MaLenhChuyen] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaKhoNguon] nvarchar(20) NOT NULL,
    [MaKhoDich] nvarchar(20) NOT NULL,
    [MaShipperLienKho] nvarchar(20) NOT NULL,
    [MaNguoiTao] nvarchar(20) NOT NULL,
    [ThoiGianTao] datetime2 NOT NULL,
    [TrangThai] nvarchar(50) NOT NULL,
    [GhiChu] nvarchar(255) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_LenhChuyenKho] PRIMARY KEY ([MaLenhChuyen]),
    CONSTRAINT [CK_LenhChuyenKho_KhoNguonKhacKhoDich] CHECK ([MaKhoNguon] <> [MaKhoDich]),
    CONSTRAINT [FK_LenhChuyenKho_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_KhoHang_MaKhoDich] FOREIGN KEY ([MaKhoDich]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_KhoHang_MaKhoNguon] FOREIGN KEY ([MaKhoNguon]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiTao] FOREIGN KEY ([MaNguoiTao]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaShipperLienKho] FOREIGN KEY ([MaShipperLienKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_LenhChuyenKho_MaDonHang] ON [LenhChuyenKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ nhận vận chuyển', N'Đã nhận vận chuyển', N'Đang vận chuyển', N'Đã bàn giao', N'Chờ nhập kho đích');

CREATE INDEX [IX_LenhChuyenKho_MaKhoDich] ON [LenhChuyenKho] ([MaKhoDich]);

CREATE INDEX [IX_LenhChuyenKho_MaKhoNguon] ON [LenhChuyenKho] ([MaKhoNguon]);

CREATE INDEX [IX_LenhChuyenKho_MaNguoiTao] ON [LenhChuyenKho] ([MaNguoiTao]);

CREATE INDEX [IX_LenhChuyenKho_MaShipperLienKho] ON [LenhChuyenKho] ([MaShipperLienKho]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261123091000_AddWarehouseTransferOrders', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM [LenhChuyenKho] WHERE [TrangThai] IN
    (N'Đã nhận vận chuyển',N'Đang vận chuyển',N'Đã bàn giao',N'Chờ nhập kho đích'))
    THROW 51000,N'Legacy transfers with custody require manual document review; do not reset them to awaiting export.',1;

DROP INDEX [IX_XuatKho_MaHanhTrinh] ON [XuatKho];

DROP INDEX [IX_LenhChuyenKho_MaDonHang] ON [LenhChuyenKho];

DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[XuatKho]') AND [c].[name] = N'MaHanhTrinh');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [XuatKho] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [XuatKho] ALTER COLUMN [MaHanhTrinh] nvarchar(20) NULL;

ALTER TABLE [XuatKho] ADD [MaLenhChuyen] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [MaLenhTruoc] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [MaNguoiNhapKhoDich] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [MaNguoiXuatKho] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [SoKienBanGiaoThucTe] int NULL;

ALTER TABLE [LenhChuyenKho] ADD [SoKienShipperNhan] int NULL;

ALTER TABLE [LenhChuyenKho] ADD [SoKienXuat] int NULL;

ALTER TABLE [LenhChuyenKho] ADD [SoThuTuChang] int NOT NULL DEFAULT 0;

ALTER TABLE [LenhChuyenKho] ADD [ThoiGianBanGiao] datetime2 NULL;

ALTER TABLE [LenhChuyenKho] ADD [ThoiGianNhanVanChuyen] datetime2 NULL;

ALTER TABLE [LenhChuyenKho] ADD [ThoiGianNhapKhoDich] datetime2 NULL;

ALTER TABLE [LenhChuyenKho] ADD [ThoiGianXuatKho] datetime2 NULL;

UPDATE [LenhChuyenKho]
SET [TrangThai] = N'Chờ xác nhận xuất kho'
WHERE [TrangThai] IN (
    N'Chờ nhận vận chuyển',
    N'Đã nhận vận chuyển',
    N'Đang vận chuyển',
    N'Đã bàn giao',
    N'Chờ nhập kho đích');

WITH [OrderedTransfers] AS
(
    SELECT
        [MaLenhChuyen],
        ROW_NUMBER() OVER (
            PARTITION BY [MaDonHang]
            ORDER BY [ThoiGianTao], [MaLenhChuyen]) AS [SoThuTuChang],
        LAG([MaLenhChuyen]) OVER (
            PARTITION BY [MaDonHang]
            ORDER BY [ThoiGianTao], [MaLenhChuyen]) AS [MaLenhTruoc]
    FROM [LenhChuyenKho]
)
UPDATE [Transfer]
SET
    [Transfer].[SoThuTuChang] = [Ordered].[SoThuTuChang],
    [Transfer].[MaLenhTruoc] = [Ordered].[MaLenhTruoc]
FROM [LenhChuyenKho] AS [Transfer]
INNER JOIN [OrderedTransfers] AS [Ordered]
    ON [Transfer].[MaLenhChuyen] = [Ordered].[MaLenhChuyen];

CREATE TABLE [SaiLechBanGiao] (
    [MaSaiLech] nvarchar(20) NOT NULL,
    [MaLenhChuyen] nvarchar(20) NOT NULL,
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
    CONSTRAINT [FK_SaiLechBanGiao_LenhChuyenKho_MaLenhChuyen] FOREIGN KEY ([MaLenhChuyen]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION,
    CONSTRAINT [FK_SaiLechBanGiao_NhanVien_MaNguoiXuLy] FOREIGN KEY ([MaNguoiXuLy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_XuatKho_MaHanhTrinh] ON [XuatKho] ([MaHanhTrinh]) WHERE [MaHanhTrinh] IS NOT NULL;

CREATE UNIQUE INDEX [IX_XuatKho_MaLenhChuyen] ON [XuatKho] ([MaLenhChuyen]) WHERE [MaLenhChuyen] IS NOT NULL;

ALTER TABLE [XuatKho] ADD CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh] CHECK (([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL));

CREATE UNIQUE INDEX [IX_LenhChuyenKho_MaDonHang] ON [LenhChuyenKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ xác nhận xuất kho', N'Chờ Shipper liên kho nhận', N'Đang vận chuyển', N'Chờ xử lý sai lệch', N'Chờ nhập kho đích');

CREATE UNIQUE INDEX [IX_LenhChuyenKho_MaLenhTruoc] ON [LenhChuyenKho] ([MaLenhTruoc]) WHERE [MaLenhTruoc] IS NOT NULL;

CREATE INDEX [IX_LenhChuyenKho_MaNguoiNhapKhoDich] ON [LenhChuyenKho] ([MaNguoiNhapKhoDich]);

CREATE INDEX [IX_LenhChuyenKho_MaNguoiXuatKho] ON [LenhChuyenKho] ([MaNguoiXuatKho]);

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [CK_LenhChuyenKho_SoKien] CHECK (([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0));

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [CK_LenhChuyenKho_SoThuTuChang] CHECK ([SoThuTuChang] > 0);

CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao] ([MaLenhChuyen]);

CREATE INDEX [IX_SaiLechBanGiao_MaNguoiXuLy] ON [SaiLechBanGiao] ([MaNguoiXuLy]);

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_LenhChuyenKho_MaLenhTruoc] FOREIGN KEY ([MaLenhTruoc]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION;

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiNhapKhoDich] FOREIGN KEY ([MaNguoiNhapKhoDich]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_NhanVien_MaNguoiXuatKho] FOREIGN KEY ([MaNguoiXuatKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [XuatKho] ADD CONSTRAINT [FK_XuatKho_LenhChuyenKho_MaLenhChuyen] FOREIGN KEY ([MaLenhChuyen]) REFERENCES [LenhChuyenKho] ([MaLenhChuyen]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261126033243_CompleteInterWarehouseTransferFlow', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
DROP INDEX [IX_PhanCongCa_MaCa] ON [PhanCongCa];

ALTER TABLE [HanhTrinhDonHang] ADD [MaDotGiaoHang] nvarchar(20) NULL;

CREATE TABLE [DotGiaoHang] (
    [MaDotGiaoHang] nvarchar(20) NOT NULL,
    [MaPhanCongCa] nvarchar(20) NOT NULL,
    [SoThuTu] int NOT NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [ThoiGianMo] datetime2 NOT NULL,
    [ThoiGianDong] datetime2 NULL,
    CONSTRAINT [PK_DotGiaoHang] PRIMARY KEY ([MaDotGiaoHang]),
    CONSTRAINT [CK_DotGiaoHang_SoThuTu] CHECK ([SoThuTu] > 0),
    CONSTRAINT [FK_DotGiaoHang_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);

IF EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDotGiaoHang IS NULL
    AND TrangThai IN (N'Chờ shipper lấy',N'Chờ shipper lấy hàng',N'Đang giao'))
    THROW 51000,N'Active legacy journeys need a verified shift/batch mapping; do not fabricate attendance timestamps.',1;

CREATE UNIQUE INDEX [IX_PhanCongCa_MaCa_MaNhanVien_NgayLam] ON [PhanCongCa] ([MaCa], [MaNhanVien], [NgayLam]);

CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDotGiaoHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDotGiaoHang], [MaDonHang]) WHERE [MaDotGiaoHang] IS NOT NULL;

CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang] ([MaPhanCongCa]) WHERE [TrangThai] = N'Đang mở';

CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa_SoThuTu] ON [DotGiaoHang] ([MaPhanCongCa], [SoThuTu]);

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_DotGiaoHang_MaDotGiaoHang] FOREIGN KEY ([MaDotGiaoHang]) REFERENCES [DotGiaoHang] ([MaDotGiaoHang]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261130044725_AddDeliveryBatches', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [ThanhToan] ADD [MaNguoiDoiSoat] nvarchar(20) NULL;

ALTER TABLE [ThanhToan] ADD [MaNguoiNhanNop] nvarchar(20) NULL;

ALTER TABLE [ThanhToan] ADD [ThoiGianDoiSoat] datetime2 NULL;

ALTER TABLE [ThanhToan] ADD [ThoiGianNop] datetime2 NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [MaKhoHoan] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [MaNguoiXuLyThatBai] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianXuLyThatBai] datetime2 NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [TrangThaiXuLyThatBai] nvarchar(30) NULL;

UPDATE HanhTrinhDonHang
SET TrangThaiXuLyThatBai = N'Chờ hoàn kho'
WHERE TrangThai = N'Giao hàng thất bại'
  AND TrangThaiXuLyThatBai IS NULL;

CREATE INDEX [IX_ThanhToan_MaNguoiDoiSoat] ON [ThanhToan] ([MaNguoiDoiSoat]);

CREATE INDEX [IX_ThanhToan_MaNguoiNhanNop] ON [ThanhToan] ([MaNguoiNhanNop]);

CREATE INDEX [IX_HanhTrinhDonHang_MaKhoHoan] ON [HanhTrinhDonHang] ([MaKhoHoan]);

CREATE INDEX [IX_HanhTrinhDonHang_MaNguoiXuLyThatBai] ON [HanhTrinhDonHang] ([MaNguoiXuLyThatBai]);

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_KhoHang_MaKhoHoan] FOREIGN KEY ([MaKhoHoan]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION;

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_NhanVien_MaNguoiXuLyThatBai] FOREIGN KEY ([MaNguoiXuLyThatBai]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [ThanhToan] ADD CONSTRAINT [FK_ThanhToan_NhanVien_MaNguoiDoiSoat] FOREIGN KEY ([MaNguoiDoiSoat]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [ThanhToan] ADD CONSTRAINT [FK_ThanhToan_NhanVien_MaNguoiNhanNop] FOREIGN KEY ([MaNguoiNhanNop]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261130045927_AddFailedDeliveryAndCodSettlement', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [HanhTrinhDonHang] ADD [MaTuyen] nvarchar(20) NULL;

CREATE INDEX [IX_HanhTrinhDonHang_MaTuyen] ON [HanhTrinhDonHang] ([MaTuyen]);

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_TuyenGiao_MaTuyen] FOREIGN KEY ([MaTuyen]) REFERENCES [TuyenGiao] ([MaTuyen]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261130105517_AddExplicitDeliveryRoute', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
DROP INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang];

DROP INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang];

IF EXISTS (
    SELECT 1 FROM DotGiaoHang d
    WHERE d.TrangThai = N'Đang mở'
      AND EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
          AND h.TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng'))
      AND EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
          AND h.TrangThai IN (N'Đang giao', N'Giao hàng thành công', N'Giao hàng thất bại'))
)
    THROW 51021, N'Có đợt cũ vừa chờ nhận vừa đang/đã giao. Cần rà soát dữ liệu trước khi chuyển đổi, không tự suy đoán trạng thái đợt.', 1;

UPDATE d SET TrangThai = CASE
    WHEN EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
        AND h.TrangThai IN (N'Đang giao', N'Giao hàng thành công', N'Giao hàng thất bại'))
    THEN N'Đang giao' ELSE N'Đang nhận đơn' END
FROM DotGiaoHang d WHERE d.TrangThai = N'Đang mở';

CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao');

CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang] ([MaPhanCongCa]) WHERE [TrangThai] IN (N'Đang nhận đơn', N'Đang giao');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261201155742_AddDeliveryBatchDispatchPhase', N'10.0.16');

COMMIT;
GO

BEGIN TRANSACTION;
DROP INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao];

ALTER TABLE [LenhChuyenKho] DROP CONSTRAINT [CK_LenhChuyenKho_SoKien];

ALTER TABLE [SaiLechBanGiao] ADD [GiaiDoan] nvarchar(30) NOT NULL DEFAULT N'Bàn giao';

ALTER TABLE [LenhChuyenKho] ADD [SoKienNhapKhoThucTe] int NULL;

CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao] ([MaLenhChuyen]) WHERE [TrangThai] = N'Chờ xử lý';

CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen_GiaiDoan] ON [SaiLechBanGiao] ([MaLenhChuyen], [GiaiDoan]);

ALTER TABLE [SaiLechBanGiao] ADD CONSTRAINT [CK_SaiLechBanGiao_GiaiDoan] CHECK ([GiaiDoan] IN (N'Nhận vận chuyển', N'Bàn giao', N'Nhập kho đích'));

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [CK_LenhChuyenKho_SoKien] CHECK (([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0) AND ([SoKienNhapKhoThucTe] IS NULL OR [SoKienNhapKhoThucTe] >= 0));

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261203092534_AddTransferStageDiscrepancies', N'10.0.16');

COMMIT;
GO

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

DECLARE @var1 nvarchar(max);
SELECT @var1 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[NhatKyHeThong]') AND [c].[name] = N'MaNhanVien');
IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT ' + @var1 + ';');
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

