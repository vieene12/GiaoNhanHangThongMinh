# Sửa lỗi 1 — schema local lệch source (11/12/2026)

## Nguyên nhân và phạm vi

Truy vấn CustomerController.Index đọc đơn bằng model mới nhưng Development dùng `SDMS_Local_Development` dừng ở `20261116052700_RemoveNhanVienPlaintextPassword`, còn 15 migration pending. SQL 207 xuất hiện do thiếu SoTienCOD, PhiChinhThuc/PhiTamTinh, RowVersion và các trường kiểm định/hoàn. Không phải thay đổi mật khẩu để khắc phục lỗi truy vấn này.

Chỉ sửa lỗi 1 theo yêu cầu. Không sửa lỗi 2–6, không thay migration cũ, không xóa dữ liệu/database, không dùng connection production, không commit/push. Giữ nguyên báo cáo audit chưa commit từ lượt trước.

## Đã thực hiện

1. Kiểm Git status; kiểm database local 1 tài khoản, 1 nhân viên, 0 khách/đơn, không có request SQL đang thực thi. Không dừng tiến trình Visual Studio/SDMS đang debug của người dùng.
2. Tạo backup COPY_ONLY/CHECKSUM, RESTORE VERIFYONLY, restore bản sao SQL Server và chạy đủ migration đến giai đoạn 4. Bản sao thử thành công `SDMS_SchemaFix_dba34e43b7`; mật khẩu/hash, username, ID nhân viên và số bản ghi nghiệp vụ bảo toàn; đúng Admin, Customer, Shipper; truy vấn Customer và CHECKCONSTRAINTS đạt.
3. Trước cập nhật local, tạo backup mới và lặp xác minh trên bản sao `SDMS_SchemaFix_09e04119bb`. Sau khi đạt mới migrate đúng `.\SQLEXPRESS / SDMS_Local_Development` bằng connection Integrated Security cố định trong probe, không dùng file production.
4. Database local hiện tại ở `20261210035421_CompleteCodFinancialLedger`. Kiểm lại tài khoản/hash/username/nhân viên, số đơn/tồn kho/hành trình/chứng từ/COD, 3 Role và truy vấn Customer đều đạt. Không tạo tài khoản hoặc đổi mật khẩu trong database local.
5. Thêm `DatabaseSchemaGuard` kiểm pending migration trước seed Role/serving request. Nếu schema cũ, ứng dụng dừng với thông báo rõ số migration thiếu và hướng dẫn xử lý; **không tự migrate** vào bất kỳ database nào.
6. Bổ sung kiểm thử guard từ schema phase3: báo thiếu phase4, không tự ghi migration; sau migrate thì cho qua. Sửa test tạo bản sao để không cố downgrade về phase1 khi nguồn đã ở schema mới.

## Backup trước cập nhật local

`C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\SDMS_before_schema_fix_8980af8f01594604a13c0ba4303f25c4.bak`

Backup đã VERIFYONLY CHECKSUM và restore/migrate thử thành công. Các bản sao/test database được giữ lại, không xóa. Khi cần phục hồi phải dừng ghi nghiệp vụ và đối chiếu dữ liệu mới phát sinh trước khi restore; không tự chạy Down các migration đã chặn xóa lịch sử.

## Hướng dẫn chạy

- Dừng phiên debug cũ và chạy lại ứng dụng để nạp code/schema đã cập nhật. Mật khẩu đăng nhập được giữ nguyên.
- Với môi trường/database khác, xác định connection đang dùng trước; backup/restore thử rồi áp dụng đủ migration đã phê duyệt. Không dùng mẫu lệnh này để tự cập nhật production.
- Ứng dụng báo `Database schema is not ready` nghĩa là database đang cấu hình còn migration pending. Chạy EF migration có kiểm soát sau backup; không sửa truy vấn để bỏ các cột model cần thiết.
- `--bootstrap-admin-help` vẫn dùng được không cần đổi schema; guard không tự tạo/reset Admin.

## File sửa

- Program.cs
- Services/DatabaseSchemaGuard.cs (mới)
- tests/SDMS.Tests/CodPhase4Tests.cs
- tests/SDMS.Tests/Phase1CopyAcceptanceTests.cs
- docs/verification/fix-schema-2026-12-11.md (báo cáo này)

Báo cáo audit cũ được giữ, ghi nhận cập nhật trạng thái lỗi 1 riêng trong báo cáo sửa này. Không có migration mới vì schema phù hợp đã có sẵn; căn nguyên là chưa áp dụng các migration hiện có.

## Kết quả kiểm thử cuối

- 209/209 test .NET đạt, 0 bỏ qua, gồm SQL Server; build với `UseAppHost=false` để tránh ghi đè exe đang debug. Test tạo bản sao vẫn chạy sau khi nguồn đã ở schema mới, không downgrade database.
- 3/3 bộ JavaScript hiện có đạt; git diff --check đạt.
- Chrome E2E giai đoạn 1 đạt trên `SDMS_Acceptance_9a85fed256`: đăng nhập Admin/Customer/Shipper thật, trang Customer, tạo/tra cứu đơn, phân quyền, giao khách và liên kho; không page error. Ảnh/kết quả cập nhật tại `phase1-ui/admin-handover.png`, `phase1-ui/result.json`.
- Local sau nâng: đúng 3 Role, 1 tài khoản, 0 đơn như trước; SoTienCOD/PhiChinhThuc/CodCollected tồn tại; DBCC CHECKCONSTRAINTS đạt. Hash mật khẩu, username, ID nhân viên và số bản ghi nghiệp vụ đã so sánh trước/sau và giữ nguyên.
- Cảnh báo NU1902 của Identity 10.0.8 thuộc lỗi 2 trong audit vẫn tồn tại; không nâng dependency trong phạm vi sửa lỗi 1.

Giới hạn: Chrome dùng tài khoản fixture trên bản sao, không dùng/đổi mật khẩu thật. Không lấy được cấu hình override/exception đầy đủ của phiên Visual Studio cũ; nếu phiên đó trỏ database khác với Development mặc định thì cần xử lý schema ở đúng database đã được xác nhận. Không truy cập production. Tiến trình localhost kiểm thử của agent được dừng sau kiểm thử; không dừng ứng dụng đang debug của người dùng.
