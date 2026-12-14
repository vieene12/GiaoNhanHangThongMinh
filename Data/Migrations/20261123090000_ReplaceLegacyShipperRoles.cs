using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261123090000_ReplaceLegacyShipperRoles")]
public partial class ReplaceLegacyShipperRoles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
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
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            THROW 51000, N'Không thể rollback tự động: WarehouseStaff và Shipper đã được gộp thành WarehouseShipper nên không thể khôi phục chính xác quyền cũ.', 1;
            """);
    }
}
