using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFailedDeliveryAndCodSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaNguoiDoiSoat",
                table: "ThanhToan",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiNhanNop",
                table: "ThanhToan",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianDoiSoat",
                table: "ThanhToan",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianNop",
                table: "ThanhToan",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaKhoHoan",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianXuLyThatBai",
                table: "HanhTrinhDonHang",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TrangThaiXuLyThatBai",
                table: "HanhTrinhDonHang",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE HanhTrinhDonHang
                SET TrangThaiXuLyThatBai = N'Chờ hoàn kho'
                WHERE TrangThai = N'Giao hàng thất bại'
                  AND TrangThaiXuLyThatBai IS NULL;

                UPDATE ThanhToan
                SET TrangThaiThanhToan = N'Đã thu hộ'
                WHERE PhuongThucThanhToan IN (N'COD', N'Tiền mặt (COD)')
                  AND (TrangThaiThanhToan IS NULL
                       OR TrangThaiThanhToan NOT IN (N'Đã thu hộ', N'Đã nộp', N'Đã đối soát'));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_MaNguoiDoiSoat",
                table: "ThanhToan",
                column: "MaNguoiDoiSoat");

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_MaNguoiNhanNop",
                table: "ThanhToan",
                column: "MaNguoiNhanNop");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaKhoHoan",
                table: "HanhTrinhDonHang",
                column: "MaKhoHoan");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang",
                column: "MaNguoiXuLyThatBai");

            migrationBuilder.AddForeignKey(
                name: "FK_HanhTrinhDonHang_KhoHang_MaKhoHoan",
                table: "HanhTrinhDonHang",
                column: "MaKhoHoan",
                principalTable: "KhoHang",
                principalColumn: "MaKhoHang",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_HanhTrinhDonHang_NhanVien_MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang",
                column: "MaNguoiXuLyThatBai",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ThanhToan_NhanVien_MaNguoiDoiSoat",
                table: "ThanhToan",
                column: "MaNguoiDoiSoat",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ThanhToan_NhanVien_MaNguoiNhanNop",
                table: "ThanhToan",
                column: "MaNguoiNhanNop",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HanhTrinhDonHang_KhoHang_MaKhoHoan",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropForeignKey(
                name: "FK_HanhTrinhDonHang_NhanVien_MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropForeignKey(
                name: "FK_ThanhToan_NhanVien_MaNguoiDoiSoat",
                table: "ThanhToan");

            migrationBuilder.DropForeignKey(
                name: "FK_ThanhToan_NhanVien_MaNguoiNhanNop",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_ThanhToan_MaNguoiDoiSoat",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_ThanhToan_MaNguoiNhanNop",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaKhoHoan",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "MaNguoiDoiSoat",
                table: "ThanhToan");

            migrationBuilder.DropColumn(
                name: "MaNguoiNhanNop",
                table: "ThanhToan");

            migrationBuilder.DropColumn(
                name: "ThoiGianDoiSoat",
                table: "ThanhToan");

            migrationBuilder.DropColumn(
                name: "ThoiGianNop",
                table: "ThanhToan");

            migrationBuilder.DropColumn(
                name: "MaKhoHoan",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "MaNguoiXuLyThatBai",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "ThoiGianXuLyThatBai",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropColumn(
                name: "TrangThaiXuLyThatBai",
                table: "HanhTrinhDonHang");
        }
    }
}
