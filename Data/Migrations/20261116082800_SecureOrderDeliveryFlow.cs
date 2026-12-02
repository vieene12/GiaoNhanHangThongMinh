using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class SecureOrderDeliveryFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ThanhToan_MaDonHang",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.AddColumn<decimal>(
                name: "SoTienCOD",
                table: "DonHang",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_MaDonHang",
                table: "ThanhToan",
                column: "MaDonHang",
                unique: true,
                filter: "[PhuongThucThanhToan] IN (N'COD', N'Tiền mặt (COD)')");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ThanhToan_MaDonHang",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "SoTienCOD",
                table: "DonHang");

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_MaDonHang",
                table: "ThanhToan",
                column: "MaDonHang");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang",
                column: "MaDonHang");
        }
    }
}
