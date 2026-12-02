SET NOCOUNT ON;
SET XACT_ABORT OFF;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;

BEGIN TRANSACTION;

BEGIN TRY
    INSERT INTO KhachHang (MaKhachHang, HoTen, SoDienThoai)
    VALUES (N'TEST_KH', N'Khách kiểm thử', N'0900000099');

    INSERT INTO KhoHang (MaKhoHang, TenKho, DienTichKho, SucChuaKho, TrangThai)
    VALUES
        (N'TEST_KHO_A', N'Kho A', 100, 1000, N'Hoạt động'),
        (N'TEST_KHO_B', N'Kho B', 100, 1000, N'Hoạt động'),
        (N'TEST_KHO_C', N'Kho C', 100, 1000, N'Hoạt động');

    INSERT INTO NhanVien
        (MaNhanVien, HoTen, NgaySinh, ChucVu, TrangThaiLamViec)
    VALUES
        (N'TEST_ADMIN', N'Admin test', '1990-01-01', N'Admin', N'Đang làm việc'),
        (N'TEST_WHS', N'Warehouse Shipper test', '1990-01-01', N'WarehouseShipper', N'Đang làm việc'),
        (N'TEST_IWS', N'Inter Warehouse test', '1990-01-01', N'InterWarehouseShipper', N'Đang làm việc');

    INSERT INTO DonHang
        (MaDonHang, MaKhachHang, TenNguoiNhan, SoDienThoaiNguoiNhan,
         TongKhoiLuong, PhiGiaoHang, TrangThaiDonHang, ThoiGianTao,
         AddressDetail, SoTienCOD)
    VALUES
        (N'TEST_DH_1', N'TEST_KH', N'Người nhận test', N'0900000001',
         10, 30000, N'Đã nhập kho', SYSUTCDATETIME(), N'Địa chỉ test', 500000),
        (N'TEST_DH_2', N'TEST_KH', N'Người nhận test 2', N'0900000002',
         10, 30000, N'Đã nhập kho', SYSUTCDATETIME(), N'Địa chỉ test', 0);

    INSERT INTO TonKho
        (MaKhoHang, MaDonHang, SoLuongKienHang, KhoiLuongThucTe,
         ViTriLuuTru, TrangThai, ThoiGianCapNhat)
    VALUES
        (N'TEST_KHO_A', N'TEST_DH_1', 5, 10, N'A-01', N'Trong kho', SYSUTCDATETIME()),
        (N'TEST_KHO_A', N'TEST_DH_2', 5, 10, N'A-02', N'Trong kho', SYSUTCDATETIME());

    UPDATE DonHang SET TrangThaiDonHang = N'Chờ chuyển kho'
    WHERE MaDonHang = N'TEST_DH_1';

    INSERT INTO LenhChuyenKho
        (MaLenhChuyen, MaDonHang, MaKhoNguon, MaKhoDich,
         MaShipperLienKho, MaNguoiTao, SoThuTuChang,
         ThoiGianTao, TrangThai)
    VALUES
        (N'TEST_LCK_1', N'TEST_DH_1', N'TEST_KHO_A', N'TEST_KHO_B',
         N'TEST_IWS', N'TEST_ADMIN', 1,
         SYSUTCDATETIME(), N'Chờ xác nhận xuất kho');

    BEGIN TRY
        INSERT INTO LenhChuyenKho
            (MaLenhChuyen, MaDonHang, MaKhoNguon, MaKhoDich,
             MaShipperLienKho, MaNguoiTao, SoThuTuChang,
             ThoiGianTao, TrangThai)
        VALUES
            (N'TEST_LCK_DUP', N'TEST_DH_1', N'TEST_KHO_A', N'TEST_KHO_C',
             N'TEST_IWS', N'TEST_ADMIN', 2,
             SYSUTCDATETIME(), N'Chờ xác nhận xuất kho');
        THROW 51001, N'FAIL: cho phép hai lệnh đang hoạt động cho cùng đơn.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627) THROW;
    END CATCH;

    BEGIN TRY
        UPDATE LenhChuyenKho SET SoKienXuat = -1
        WHERE MaLenhChuyen = N'TEST_LCK_1';
        THROW 51002, N'FAIL: cho phép số kiện xuất âm.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 THROW;
    END CATCH;

    UPDATE LenhChuyenKho
    SET TrangThai = N'Chờ Shipper liên kho nhận',
        SoKienXuat = 5,
        MaNguoiXuatKho = N'TEST_WHS',
        ThoiGianXuatKho = SYSUTCDATETIME()
    WHERE MaLenhChuyen = N'TEST_LCK_1';

    UPDATE TonKho
    SET TrangThai = N'Đã xuất', ThoiGianCapNhat = SYSUTCDATETIME()
    WHERE MaDonHang = N'TEST_DH_1' AND MaKhoHang = N'TEST_KHO_A';

    UPDATE DonHang SET TrangThaiDonHang = N'Đang chuyển kho'
    WHERE MaDonHang = N'TEST_DH_1';

    INSERT INTO XuatKho
        (MaXuatKho, MaDonHang, MaKhoHang, MaNhanVien, MaLenhChuyen,
         ThoiGianXuat, SoLuongKienHang, TrangThai)
    VALUES
        (N'TEST_XK_1', N'TEST_DH_1', N'TEST_KHO_A', N'TEST_WHS', N'TEST_LCK_1',
         SYSUTCDATETIME(), 5, N'Đã xuất chuyển kho');

    BEGIN TRY
        INSERT INTO XuatKho
            (MaXuatKho, MaDonHang, MaKhoHang, MaNhanVien,
             ThoiGianXuat, SoLuongKienHang, TrangThai)
        VALUES
            (N'TEST_XK_BAD', N'TEST_DH_2', N'TEST_KHO_A', N'TEST_WHS',
             SYSUTCDATETIME(), 5, N'Đã xuất');
        THROW 51003, N'FAIL: XuatKho không gắn hành trình hoặc lệnh chuyển.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 THROW;
    END CATCH;

    UPDATE LenhChuyenKho
    SET TrangThai = N'Đang vận chuyển',
        SoKienShipperNhan = 5,
        ThoiGianNhanVanChuyen = SYSUTCDATETIME()
    WHERE MaLenhChuyen = N'TEST_LCK_1';

    UPDATE LenhChuyenKho
    SET TrangThai = N'Chờ xử lý sai lệch',
        SoKienBanGiaoThucTe = 4,
        ThoiGianBanGiao = SYSUTCDATETIME()
    WHERE MaLenhChuyen = N'TEST_LCK_1';

    INSERT INTO SaiLechBanGiao
        (MaSaiLech, MaLenhChuyen, SoKienDuKien, SoKienThucNhan,
         ChenhLech, LoaiSaiLech, TrangThai, ThoiGianGhiNhan)
    VALUES
        (N'TEST_SL_THIEU', N'TEST_LCK_1', 5, 4,
         -1, N'Thiếu', N'Chờ xử lý', SYSUTCDATETIME());

    UPDATE SaiLechBanGiao
    SET TrangThai = N'Đã xử lý', HuongXuLy = N'Nhập số kiện thực nhận',
        MaNguoiXuLy = N'TEST_ADMIN', ThoiGianXuLy = SYSUTCDATETIME()
    WHERE MaSaiLech = N'TEST_SL_THIEU';

    UPDATE LenhChuyenKho
    SET TrangThai = N'Hoàn thành',
        MaNguoiNhapKhoDich = N'TEST_WHS',
        ThoiGianNhapKhoDich = SYSUTCDATETIME()
    WHERE MaLenhChuyen = N'TEST_LCK_1';

    INSERT INTO TonKho
        (MaKhoHang, MaDonHang, SoLuongKienHang, KhoiLuongThucTe,
         ViTriLuuTru, TrangThai, ThoiGianCapNhat)
    VALUES
        (N'TEST_KHO_B', N'TEST_DH_1', 4, 10, N'B-01', N'Trong kho', SYSUTCDATETIME());

    UPDATE DonHang SET TrangThaiDonHang = N'Đã nhập kho'
    WHERE MaDonHang = N'TEST_DH_1';

    UPDATE DonHang SET TrangThaiDonHang = N'Chờ chuyển kho'
    WHERE MaDonHang = N'TEST_DH_1';

    INSERT INTO LenhChuyenKho
        (MaLenhChuyen, MaDonHang, MaKhoNguon, MaKhoDich,
         MaShipperLienKho, MaNguoiTao, SoThuTuChang, MaLenhTruoc,
         ThoiGianTao, TrangThai)
    VALUES
        (N'TEST_LCK_2', N'TEST_DH_1', N'TEST_KHO_B', N'TEST_KHO_C',
         N'TEST_IWS', N'TEST_ADMIN', 2, N'TEST_LCK_1',
         SYSUTCDATETIME(), N'Chờ xác nhận xuất kho');

    UPDATE LenhChuyenKho
    SET TrangThai = N'Chờ xử lý sai lệch',
        SoKienXuat = 4, SoKienShipperNhan = 4, SoKienBanGiaoThucTe = 5,
        ThoiGianXuatKho = SYSUTCDATETIME(),
        ThoiGianNhanVanChuyen = SYSUTCDATETIME(),
        ThoiGianBanGiao = SYSUTCDATETIME()
    WHERE MaLenhChuyen = N'TEST_LCK_2';

    INSERT INTO SaiLechBanGiao
        (MaSaiLech, MaLenhChuyen, SoKienDuKien, SoKienThucNhan,
         ChenhLech, LoaiSaiLech, TrangThai, ThoiGianGhiNhan)
    VALUES
        (N'TEST_SL_THUA', N'TEST_LCK_2', 4, 5,
         1, N'Thừa', N'Chờ xử lý', SYSUTCDATETIME());

    IF NOT EXISTS
    (
        SELECT 1
        FROM LenhChuyenKho currentLeg
        JOIN LenhChuyenKho previousLeg
          ON previousLeg.MaLenhChuyen = currentLeg.MaLenhTruoc
        WHERE currentLeg.MaLenhChuyen = N'TEST_LCK_2'
          AND currentLeg.SoThuTuChang = 2
          AND currentLeg.MaKhoNguon = previousLeg.MaKhoDich
          AND currentLeg.MaDonHang = previousLeg.MaDonHang
    )
        THROW 51004, N'FAIL: liên kết chuyển kho nhiều chặng không đúng.', 1;

    IF (SELECT ChenhLech FROM SaiLechBanGiao WHERE MaSaiLech = N'TEST_SL_THIEU') <> -1
        THROW 51005, N'FAIL: sai lệch thiếu không đúng.', 1;

    IF (SELECT ChenhLech FROM SaiLechBanGiao WHERE MaSaiLech = N'TEST_SL_THUA') <> 1
        THROW 51006, N'FAIL: sai lệch thừa không đúng.', 1;

    SELECT N'PASS' AS KetQua,
           N'Migration, active-transfer uniqueness, package constraints, export linkage, shortage, excess, multi-hop' AS NoiDung;

    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
