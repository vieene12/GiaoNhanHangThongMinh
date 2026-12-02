using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseInventoryControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "DonHang",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateTable(
                name: "PhanCongKho",
                columns: table => new
                {
                    MaPhanCongKho = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaNhanVien = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaKhoHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NgayBatDau = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NgayKetThuc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhanCongKho", x => x.MaPhanCongKho);
                    table.ForeignKey(
                        name: "FK_PhanCongKho_KhoHang_MaKhoHang",
                        column: x => x.MaKhoHang,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhanCongKho_NhanVien_MaNhanVien",
                        column: x => x.MaNhanVien,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TonKho",
                columns: table => new
                {
                    MaKhoHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaDonHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SoLuongKienHang = table.Column<int>(type: "int", nullable: false),
                    KhoiLuongThucTe = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    ViTriLuuTru = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ThoiGianCapNhat = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TonKho", x => new { x.MaKhoHang, x.MaDonHang });
                    table.ForeignKey(
                        name: "FK_TonKho_DonHang_MaDonHang",
                        column: x => x.MaDonHang,
                        principalTable: "DonHang",
                        principalColumn: "MaDonHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TonKho_KhoHang_MaKhoHang",
                        column: x => x.MaKhoHang,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "XuatKho",
                columns: table => new
                {
                    MaXuatKho = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaDonHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaKhoHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaNhanVien = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaHanhTrinh = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ThoiGianXuat = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SoLuongKienHang = table.Column<int>(type: "int", nullable: false),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_XuatKho", x => x.MaXuatKho);
                    table.ForeignKey(
                        name: "FK_XuatKho_DonHang_MaDonHang",
                        column: x => x.MaDonHang,
                        principalTable: "DonHang",
                        principalColumn: "MaDonHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XuatKho_HanhTrinhDonHang_MaHanhTrinh",
                        column: x => x.MaHanhTrinh,
                        principalTable: "HanhTrinhDonHang",
                        principalColumn: "MaHanhTrinh",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XuatKho_KhoHang_MaKhoHang",
                        column: x => x.MaKhoHang,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_XuatKho_NhanVien_MaNhanVien",
                        column: x => x.MaNhanVien,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            // Backfill current stock from the latest historical receipt of each order.
            // No historical outbound document is fabricated; orders already outside a
            // warehouse are marked as exported only to keep current stock accurate.
            migrationBuilder.Sql(@"
WITH LatestReceipt AS
(
    SELECT n.*,
           ROW_NUMBER() OVER
           (
               PARTITION BY n.MaDonHang
               ORDER BY n.ThoiGianNhap DESC, n.MaNhapKho DESC
           ) AS rn
    FROM NhapKho n
)
INSERT INTO TonKho
(
    MaKhoHang, MaDonHang, SoLuongKienHang, KhoiLuongThucTe,
    ViTriLuuTru, TrangThai, ThoiGianCapNhat
)
SELECT
    n.MaKhoHang,
    n.MaDonHang,
    CASE WHEN ISNULL(n.SoLuongKienHang, 0) > 0 THEN n.SoLuongKienHang ELSE 1 END,
    CASE WHEN ISNULL(n.KhoiLuongThucTe, 0) > 0 THEN n.KhoiLuongThucTe ELSE d.TongKhoiLuong END,
    n.ViTriLuuTru,
    CASE WHEN d.TrangThaiDonHang IN (N'Đã nhập kho', N'Đã phân công')
         THEN N'Trong kho' ELSE N'Đã xuất' END,
    n.ThoiGianNhap
FROM LatestReceipt n
INNER JOIN DonHang d ON d.MaDonHang = n.MaDonHang
WHERE n.rn = 1;");

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongKho_MaKhoHang",
                table: "PhanCongKho",
                column: "MaKhoHang");

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongKho_MaNhanVien_MaKhoHang_NgayBatDau",
                table: "PhanCongKho",
                columns: new[] { "MaNhanVien", "MaKhoHang", "NgayBatDau" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TonKho_MaDonHang",
                table: "TonKho",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] = N'Trong kho'");

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaDonHang",
                table: "XuatKho",
                column: "MaDonHang");

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaHanhTrinh",
                table: "XuatKho",
                column: "MaHanhTrinh",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaKhoHang",
                table: "XuatKho",
                column: "MaKhoHang");

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaNhanVien",
                table: "XuatKho",
                column: "MaNhanVien");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhanCongKho");

            migrationBuilder.DropTable(
                name: "TonKho");

            migrationBuilder.DropTable(
                name: "XuatKho");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "DonHang");
        }
    }
}
