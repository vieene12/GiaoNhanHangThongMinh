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
                IF EXISTS (
                    SELECT 1
                    FROM HanhTrinhDonHang
                    WHERE MaDotGiaoHang IS NULL
                      AND TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao')
                    GROUP BY MaNhanVien
                    HAVING COUNT(*) > 20
                )
                    THROW 51000, N'Không thể chuyển đổi: một Shipper đang có quá 20 hành trình hoạt động.', 1;

                IF EXISTS (
                    SELECT 1 FROM HanhTrinhDonHang
                    WHERE MaDotGiaoHang IS NULL
                      AND TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao')
                )
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM CaLamViec WHERE MaCa = N'CA_TOBE_LEGACY')
                        INSERT INTO CaLamViec (MaCa, TenCa, GioBatDau, GioKetThuc)
                        VALUES (N'CA_TOBE_LEGACY', N'Ca chuyển đổi dữ liệu TO-BE', '19000101 00:00:00', '19000101 23:59:59');

                    INSERT INTO PhanCongCa (MaPhanCongCa, MaCa, MaNhanVien, NgayLam, TrangThai, GioVaoThucTe)
                    SELECT N'PCC' + LEFT(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''), 15),
                           N'CA_TOBE_LEGACY', h.MaNhanVien, CONVERT(date, GETDATE()), N'Đã phân công', GETDATE()
                    FROM HanhTrinhDonHang h
                    WHERE h.MaDotGiaoHang IS NULL
                      AND h.TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao')
                    GROUP BY h.MaNhanVien;

                    INSERT INTO DotGiaoHang (MaDotGiaoHang, MaPhanCongCa, SoThuTu, TrangThai, ThoiGianMo, ThoiGianDong)
                    SELECT N'DGH' + LEFT(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''), 15),
                           p.MaPhanCongCa, 1, N'Đang mở', GETDATE(), NULL
                    FROM PhanCongCa p
                    WHERE p.MaCa = N'CA_TOBE_LEGACY'
                      AND p.NgayLam = CONVERT(date, GETDATE())
                      AND EXISTS (
                          SELECT 1 FROM HanhTrinhDonHang h
                          WHERE h.MaNhanVien = p.MaNhanVien
                            AND h.MaDotGiaoHang IS NULL
                            AND h.TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao'));

                    UPDATE h
                    SET MaDotGiaoHang = d.MaDotGiaoHang
                    FROM HanhTrinhDonHang h
                    INNER JOIN PhanCongCa p ON p.MaNhanVien = h.MaNhanVien
                        AND p.MaCa = N'CA_TOBE_LEGACY'
                        AND p.NgayLam = CONVERT(date, GETDATE())
                    INNER JOIN DotGiaoHang d ON d.MaPhanCongCa = p.MaPhanCongCa
                    WHERE h.MaDotGiaoHang IS NULL
                      AND h.TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao');
                END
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
