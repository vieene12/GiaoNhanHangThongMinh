-- READ ONLY. CREATED ONLY; NOT EXECUTED.
-- For a restored copy at migration 22. No credential/user data is selected.
-- Nonzero findings require review; this is not a full schema/data acceptance test.
SELECT SERVERPROPERTY('ProductVersion') AS ProductVersion,
       SERVERPROPERTY('Edition') AS Edition,
       compatibility_level, collation_name
FROM sys.databases WHERE database_id = DB_ID();

SELECT MigrationId, ProductVersion FROM [__EFMigrationsHistory] ORDER BY MigrationId;
SELECT COUNT_BIG(*) AS AppliedCount FROM [__EFMigrationsHistory];

-- Compare these catalog definitions with migration-22 Designer, not just history count.
SELECT OBJECT_NAME(object_id) AS TableName, name, is_unique, is_disabled, filter_definition
FROM sys.indexes
WHERE name IN (N'IX_HanhTrinhDonHang_MaDonHang', N'IX_TonKho_MaDonHang');
SELECT OBJECT_NAME(parent_object_id) AS TableName, name, definition, is_disabled, is_not_trusted
FROM sys.check_constraints WHERE name = N'CK_XuatKho_MotLoaiHanhTrinh';
SELECT name, delete_referential_action_desc, is_disabled, is_not_trusted
FROM sys.foreign_keys WHERE name = N'FK_NhatKyHeThong_NhanVien_MaNhanVien';

