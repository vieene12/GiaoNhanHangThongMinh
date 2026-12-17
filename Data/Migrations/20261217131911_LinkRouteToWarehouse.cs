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
            migrationBuilder.DropForeignKey(
                name: "FK_TuyenGiao_KhoHang_MaKhoHang",
                table: "TuyenGiao");

            migrationBuilder.DropIndex(
                name: "IX_TuyenGiao_MaKhoHang",
                table: "TuyenGiao");

            migrationBuilder.DropColumn(
                name: "MaKhoHang",
                table: "TuyenGiao");
        }
    }
}
