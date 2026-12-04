using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferStageDiscrepancies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen",
                table: "SaiLechBanGiao");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho");

            migrationBuilder.AddColumn<string>(
                name: "GiaiDoan",
                table: "SaiLechBanGiao",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Bàn giao");

            migrationBuilder.AddColumn<int>(
                name: "SoKienNhapKhoThucTe",
                table: "LenhChuyenKho",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen",
                table: "SaiLechBanGiao",
                column: "MaLenhChuyen",
                unique: true,
                filter: "[TrangThai] = N'Chờ xử lý'");

            migrationBuilder.CreateIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen_GiaiDoan",
                table: "SaiLechBanGiao",
                columns: new[] { "MaLenhChuyen", "GiaiDoan" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaiLechBanGiao_GiaiDoan",
                table: "SaiLechBanGiao",
                sql: "[GiaiDoan] IN (N'Nhận vận chuyển', N'Bàn giao', N'Nhập kho đích')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho",
                sql: "([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0) AND ([SoKienNhapKhoThucTe] IS NULL OR [SoKienNhapKhoThucTe] >= 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [SaiLechBanGiao] WHERE [GiaiDoan] <> N'Bàn giao')
   OR EXISTS (SELECT 1 FROM [LenhChuyenKho] WHERE [SoKienNhapKhoThucTe] IS NOT NULL)
    THROW 51000, N'Cannot downgrade: stage-specific transfer records require manual preservation.', 1;");

            migrationBuilder.DropIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen",
                table: "SaiLechBanGiao");

            migrationBuilder.DropIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen_GiaiDoan",
                table: "SaiLechBanGiao");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaiLechBanGiao_GiaiDoan",
                table: "SaiLechBanGiao");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "GiaiDoan",
                table: "SaiLechBanGiao");

            migrationBuilder.DropColumn(
                name: "SoKienNhapKhoThucTe",
                table: "LenhChuyenKho");

            migrationBuilder.CreateIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen",
                table: "SaiLechBanGiao",
                column: "MaLenhChuyen",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho",
                sql: "([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0)");
        }
    }
}
