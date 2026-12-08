BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    DROP INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [NhapKho] ADD [MaHanhTrinhThuHoi] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [LenhChuyenKho] ADD [MaPhanCongCa] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [SoKienThucNhan] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianNhanHang] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [DotGiaoHang] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    CREATE TABLE [LuuTruChuyenDoiVaiTro] (
        [Id] bigint NOT NULL IDENTITY,
        [LoaiDuLieu] nvarchar(30) NOT NULL,
        [KhoaDuLieu] nvarchar(1000) NOT NULL,
        [DuLieuJson] nvarchar(max) NOT NULL,
        [ThoiGian] datetime2 NOT NULL,
        CONSTRAINT [PK_LuuTruChuyenDoiVaiTro] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_NhapKho_MaHanhTrinhThuHoi] ON [NhapKho] ([MaHanhTrinhThuHoi]) WHERE [MaHanhTrinhThuHoi] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    CREATE INDEX [IX_LenhChuyenKho_MaPhanCongCa] ON [LenhChuyenKho] ([MaPhanCongCa]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N''Chờ Admin xuất kho'', N''Chờ shipper lấy'', N''Chờ shipper lấy hàng'', N''Đã nhận hàng'', N''Đang giao'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_HanhTrinhDonHang_MaHanhTrinhThuHoi] FOREIGN KEY ([MaHanhTrinhThuHoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    IF EXISTS (SELECT 1 FROM [VaiTro] WHERE [TenVaiTroChuanHoa] NOT IN
        (N'ADMIN', N'CUSTOMER', N'SHIPPER', N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF'))
        THROW 51000, N'Có vai trò ngoài phạm vi chuyển đổi. Kiểm tra trước khi tiếp tục.', 1;

    DECLARE @Legacy TABLE ([Id] nvarchar(450) PRIMARY KEY);
    INSERT INTO @Legacy SELECT [MaVaiTro] FROM [VaiTro]
        WHERE [TenVaiTroChuanHoa] IN (N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF');
    DECLARE @Shippers TABLE ([Id] nvarchar(450) PRIMARY KEY);
    INSERT INTO @Shippers SELECT DISTINCT ur.[UserId] FROM [NguoiDung_VaiTro] ur
        JOIN [VaiTro] r ON r.[MaVaiTro] = ur.[RoleId]
        WHERE r.[TenVaiTroChuanHoa] IN (N'SHIPPER', N'WAREHOUSESHIPPER', N'INTERWAREHOUSESHIPPER', N'WAREHOUSESTAFF');

    IF EXISTS (SELECT 1 FROM [NguoiDung_VaiTro] ur JOIN [VaiTro] r ON r.[MaVaiTro] = ur.[RoleId]
        WHERE ur.[UserId] IN (SELECT [Id] FROM @Shippers) AND r.[TenVaiTroChuanHoa] IN (N'ADMIN', N'CUSTOMER'))
        THROW 51000, N'Tài khoản có đồng thời quyền Shipper và Admin/Customer. Cần duyệt thủ công, không tự nâng quyền.', 1;
    IF EXISTS (SELECT 1 FROM [NhanVien] n WHERE n.[UserId] IS NOT NULL AND
        ((n.[ChucVu] IN (N'WarehouseShipper', N'InterWarehouseShipper', N'WarehouseStaff', N'Shipper')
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
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207063047_MergeShipperRolesAndSeparateDeliveryHandover', N'10.0.8');
END;

COMMIT;
GO

