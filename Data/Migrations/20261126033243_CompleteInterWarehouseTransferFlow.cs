using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class CompleteInterWarehouseTransferFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [LenhChuyenKho] WHERE [TrangThai] IN
                    (N'Đã nhận vận chuyển',N'Đang vận chuyển',N'Đã bàn giao',N'Chờ nhập kho đích'))
                    THROW 51000,N'Legacy transfers with custody require manual document review; do not reset them to awaiting export.',1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_XuatKho_MaHanhTrinh",
                table: "XuatKho");

            migrationBuilder.DropIndex(
                name: "IX_LenhChuyenKho_MaDonHang",
                table: "LenhChuyenKho");

            migrationBuilder.AlterColumn<string>(
                name: "MaHanhTrinh",
                table: "XuatKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<string>(
                name: "MaLenhChuyen",
                table: "XuatKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaLenhTruoc",
                table: "LenhChuyenKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiNhapKhoDich",
                table: "LenhChuyenKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaNguoiXuatKho",
                table: "LenhChuyenKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoKienBanGiaoThucTe",
                table: "LenhChuyenKho",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoKienShipperNhan",
                table: "LenhChuyenKho",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoKienXuat",
                table: "LenhChuyenKho",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoThuTuChang",
                table: "LenhChuyenKho",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianBanGiao",
                table: "LenhChuyenKho",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianNhanVanChuyen",
                table: "LenhChuyenKho",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianNhapKhoDich",
                table: "LenhChuyenKho",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThoiGianXuatKho",
                table: "LenhChuyenKho",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE [LenhChuyenKho]
                SET [TrangThai] = N'Chờ xác nhận xuất kho'
                WHERE [TrangThai] IN (
                    N'Chờ nhận vận chuyển',
                    N'Đã nhận vận chuyển',
                    N'Đang vận chuyển',
                    N'Đã bàn giao',
                    N'Chờ nhập kho đích');

                WITH [OrderedTransfers] AS
                (
                    SELECT
                        [MaLenhChuyen],
                        ROW_NUMBER() OVER (
                            PARTITION BY [MaDonHang]
                            ORDER BY [ThoiGianTao], [MaLenhChuyen]) AS [SoThuTuChang],
                        LAG([MaLenhChuyen]) OVER (
                            PARTITION BY [MaDonHang]
                            ORDER BY [ThoiGianTao], [MaLenhChuyen]) AS [MaLenhTruoc]
                    FROM [LenhChuyenKho]
                )
                UPDATE [Transfer]
                SET
                    [Transfer].[SoThuTuChang] = [Ordered].[SoThuTuChang],
                    [Transfer].[MaLenhTruoc] = [Ordered].[MaLenhTruoc]
                FROM [LenhChuyenKho] AS [Transfer]
                INNER JOIN [OrderedTransfers] AS [Ordered]
                    ON [Transfer].[MaLenhChuyen] = [Ordered].[MaLenhChuyen];
                """);

            migrationBuilder.CreateTable(
                name: "SaiLechBanGiao",
                columns: table => new
                {
                    MaSaiLech = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MaLenhChuyen = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SoKienDuKien = table.Column<int>(type: "int", nullable: false),
                    SoKienThucNhan = table.Column<int>(type: "int", nullable: false),
                    ChenhLech = table.Column<int>(type: "int", nullable: false),
                    LoaiSaiLech = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MoTa = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    HuongXuLy = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    TrangThai = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ThoiGianGhiNhan = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ThoiGianXuLy = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MaNguoiXuLy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaiLechBanGiao", x => x.MaSaiLech);
                    table.CheckConstraint("CK_SaiLechBanGiao_ChenhLech", "[ChenhLech] = [SoKienThucNhan] - [SoKienDuKien] AND [ChenhLech] <> 0 AND [SoKienDuKien] > 0 AND [SoKienThucNhan] >= 0");
                    table.ForeignKey(
                        name: "FK_SaiLechBanGiao_LenhChuyenKho_MaLenhChuyen",
                        column: x => x.MaLenhChuyen,
                        principalTable: "LenhChuyenKho",
                        principalColumn: "MaLenhChuyen",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SaiLechBanGiao_NhanVien_MaNguoiXuLy",
                        column: x => x.MaNguoiXuLy,
                        principalTable: "NhanVien",
                        principalColumn: "MaNhanVien",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaHanhTrinh",
                table: "XuatKho",
                column: "MaHanhTrinh",
                unique: true,
                filter: "[MaHanhTrinh] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaLenhChuyen",
                table: "XuatKho",
                column: "MaLenhChuyen",
                unique: true,
                filter: "[MaLenhChuyen] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_XuatKho_MotLoaiHanhTrinh",
                table: "XuatKho",
                sql: "([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaDonHang",
                table: "LenhChuyenKho",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ xác nhận xuất kho', N'Chờ Shipper liên kho nhận', N'Đang vận chuyển', N'Chờ xử lý sai lệch', N'Chờ nhập kho đích')");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaLenhTruoc",
                table: "LenhChuyenKho",
                column: "MaLenhTruoc",
                unique: true,
                filter: "[MaLenhTruoc] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaNguoiNhapKhoDich",
                table: "LenhChuyenKho",
                column: "MaNguoiNhapKhoDich");

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaNguoiXuatKho",
                table: "LenhChuyenKho",
                column: "MaNguoiXuatKho");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho",
                sql: "([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LenhChuyenKho_SoThuTuChang",
                table: "LenhChuyenKho",
                sql: "[SoThuTuChang] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_SaiLechBanGiao_MaLenhChuyen",
                table: "SaiLechBanGiao",
                column: "MaLenhChuyen",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaiLechBanGiao_MaNguoiXuLy",
                table: "SaiLechBanGiao",
                column: "MaNguoiXuLy");

            migrationBuilder.AddForeignKey(
                name: "FK_LenhChuyenKho_LenhChuyenKho_MaLenhTruoc",
                table: "LenhChuyenKho",
                column: "MaLenhTruoc",
                principalTable: "LenhChuyenKho",
                principalColumn: "MaLenhChuyen",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LenhChuyenKho_NhanVien_MaNguoiNhapKhoDich",
                table: "LenhChuyenKho",
                column: "MaNguoiNhapKhoDich",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LenhChuyenKho_NhanVien_MaNguoiXuatKho",
                table: "LenhChuyenKho",
                column: "MaNguoiXuatKho",
                principalTable: "NhanVien",
                principalColumn: "MaNhanVien",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_XuatKho_LenhChuyenKho_MaLenhChuyen",
                table: "XuatKho",
                column: "MaLenhChuyen",
                principalTable: "LenhChuyenKho",
                principalColumn: "MaLenhChuyen",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LenhChuyenKho_LenhChuyenKho_MaLenhTruoc",
                table: "LenhChuyenKho");

            migrationBuilder.DropForeignKey(
                name: "FK_LenhChuyenKho_NhanVien_MaNguoiNhapKhoDich",
                table: "LenhChuyenKho");

            migrationBuilder.DropForeignKey(
                name: "FK_LenhChuyenKho_NhanVien_MaNguoiXuatKho",
                table: "LenhChuyenKho");

            migrationBuilder.DropForeignKey(
                name: "FK_XuatKho_LenhChuyenKho_MaLenhChuyen",
                table: "XuatKho");

            migrationBuilder.DropTable(
                name: "SaiLechBanGiao");

            migrationBuilder.DropIndex(
                name: "IX_XuatKho_MaHanhTrinh",
                table: "XuatKho");

            migrationBuilder.DropIndex(
                name: "IX_XuatKho_MaLenhChuyen",
                table: "XuatKho");

            migrationBuilder.DropCheckConstraint(
                name: "CK_XuatKho_MotLoaiHanhTrinh",
                table: "XuatKho");

            migrationBuilder.DropIndex(
                name: "IX_LenhChuyenKho_MaDonHang",
                table: "LenhChuyenKho");

            migrationBuilder.DropIndex(
                name: "IX_LenhChuyenKho_MaLenhTruoc",
                table: "LenhChuyenKho");

            migrationBuilder.DropIndex(
                name: "IX_LenhChuyenKho_MaNguoiNhapKhoDich",
                table: "LenhChuyenKho");

            migrationBuilder.DropIndex(
                name: "IX_LenhChuyenKho_MaNguoiXuatKho",
                table: "LenhChuyenKho");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LenhChuyenKho_SoKien",
                table: "LenhChuyenKho");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LenhChuyenKho_SoThuTuChang",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "MaLenhChuyen",
                table: "XuatKho");

            migrationBuilder.DropColumn(
                name: "MaLenhTruoc",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "MaNguoiNhapKhoDich",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "MaNguoiXuatKho",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "SoKienBanGiaoThucTe",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "SoKienShipperNhan",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "SoKienXuat",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "SoThuTuChang",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "ThoiGianBanGiao",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "ThoiGianNhanVanChuyen",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "ThoiGianNhapKhoDich",
                table: "LenhChuyenKho");

            migrationBuilder.DropColumn(
                name: "ThoiGianXuatKho",
                table: "LenhChuyenKho");

            migrationBuilder.AlterColumn<string>(
                name: "MaHanhTrinh",
                table: "XuatKho",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_XuatKho_MaHanhTrinh",
                table: "XuatKho",
                column: "MaHanhTrinh",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LenhChuyenKho_MaDonHang",
                table: "LenhChuyenKho",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ nhận vận chuyển', N'Đã nhận vận chuyển', N'Đang vận chuyển', N'Đã bàn giao', N'Chờ nhập kho đích')");
        }
    }
}
