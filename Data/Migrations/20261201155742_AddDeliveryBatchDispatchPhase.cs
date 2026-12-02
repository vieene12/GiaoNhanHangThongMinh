using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDMS.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryBatchDispatchPhase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa",
                table: "DotGiaoHang");

            migrationBuilder.Sql(
                """
                IF EXISTS (
                    SELECT 1 FROM DotGiaoHang d
                    WHERE d.TrangThai = N'Đang mở'
                      AND EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
                          AND h.TrangThai IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng'))
                      AND EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
                          AND h.TrangThai IN (N'Đang giao', N'Giao hàng thành công', N'Giao hàng thất bại'))
                )
                    THROW 51021, N'Có đợt cũ vừa chờ nhận vừa đang/đã giao. Cần rà soát dữ liệu trước khi chuyển đổi, không tự suy đoán trạng thái đợt.', 1;

                UPDATE d SET TrangThai = CASE
                    WHEN EXISTS (SELECT 1 FROM HanhTrinhDonHang h WHERE h.MaDotGiaoHang = d.MaDotGiaoHang
                        AND h.TrangThai IN (N'Đang giao', N'Giao hàng thành công', N'Giao hàng thất bại'))
                    THEN N'Đang giao' ELSE N'Đang nhận đơn' END
                FROM DotGiaoHang d WHERE d.TrangThai = N'Đang mở';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao')");

            migrationBuilder.CreateIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa",
                table: "DotGiaoHang",
                column: "MaPhanCongCa",
                unique: true,
                filter: "[TrangThai] IN (N'Đang nhận đơn', N'Đang giao')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM HanhTrinhDonHang WHERE TrangThai = N'Đã nhận hàng')
                    OR EXISTS (SELECT 1 FROM DonHang WHERE TrangThaiDonHang = N'Chờ xuất phát giao khách')
                    THROW 51022, N'Không thể rollback khi còn hàng đã nhận chờ xuất phát. Cần xử lý nghiệp vụ trước.', 1;
                UPDATE DotGiaoHang SET TrangThai = N'Đang mở'
                WHERE TrangThai IN (N'Đang nhận đơn', N'Đang giao');
                """);
            migrationBuilder.DropIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang");

            migrationBuilder.DropIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa",
                table: "DotGiaoHang");

            migrationBuilder.CreateIndex(
                name: "IX_HanhTrinhDonHang_MaDonHang",
                table: "HanhTrinhDonHang",
                column: "MaDonHang",
                unique: true,
                filter: "[TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đang giao')");

            migrationBuilder.CreateIndex(
                name: "IX_DotGiaoHang_MaPhanCongCa",
                table: "DotGiaoHang",
                column: "MaPhanCongCa",
                unique: true,
                filter: "[TrangThai] = N'Đang mở'");
        }
    }
}
