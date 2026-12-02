using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExplicitDeliveryRoute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaTuyen",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaTuyen",
                table: "HanhTrinhDonHang",
                column: "MaTuyen");

            migrationBuilder.AddForeignKey(
                name: "FK_HanhTrinhDonHang_TuyenGiao_MaTuyen",
                table: "HanhTrinhDonHang",
                column: "MaTuyen",
                principalTable: "TuyenGiao",
                principalColumn: "MaTuyen",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HanhTrinhDonHang_TuyenGiao_MaTuyen",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaTuyen",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "MaTuyen",
                table: "HanhTrinhDonHang");
        }
    }
}
