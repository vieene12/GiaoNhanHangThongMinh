BEGIN TRANSACTION;
DROP INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang];

DROP INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang];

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

CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao');

CREATE UNIQUE INDEX [IX_DotGiaoHang_MaPhanCongCa] ON [DotGiaoHang] ([MaPhanCongCa]) WHERE [TrangThai] IN (N'Đang nhận đơn', N'Đang giao');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261201155742_AddDeliveryBatchDispatchPhase', N'10.0.8');

COMMIT;
GO

