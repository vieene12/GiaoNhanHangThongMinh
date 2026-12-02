using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWarehouseTransferOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LenhChuyenKho",
                columns: table => new
                {
                    MaLenhChuyen = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaDonHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaKhoNguon = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaKhoDich = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaShipperLienKho = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaNguoiTao = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ThoiGianTao = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TrangThai = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LenhChuyenKho", x => x.MaLenhChuyen);
                    table.CheckConstraint("CK_LenhChuyenKho_KhoNguonKhacKhoDich", "[MaKhoNguon] <> [MaKhoDich]");
                    table.ForeignKey(
                        name: "FK_LenhChuyenKho_DonHang_MaDonHang",
                        column: x => x.MaDonHang,
                        principalTable: "DonHang",
                        principalColumn: "MaDonHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LenhChuyenKho_KhoHang_MaKhoDich",
                        column: x => x.MaKhoDich,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LenhChuyenKho_KhoHang_MaKhoNguon",
                        column: x => x.MaKhoNguon,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LenhChuyenKho_NhanVien_MaNguoiTao",
                        column: x => x.MaNguoiTao,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LenhChuyenKho_NhanVien_MaShipperLienKho",
                        column: x => x.MaShipperLienKho,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaDonHang",
                table: "LenhChuyenKho",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ nhận vận chuyển', N'Đã nhận vận chuyển', N'Đang vận chuyển', N'Đã bàn giao', N'Chờ nhập kho đích')");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaKhoDich",
                table: "LenhChuyenKho",
                column: "MaKhoDich");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaKhoNguon",
                table: "LenhChuyenKho",
                column: "MaKhoNguon");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaNguoiTao",
                table: "LenhChuyenKho",
                column: "MaNguoiTao");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaShipperLienKho",
                table: "LenhChuyenKho",
                column: "MaShipperLienKho");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LenhChuyenKho");
        }
    }
}
