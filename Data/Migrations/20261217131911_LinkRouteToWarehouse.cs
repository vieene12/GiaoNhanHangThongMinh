using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class LinkRouteToWarehouse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaKhoHang",
                table: "TuyenGiao",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TuyenGiao_MaKhoHang",
                table: "TuyenGiao",
                column: "MaKhoHang");

            migrationBuilder.AddForeignKey(
                name: "FK_TuyenGiao_KhoHang_MaKhoHang",
                table: "TuyenGiao",
                column: "MaKhoHang",
                principalTable: "KhoHang",
                principalColumn: "MaKhoHang",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 51000, N'Forward-only migration: restore from backup instead of downgrading LinkRouteToWarehouse.', 1;");
        }
    }
}
