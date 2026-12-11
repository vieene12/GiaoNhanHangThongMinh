# Sửa lỗi 6 — độ chính xác COD khi tạo đơn (11/12/2026)

## Thay đổi

CustomerController.CreateOrder dùng lại `CodLedgerService.Money` thay kiểm khoảng đơn thuần: COD phải từ 0 đến 1.000.000.000 và tối đa 2 chữ số thập phân về giá trị. Ví dụ 1.005 bị HTTP 400 trước khi đọc/ghi database; không còn lưu âm thầm thành 1.01. Không đổi công thức phí, schema hoặc tiền lịch sử.

Chặn thêm lỗi model binding ở chính trường SoTienCOD (cả tên trực tiếp và có prefix) để chuỗi không phải số/overflow không trở thành giá trị mặc định 0. Không kiểm toàn bộ ModelState của entity trước các trường hệ thống do server sinh, tránh làm hỏng luồng tạo đơn hiện có.

Thông báo HTTP 400 nêu rõ khoảng, độ chính xác và yêu cầu nhập lại; không tự làm tròn. Các giá trị có thêm số 0 ở cuối nhưng không đổi giá trị vẫn hợp lệ, ví dụ 1.0100 tương đương 1.01 và không gây mất tiền khi lưu decimal(18,2).

## Kiểm thử

- 6 test controller mới kiểm 1.005, 0.001, âm, quá trần và lỗi binding trực tiếp/prefix; tất cả phải bị từ chối trước truy cập DB.
- SQL Server kiểm số đơn, mặt hàng và chi tiết không tăng khi COD không hợp lệ; kiểm COD 0, 1.01 và 1 tỷ tạo thành công và lưu đúng nguyên giá trị.
- Toàn bộ **215/215 test .NET đạt**, không bỏ qua, gồm SQL và hồi quy lỗi 1–5.
- **4/4 bộ JavaScript hiện có đạt**.
- Bổ sung Chrome E2E phase4: gửi 1.005, 0.001 và chuỗi không phải số phải trả 400, số đơn không tăng; sau đó chạy tiếp luồng COD hợp lệ ba Role.

## File của lượt sửa lỗi 6

- Controllers/CustomerController.cs
- tests/SDMS.Tests/CustomerCodValidationTests.cs (mới)
- tests/SDMS.Tests/CodPhase4Tests.cs (bổ sung kiểm chứng persistence SQL, giữ các kiểm tra cũ)
- tests/phase4-browser-acceptance.cjs
- docs/TOBE.md
- docs/verification/fix-cod-precision-2026-12-11.md
- docs/verification/system-audit-2026-12-11.md (bổ sung trạng thái)
- docs/verification/phase4-ui/ (minh chứng chạy lại)

Giữ nguyên các thay đổi chưa commit của lỗi 1–5. Không thay migration, không chạy migration mới, không đổi mật khẩu, không sửa tiền của dữ liệu thật, không kết nối production, không tự commit/push. Các database/backup cũ được giữ nguyên; dữ liệu mới chỉ là fixture SQL và Chrome trên bản sao nghiệm thu.

## Kết quả Chrome cuối

E2E đạt trên `SDMS_Acceptance_270a57fcc2`, không page error. Ba yêu cầu COD sai (1.005, 0.001, not-money) đều HTTP 400, danh sách đơn không tăng; luồng COD hợp lệ ba Role tiếp tục chạy hết. Minh chứng cập nhật trong phase4-ui/result.json. Tiến trình localhost kiểm thử đã được dừng sau khi hoàn tất.
