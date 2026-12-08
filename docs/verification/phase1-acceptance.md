# Nghiệm thu giai đoạn 1

Kết luận: đạt các tiêu chí bắt buộc, được tiếp tục giai đoạn 2. Thực hiện ngày 07/12/2026.

- Kiểm tra Git status và toàn bộ diff hiện tại; lưu 57 file đang sửa/thêm cùng SHA-256 vào temp `sdms-phase2-baseline-o783d6ap`. Không reset, commit hoặc push.
- SQL Express local: BACKUP COPY_ONLY WITH CHECKSUM → RESTORE VERIFYONLY → RESTORE sang `SDMS_Acceptance_*`; chạy chuỗi migration đến `MergeShipperRolesAndSeparateDeliveryHandover` trên bản sao. Không cập nhật database nguồn, không truy cập production.
- Giữ nguyên ID, username, password hash của tài khoản cũ; ID/liên kết/họ tên nhân viên giữ nguyên, đúng ba Role. Database local nguồn có một Admin và chưa có đơn/tồn/hành trình/chứng từ; không coi đây là chứng minh với dữ liệu production. Bộ Phase1SqlServerTests bổ sung dữ liệu lịch sử không rỗng, kiểm tra đơn, tồn, hành trình, người lập phiếu, COD, archive, chống nâng quyền, khóa và thao tác lặp.
- Tạo tài khoản nghiệm thu riêng sau khi kiểm kê dữ liệu bản sao. Đăng nhập thật bằng Identity, kiểm tra màn hình Admin/Customer/Shipper, menu, URL trực tiếp và các POST trái quyền (RoleHttpAccessTests). Không đổi mật khẩu tài khoản gốc.
- Chrome headless: tạo hai đơn bằng Customer → Admin nhập kho. Đơn thứ nhất: Admin phân công/xuất → Shipper nhận đủ/xuất phát/giao thành công → Admin đóng đợt; Customer xem kết quả. Đơn thứ hai: Admin tạo lệnh/xuất nguồn → cùng Role Shipper nhận/bàn giao → Admin nhập đích. Sau E2E: một đơn giao thành công, một đơn đã nhập kho đích, một lệnh liên kho hoàn thành, hai phiếu xuất; DBCC CHECKCONSTRAINTS không phát hiện vi phạm.
- 160/160 test .NET qua, 0 bỏ qua; 3/3 script JavaScript qua; Chrome không ghi nhận pageerror. `git diff --check` qua.
- Đã kiểm tra ảnh giao diện Admin và Shipper; ảnh và kết quả tại [phase1-ui](phase1-ui/result.json). Trình duyệt tích hợp bị lỗi môi trường `sandboxPolicy`; dùng playwright-core trong temp và Chrome local thay thế, không thêm dependency ứng dụng.

Không phát hiện vấn đề nghiêm trọng yêu cầu dừng. Chưa kiểm thử tải lớn hoặc dữ liệu production. Những script scratch cũ còn dùng Role cũ không phải bộ nghiệm thu; thay bằng `tests/phase1-browser-acceptance.cjs` khi nghiệm thu giai đoạn 1. Không đưa thông tin kết nối production vào chứng cứ hoặc báo cáo.
