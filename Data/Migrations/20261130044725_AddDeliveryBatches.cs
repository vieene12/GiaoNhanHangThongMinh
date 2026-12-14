using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PhanCongCa_MaCa",
                table: "PhanCongCa");

            migrationBuilder.AddColumn<string>(
                name: "MaDotGiaoHang",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DotGiaoHang",
                columns: table => new
                {
                    MaDotGiaoHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaPhanCongCa = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SoThuTu = table.Column<int>(type: "int", nullable: false),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ThoiGianMo = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ThoiGianDong = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DotGiaoHang", x => x.MaDotGiaoHang);
                    table.CheckConstraint("CK_DotGiaoHang_SoThuTu", "[SoThuTu] > 0");
                    table.ForeignKey(
                        name: "FK_DotGiaoHang_PhanCongCa_MaPhanCongCa",
                        column: x => x.MaPhanCongCa,
                        principalTable: "PhanCongCa",
                        principalColumn: "MaPhanCongCa",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE MaDotGiaoHang IS NULL
                    AND TrangThai IN (N'Chờ shipper lấy',N'Chờ shipper lấy hàng',N'Đang giao'))
                    THROW 51000,N'Active legacy journeys need a verified shift/batch mapping; do not fabricate attendance timestamps.',1;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongCa_MaCa_MaNhanVien_NgayLam",
                table: "PhanCongCa",
                columns: new[] { "MaCa", "MaNhanVien", "NgayLam" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDotGiaoHang_MaDonHang",
                table: "HanhTrinhDonHang",
                columns: new[] { "MaDotGiaoHang", "MaDonHang" },
                unique: true,
                filter: "[MaDotGiaoHang] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa",
                table: "DotGiaoHang",
                column: "MaPhanCongCa",
                unique: true,
                filter: "[TrangThai] = N'Đang mở'");

            migrationBuilder.CreateIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa_SoThuTu",
                table: "DotGiaoHang",
                columns: new[] { "MaPhanCongCa", "SoThuTu" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_HanhTrinhDonHang_DotGiaoHang_MaDotGiaoHang",
                table: "HanhTrinhDonHang",
                column: "MaDotGiaoHang",
                principalTable: "DotGiaoHang",
                principalColumn: "MaDotGiaoHang",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HanhTrinhDonHang_DotGiaoHang_MaDotGiaoHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropTable(
                name: "DotGiaoHang");

            migrationBuilder.Sql(
                """
                DELETE FROM PhanCongCa WHERE MaCa = N'CA_TOBE_LEGACY';
                DELETE FROM CaLamViec WHERE MaCa = N'CA_TOBE_LEGACY';
                """);

            migrationBuilder.DropIndex(
                name: "IX_PhanCongCa_MaCa_MaNhanVien_NgayLam",
                table: "PhanCongCa");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDotGiaoHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "MaDotGiaoHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongCa_MaCa",
                table: "PhanCongCa",
                column: "MaCa");
        }
    }
}