SELECT N'UnknownOrNullRole' AS Finding, COUNT_BIG(*) AS Affected
FROM VaiTro WHERE TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa NOT IN
 (N'ADMIN',N'CUSTOMER',N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF');

;WITH Shippers AS (
 SELECT DISTINCT ur.UserId FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId
 WHERE r.TenVaiTroChuanHoa IN (N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF')
)
SELECT N'ShipperWithAdminOrCustomer' AS Finding, COUNT_BIG(*) AS Affected
FROM Shippers s WHERE EXISTS (
 SELECT 1 FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId
 WHERE ur.UserId=s.UserId AND r.TenVaiTroChuanHoa IN (N'ADMIN',N'CUSTOMER'));

;WITH Shippers AS (
 SELECT DISTINCT ur.UserId FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId
 WHERE r.TenVaiTroChuanHoa IN (N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF')
)
SELECT N'EmployeeRoleMismatchOrNullJob' AS Finding, COUNT_BIG(*) AS Affected
FROM NhanVien n WHERE n.UserId IS NOT NULL AND (
 n.ChucVu IS NULL OR
 (n.ChucVu IN (N'WarehouseShipper',N'InterWarehouseShipper',N'WarehouseStaff',N'Shipper')
  AND NOT EXISTS (SELECT 1 FROM Shippers s WHERE s.UserId=n.UserId)) OR
 (n.ChucVu NOT IN (N'WarehouseShipper',N'InterWarehouseShipper',N'WarehouseStaff',N'Shipper')
  AND EXISTS (SELECT 1 FROM Shippers s WHERE s.UserId=n.UserId)));

SELECT N'ShipperWithoutEmployee' AS Finding, COUNT_BIG(*) AS Affected
FROM NguoiDung u WHERE EXISTS (
 SELECT 1 FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId
 WHERE ur.UserId=u.MaNguoiDung AND r.TenVaiTroChuanHoa IN
 (N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF'))
AND NOT EXISTS (SELECT 1 FROM NhanVien n WHERE n.UserId=u.MaNguoiDung);

SELECT N'LegacyEmployeeWithoutUser' AS Finding, COUNT_BIG(*) AS Affected
FROM NhanVien WHERE UserId IS NULL AND ChucVu IN
 (N'WarehouseShipper',N'InterWarehouseShipper',N'WarehouseStaff',N'Shipper');

SELECT N'FixedRoleIdCollision' AS Finding, COUNT_BIG(*) AS Affected
FROM VaiTro WHERE
 (MaVaiTro=N'SDMS_ROLE_SHIPPER' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'SHIPPER')) OR
 (MaVaiTro=N'SDMS_ROLE_ADMIN' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'ADMIN')) OR
 (MaVaiTro=N'SDMS_ROLE_CUSTOMER' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'CUSTOMER'));

SELECT N'WaitingJourneyWithExportOrWrongOrderState' AS Finding, COUNT_BIG(*) AS Affected
FROM HanhTrinhDonHang h WHERE h.TrangThai IN (N'Chờ shipper lấy',N'Chờ shipper lấy hàng') AND
 (EXISTS (SELECT 1 FROM XuatKho x WHERE x.MaHanhTrinh=h.MaHanhTrinh) OR
 NOT EXISTS (SELECT 1 FROM DonHang d WHERE d.MaDonHang=h.MaDonHang AND d.TrangThaiDonHang=N'Đã phân công'));

SELECT N'DuplicateActiveJourneyOrders' AS Finding, COUNT_BIG(*) AS Affected
FROM (SELECT MaDonHang FROM HanhTrinhDonHang WHERE TrangThai IN
 (N'Chờ Admin xuất kho',N'Chờ shipper lấy',N'Chờ shipper lấy hàng',N'Đã nhận hàng',N'Đang giao')
 GROUP BY MaDonHang HAVING COUNT_BIG(*)>1) d;

SELECT N'DuplicateHeldInventoryOrders' AS Finding, COUNT_BIG(*) AS Affected
FROM (SELECT MaDonHang FROM TonKho WHERE TrangThai IN (N'Trong kho',N'Tạm giữ')
 GROUP BY MaDonHang HAVING COUNT_BIG(*)>1) d;

SELECT N'InvalidExportReferences' AS Finding, COUNT_BIG(*) AS Affected
FROM XuatKho WHERE
 (MaHanhTrinh IS NOT NULL AND MaLenhChuyen IS NOT NULL) OR
 (MaHanhTrinh IS NULL AND MaLenhChuyen IS NULL AND
  (TrangThai IS NULL OR TrangThai<>N'Trả người gửi tại kho'));

-- Review every status, especially legacy 'Thành công' omitted by Phase-3 backfill.
SELECT TrangThai, COUNT_BIG(*) AS Journeys FROM HanhTrinhDonHang GROUP BY TrangThai;
SELECT N'OutcomeWithoutAcceptanceTime' AS Finding, COUNT_BIG(*) AS Affected
FROM HanhTrinhDonHang WHERE TrangThai IN (N'Giao hàng thành công',N'Giao hàng thất bại')
 AND ThoiGianTiepNhan IS NULL;

-- Seed collisions: inspect existing meanings, do not overwrite automatically.
SELECT MaNhomHang, TenNhomHang FROM NhomHang WHERE MaNhomHang IN
 (N'XL_THUONG',N'XL_DEVO',N'XL_LONG',N'XL_CONGKENH',N'XL_GIATRI',N'XL_BAOQUAN',N'XL_CAM');
-- These old labels/amounts are NOT proof of collection, receipt or customer payout.
SELECT PhuongThucThanhToan, TrangThaiThanhToan, COUNT_BIG(*) AS Payments,
 SUM(SoTienThanhToan) AS HistoricalAmount
FROM ThanhToan GROUP BY PhuongThucThanhToan, TrangThaiThanhToan;

SELECT N'DonHang' AS Entity, COUNT_BIG(*) AS Rows FROM DonHang
UNION ALL SELECT N'TonKho', COUNT_BIG(*) FROM TonKho
UNION ALL SELECT N'HanhTrinhDonHang', COUNT_BIG(*) FROM HanhTrinhDonHang
UNION ALL SELECT N'XuatKho', COUNT_BIG(*) FROM XuatKho
UNION ALL SELECT N'NhapKho', COUNT_BIG(*) FROM NhapKho
UNION ALL SELECT N'ThanhToan', COUNT_BIG(*) FROM ThanhToan;
