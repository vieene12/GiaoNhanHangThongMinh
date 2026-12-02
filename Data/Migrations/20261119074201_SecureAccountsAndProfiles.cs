using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class SecureAccountsAndProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [NhanVien] WHERE [UserId] IS NOT NULL GROUP BY [UserId] HAVING COUNT(*) > 1)
                    THROW 51000, N'Không thể tạo unique index: NhanVien.UserId đang bị trùng.', 1;

                IF EXISTS (SELECT 1 FROM [KhachHang] WHERE [UserId] IS NOT NULL GROUP BY [UserId] HAVING COUNT(*) > 1)
                    THROW 51000, N'Không thể tạo unique index: KhachHang.UserId đang bị trùng.', 1;

                IF EXISTS (SELECT 1 FROM [NhanVien] WHERE [SoDienThoai] IS NOT NULL GROUP BY [SoDienThoai] HAVING COUNT(*) > 1)
                    THROW 51000, N'Không thể tạo unique index: NhanVien.SoDienThoai đang bị trùng.', 1;

                IF EXISTS (SELECT 1 FROM [KhachHang] GROUP BY [SoDienThoai] HAVING COUNT(*) > 1)
                    THROW 51000, N'Không thể tạo unique index: KhachHang.SoDienThoai đang bị trùng.', 1;

                IF EXISTS (
                    SELECT 1
                    FROM [NhanVien] n
                    INNER JOIN [KhachHang] k ON k.[SoDienThoai] = n.[SoDienThoai]
                    WHERE n.[SoDienThoai] IS NOT NULL)
                    THROW 51000, N'Không thể áp dụng migration: số điện thoại bị dùng đồng thời bởi nhân viên và khách hàng.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_NhanVien_UserId",
                table: "NhanVien");

            migrationBuilder.DropIndex(
                name: "IX_KhachHang_UserId",
                table: "KhachHang");

            migrationBuilder.CreateIndex(
                name: "IX_NhanVien_SoDienThoai",
                table: "NhanVien",
                column: "SoDienThoai",
                unique: true,
                filter: "[SoDienThoai] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NhanVien_UserId",
                table: "NhanVien",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_KhachHang_SoDienThoai",
                table: "KhachHang",
                column: "SoDienThoai",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KhachHang_UserId",
                table: "KhachHang",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_NhanVien_SoDienThoai",
                table: "NhanVien");

            migrationBuilder.DropIndex(
                name: "IX_NhanVien_UserId",
                table: "NhanVien");

            migrationBuilder.DropIndex(
                name: "IX_KhachHang_SoDienThoai",
                table: "KhachHang");

            migrationBuilder.DropIndex(
                name: "IX_KhachHang_UserId",
                table: "KhachHang");

            migrationBuilder.CreateIndex(
                name: "IX_NhanVien_UserId",
                table: "NhanVien",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_KhachHang_UserId",
                table: "KhachHang",
                column: "UserId");
        }
    }
}
