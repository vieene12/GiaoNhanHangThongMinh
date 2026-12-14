using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class MergeShipperRolesAndSeparateDeliveryHandover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT [MaDonHang] FROM [HanhTrinhDonHang]
                    WHERE [TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao')
                    GROUP BY [MaDonHang] HAVING COUNT_BIG(*) > 1)
                    THROW 51000, N'Duplicate active journeys; review manually before creating the unique index.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.AddColumn<string>(
                name: "MaHanhTrinhThuHoi",
                table: "NhapKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaPhanCongCa",
                table: "LenhChuyenKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "HanhTrinhDonHang",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<int>(
                name: "SoKienThucNhan",
                table: "HanhTrinhDonHang",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianNhanHang",
                table: "HanhTrinhDonHang",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "DotGiaoHang",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateTable(
                name: "LuuTruChuyenDoiVaiTro",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoaiDuLieu = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    KhoaDuLieu = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DuLieuJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LuuTruChuyenDoiVaiTro", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NhapKho_MaHanhTrinhThuHoi",
                table: "NhapKho",
                column: "MaHanhTrinhThuHoi",
                unique: true,
                filter: "[MaHanhTrinhThuHoi] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaPhanCongCa",
                table: "LenhChuyenKho",
                column: "MaPhanCongCa");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao')");

            migrationBuilder.AddForeignKey(
                name: "FK_LenhChuyenKho_PhanCongCa_MaPhanCongCa",
                table: "LenhChuyenKho",
                column: "MaPhanCongCa",
                principalTable: "PhanCongCa",
                principalColumn: "MaPhanCongCa",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_NhapKho_HanhTrinhDonHang_MaHanhTrinhThuHoi",
                table: "NhapKho",
                column: "MaHanhTrinhThuHoi",
                principalTable: "HanhTrinhDonHang",
                principalColumn: "MaHanhTrinh",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 51000, N'Restore a verified backup or apply a forward migration; do not discard role archives or handover history.', 1;");
        }
    }
}
