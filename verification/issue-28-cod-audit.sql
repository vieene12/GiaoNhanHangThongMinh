-- Read-only audit. This script does not infer or change any payment state.
-- If the old migration already ran, its overwritten states cannot be recovered
-- from the current payment state alone. Compare against backups and cash records.
SELECT [MigrationId]
FROM [__EFMigrationsHistory]
WHERE [MigrationId] = N'20261130045927_AddFailedDeliveryAndCodSettlement';

SELECT t.[MaThanhToan], t.[MaDonHang], t.[MaShipper],
       t.[PhuongThucThanhToan], t.[TrangThaiThanhToan],
       t.[SoTienThanhToan], d.[SoTienCOD], d.[PhiGiaoHang],
       d.[TrangThaiDonHang], t.[ThoiGianThanhToan],
       t.[MaNguoiNhanNop], t.[ThoiGianNop],
       t.[MaNguoiDoiSoat], t.[ThoiGianDoiSoat],
       CASE
           WHEN t.[TrangThaiThanhToan] IS NULL OR t.[TrangThaiThanhToan] NOT IN
               (N'Đã thu hộ', N'Đã nộp', N'Đã đối soát')
               THEN N'Trạng thái chưa xác minh; không tự quy đổi thành đã thu'
           WHEN d.[MaDonHang] IS NULL OR d.[SoTienCOD] <= 0
               OR t.[SoTienThanhToan] <> d.[SoTienCOD]
               OR t.[SoTienThanhToan] <= 0
               THEN N'Cần đối chiếu số tiền COD gốc; không lấy phí vận chuyển thay COD'
           WHEN t.[TrangThaiThanhToan] IN (N'Đã nộp', N'Đã đối soát')
               AND (t.[MaNguoiNhanNop] IS NULL OR t.[ThoiGianNop] IS NULL)
               THEN N'Thiếu thông tin xác nhận nộp'
           WHEN t.[TrangThaiThanhToan] = N'Đã đối soát'
               AND (t.[MaNguoiDoiSoat] IS NULL OR t.[ThoiGianDoiSoat] IS NULL)
               THEN N'Thiếu thông tin đối soát'
           ELSE N'Không phát hiện bất nhất trên các trường này; nếu migration cũ đã chạy vẫn cần đối chiếu chứng từ'
       END AS [LuuYKiemTra]
FROM [ThanhToan] AS t
LEFT JOIN [DonHang] AS d ON d.[MaDonHang] = t.[MaDonHang]
WHERE t.[PhuongThucThanhToan] IN (N'COD', N'Tiền mặt (COD)')
ORDER BY t.[ThoiGianThanhToan], t.[MaThanhToan];
