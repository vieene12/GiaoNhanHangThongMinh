using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWarehouseInspectionAndFeeApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT [MaDonHang] FROM [TonKho]
                    WHERE [TrangThai] IN (N'Trong kho', N'Tạm giữ')
                    GROUP BY [MaDonHang] HAVING COUNT_BIG(*) > 1)
                    THROW 51000, N'Duplicate held inventory; review manually before creating the unique index.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_NhatKyHeThong_NhanVien_MaNhanVien",
                table: "NhatKyHeThong");

            migrationBuilder.DropCheckConstraint(
                name: "CK_XuatKho_MotLoaiHanhTrinh",
                table: "XuatKho");

            migrationBuilder.DropIndex(
                name: "IX_TonKho_MaDonHang",
                table: "TonKho");

            migrationBuilder.AddColumn<string>(
                name: "GhiChu",
                table: "XuatKho",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "MaNhanVien",
                table: "NhatKyHeThong",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "NhatKyHeThong",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LyDoTuChoiNhan",
                table: "HanhTrinhDonHang",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoKienTuChoiNhan",
                table: "HanhTrinhDonHang",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianTuChoiNhan",
                table: "HanhTrinhDonHang",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CanCuTinhPhi",
                table: "DonHang",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "KhoiLuongKhaiBao",
                table: "DonHang",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "KhoiLuongThucTe",
                table: "DonHang",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "KhoiLuongTinhCuoc",
                table: "DonHang",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LuuYXuLy",
                table: "DonHang",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaPhanLoaiHang",
                table: "DonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PhiChinhThuc",
                table: "DonHang",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PhiTamTinh",
                table: "DonHang",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PhienBanPhi",
                table: "DonHang",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianXacNhanPhi",
                table: "DonHang",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrangThaiXacNhanPhi",
                table: "DonHang",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KiemDinhHang",
                columns: table => new
                {
                    MaKiemDinh = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaDonHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaNhanVien = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaKhoHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaPhanLoaiHang = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SoKien = table.Column<int>(type: "int", nullable: false),
                    KhoiLuong = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    KetQua = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    BaoBi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TinhTrang = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    GhiChu = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    LuuYXuLy = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DaGiuHang = table.Column<bool>(type: "bit", nullable: false),
                    PhienBan = table.Column<int>(type: "int", nullable: false),
                    ThoiGian = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PhiChinhThuc = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CanCuTinhPhi = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KiemDinhHang", x => x.MaKiemDinh);
                    table.ForeignKey(
                        name: "FK_KiemDinhHang_DonHang_MaDonHang",
                        column: x => x.MaDonHang,
                        principalTable: "DonHang",
                        principalColumn: "MaDonHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_KiemDinhHang_KhoHang_MaKhoHang",
                        column: x => x.MaKhoHang,
                        principalTable: "KhoHang",
                        principalColumn: "MaKhoHang",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_KiemDinhHang_NhanVien_MaNhanVien",
                        column: x => x.MaNhanVien,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_XuatKho_MotLoaiHanhTrinh",
                table: "XuatKho",
                sql: "([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N'Trả người gửi tại kho')");

            migrationBuilder.CreateIndex(
                name: "IX_TonKho_MaDonHang",
                table: "TonKho",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Trong kho', N'Tạm giữ')");

            migrationBuilder.CreateIndex(
                name: "IX_NhatKyHeThong_UserId",
                table: "NhatKyHeThong",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_DonHang_MaPhanLoaiHang",
                table: "DonHang",
                column: "MaPhanLoaiHang");

            migrationBuilder.CreateIndex(
                name: "IX_KiemDinhHang_MaDonHang_PhienBan",
                table: "KiemDinhHang",
                columns: new[] { "MaDonHang", "PhienBan" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KiemDinhHang_MaKhoHang",
                table: "KiemDinhHang",
                column: "MaKhoHang");

            migrationBuilder.CreateIndex(
                name: "IX_KiemDinhHang_MaNhanVien",
                table: "KiemDinhHang",
                column: "MaNhanVien");

            migrationBuilder.AddForeignKey(
                name: "FK_DonHang_NhomHang_MaPhanLoaiHang",
                table: "DonHang",
                column: "MaPhanLoaiHang",
                principalTable: "NhomHang",
                principalColumn: "MaNhomHang",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_NhatKyHeThong_NguoiDung_UserId",
                table: "NhatKyHeThong",
                column: "UserId",
                principalTable: "NguoiDung",
                principalColumn: "MaNguoiDung",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_NhatKyHeThong_NhanVien_MaNhanVien",
                table: "NhatKyHeThong",
                column: "MaNhanVien",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien");
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_THUONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_THUONG',N'Hàng thông thường',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_DEVO') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_DEVO',N'Hàng dễ vỡ',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_LONG') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_LONG',N'Hàng chất lỏng',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CONGKENH') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CONGKENH',N'Hàng cồng kềnh',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_GIATRI') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_GIATRI',N'Hàng giá trị cao',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_BAOQUAN') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_BAOQUAN',N'Hàng cần điều kiện bảo quản đặc biệt',N'Phân loại xử lý; chưa có phụ phí');
                IF NOT EXISTS (SELECT 1 FROM NhomHang WHERE MaNhomHang=N'XL_CAM') INSERT INTO NhomHang (MaNhomHang,TenNhomHang,MoTa) VALUES (N'XL_CAM',N'Hàng không được phép vận chuyển',N'Phân loại xử lý; chưa có phụ phí');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 51000, N'Restore a verified backup or apply a forward migration; inspection, fee approval and warehouse documents must be preserved.', 1;");
        }
    }
}
