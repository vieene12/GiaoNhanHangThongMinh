using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class CompleteDeliveryShiftOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [HanhTrinhDonHang] WHERE [TrangThai] IS NULL OR [TrangThai] NOT IN
                    (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao',
                     N'Giao hàng thành công', N'Giao hàng thất bại', N'Thành công', N'Đã thu hồi phân công'))
                    THROW 51000, N'Unrecognized historical journey state; manual review required before counting attempts.', 1;
                IF EXISTS (SELECT 1 FROM [HanhTrinhDonHang]
                    WHERE [TrangThai] IN (N'Giao hàng thành công', N'Giao hàng thất bại', N'Thành công')
                    AND [ThoiGianTiepNhan] IS NULL)
                    THROW 51000, N'Historical outcome has no acceptance time; manual review required before ordering attempts.', 1;
                """);

            migrationBuilder.AddColumn<DateTime>(
                name: "ChoPhepNhanDen",
                table: "PhanCongCa",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CodDangGiuLucChot",
                table: "PhanCongCa",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GhiChuBanGiao",
                table: "PhanCongCa",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "GioRaThucTe",
                table: "PhanCongCa",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GioiHanKhoiLuong",
                table: "PhanCongCa",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LyDoGiaHan",
                table: "PhanCongCa",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiChot",
                table: "PhanCongCa",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiGiaHan",
                table: "PhanCongCa",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "PhanCongCa",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianChot",
                table: "PhanCongCa",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaBanGiaoNhiemVu",
                table: "NhapKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LanGiao",
                table: "HanhTrinhDonHang",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LoaiNhiemVu",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "GiaoKhach");

            migrationBuilder.AddColumn<string>(
                name: "MaXuatKhoNguon",
                table: "HanhTrinhDonHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NguoiNhanThucTe",
                table: "HanhTrinhDonHang",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CodDangGiuKhiDong",
                table: "DotGiaoHang",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiDong",
                table: "DotGiaoHang",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianXuatPhat",
                table: "DotGiaoHang",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiaChiHoanNguoiGui",
                table: "DonHang",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GioiHanLanGiao",
                table: "DonHang",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LyDoHoanNguoiGui",
                table: "DonHang",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MienPhiHoan",
                table: "DonHang",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "PhiHoanNguoiGui",
                table: "DonHang",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SoDienThoaiNhanHoan",
                table: "DonHang",
                type: "nvarchar(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoLanGiaoKhach",
                table: "DonHang",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TenNguoiNhanHoan",
                table: "DonHang",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BanGiaoNhiemVu",
                columns: table => new
                {
                    MaBanGiao = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Loai = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    MaHanhTrinhNguon = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaShipperGiao = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaShipperNhan = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    MaCaNhan = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    MaNguoiDuyet = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    MaNguoiNhanKho = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    MaHanhTrinhMoi = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    SoKienDuKien = table.Column<int>(type: "int", nullable: false),
                    SoKienThucNhan = table.Column<int>(type: "int", nullable: true),
                    LyDo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GhiChuKiemDem = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ChapNhanSaiLech = table.Column<bool>(type: "bit", nullable: false),
                    ThoiGianTao = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ThoiGianDuyet = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ThoiGianGiao = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ThoiGianNhan = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BanGiaoNhiemVu", x => x.MaBanGiao);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhMoi",
                        column: x => x.MaHanhTrinhMoi,
                        principalTable: "HanhTrinhDonHang",
                        principalColumn: "MaHanhTrinh",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhNguon",
                        column: x => x.MaHanhTrinhNguon,
                        principalTable: "HanhTrinhDonHang",
                        principalColumn: "MaHanhTrinh",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_NhanVien_MaNguoiDuyet",
                        column: x => x.MaNguoiDuyet,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_NhanVien_MaNguoiNhanKho",
                        column: x => x.MaNguoiNhanKho,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_NhanVien_MaShipperGiao",
                        column: x => x.MaShipperGiao,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_NhanVien_MaShipperNhan",
                        column: x => x.MaShipperNhan,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BanGiaoNhiemVu_PhanCongCa_MaCaNhan",
                        column: x => x.MaCaNhan,
                        principalTable: "PhanCongCa",
                        principalColumn: "MaPhanCongCa",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongCa_MaNguoiChot",
                table: "PhanCongCa",
                column: "MaNguoiChot");

            migrationBuilder.CreateIndex(
                name: "IX_PhanCongCa_MaNguoiGiaHan",
                table: "PhanCongCa",
                column: "MaNguoiGiaHan");

            migrationBuilder.CreateIndex(
                name: "IX_NhapKho_MaBanGiaoNhiemVu",
                table: "NhapKho",
                column: "MaBanGiaoNhiemVu",
                unique: true,
                filter: "[MaBanGiaoNhiemVu] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaXuatKhoNguon",
                table: "HanhTrinhDonHang",
                column: "MaXuatKhoNguon");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaCaNhan",
                table: "BanGiaoNhiemVu",
                column: "MaCaNhan");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaHanhTrinhMoi",
                table: "BanGiaoNhiemVu",
                column: "MaHanhTrinhMoi");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaHanhTrinhNguon",
                table: "BanGiaoNhiemVu",
                column: "MaHanhTrinhNguon",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ bàn giao kho', N'Đã duyệt', N'Chờ nhận')");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaNguoiDuyet",
                table: "BanGiaoNhiemVu",
                column: "MaNguoiDuyet");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaNguoiNhanKho",
                table: "BanGiaoNhiemVu",
                column: "MaNguoiNhanKho");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaShipperGiao",
                table: "BanGiaoNhiemVu",
                column: "MaShipperGiao");

            migrationBuilder.CreateIndex(
                name: "IX_BanGiaoNhiemVu_MaShipperNhan",
                table: "BanGiaoNhiemVu",
                column: "MaShipperNhan");

            migrationBuilder.AddForeignKey(
                name: "FK_HanhTrinhDonHang_XuatKho_MaXuatKhoNguon",
                table: "HanhTrinhDonHang",
                column: "MaXuatKhoNguon",
                principalTable: "XuatKho",
                principalColumn: "MaXuatKho",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_NhapKho_BanGiaoNhiemVu_MaBanGiaoNhiemVu",
                table: "NhapKho",
                column: "MaBanGiaoNhiemVu",
                principalTable: "BanGiaoNhiemVu",
                principalColumn: "MaBanGiao",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PhanCongCa_NhanVien_MaNguoiChot",
                table: "PhanCongCa",
                column: "MaNguoiChot",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PhanCongCa_NhanVien_MaNguoiGiaHan",
                table: "PhanCongCa",
                column: "MaNguoiGiaHan",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);
            // EXEC defers binding new columns; legacy success is also recognized by the Admin KPI.
            migrationBuilder.Sql("""
                EXEC(N'
                UPDATE d SET SoLanGiaoKhach = c.Attempts
                FROM DonHang d JOIN (SELECT MaDonHang,COUNT(*) AS Attempts FROM HanhTrinhDonHang
                    WHERE TrangThai IN (N''Giao hàng thành công'',N''Giao hàng thất bại'',N''Thành công'') GROUP BY MaDonHang) c ON c.MaDonHang=d.MaDonHang;
                WITH attempts AS (SELECT MaHanhTrinh,ROW_NUMBER() OVER (PARTITION BY MaDonHang ORDER BY ThoiGianTiepNhan,MaHanhTrinh) AS Attempt
                    FROM HanhTrinhDonHang WHERE TrangThai IN (N''Giao hàng thành công'',N''Giao hàng thất bại'',N''Thành công''))
                UPDATE h SET LanGiao=a.Attempt FROM HanhTrinhDonHang h JOIN attempts a ON a.MaHanhTrinh=h.MaHanhTrinh;
                ');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("THROW 51000, N'Restore a verified backup or apply a forward migration; shift, handover and delivery history must be preserved.', 1;");
        }
    }
}
