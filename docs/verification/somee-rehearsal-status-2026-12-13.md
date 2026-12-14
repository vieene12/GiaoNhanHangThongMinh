# Trạng thái chốt SDMS / Somee Rehearsal

Ngày 13/12/2026. Chốt từ bằng chứng đã có; không chạy lại build, migration, .NET, JavaScript hoặc E2E đã PASS trong lượt chốt này.

## Nguyên nhân và sửa đổi đã hoàn tất

- `SDMS_Somee_Rehearsal` thực tế có **14 migration**, cuối `20261119074201_SecureAccountsAndProfiles`. Đối chiếu 283/283 định nghĩa catalog với model mốc 14: không khác biệt. Hai cột `ThoiGianNop`, `ThoiGianDoiSoat` và hai mã người nhận/đối soát thuộc migration 19, chưa phải schema bị hỏng.
- Preflight reviewed phát hiện prefix thực tế 14–26, phân biệt schema còn pending với cột bị thiếu trong migration đã áp dụng. Các trường tùy phiên bản được truy xuất an toàn; không xóa kiểm tra hoặc sửa history. Đã bổ sung SET QUOTED_IDENTIFIER ON ở mức session để phép đọc XML chạy được với SQLCMD mặc định; vẫn không ghi dữ liệu/schema.
- Có script reviewed đúng mốc **14→26**, theo command EF, transaction từng migration và kiểm tra history/schema. Metadata migration 15 SQL-only kế thừa schema trước đó, không giả định có Designer.
- Các bước lịch sử không đủ căn cứ bị chặn: claim quyền cũ cần archive, lệnh liên kho đã giữ hàng, hành trình cần ca/đợt xác minh. Không tự tạo điểm danh hoặc reset trách nhiệm giữ hàng.
- `DeliveryHandoverService` sửa thứ tự khóa khi xuất/thu hồi, tra chủ nhiệm vụ trước Serializable rồi khóa nhân viên trước khi đọc/sửa hành trình. Giữ validation và kiểm tra đổi chủ; test tranh chấp nhận/thu hồi lặp ba lượt. Không thêm retry để che deadlock.

## Bằng chứng nghiệm thu

| Nội dung | Kết quả đã có |
|---|---|
| Restore từ backup Somee và preflight ở mốc thực | PASS; prefix 14, MissingAppliedSchemaColumn=0, PendingCodSettlementSchema=4 |
| Nâng bản restore độc lập 14→26 | PASS; tài khoản gốc/password hash/stamp/membership Admin và hồ sơ nhân viên bảo toàn trước tạo fixture UI; không ghi giá trị credential vào log/báo cáo |
| Release build | PASS; 0 warning, 0 error |
| Toàn bộ .NET | 219/219 PASS, 0 skipped; `somee-rehearsal-all-final.trx` |
| Hồi quy SQLCMD QUOTED_IDENTIFIER OFF / thiếu cột | PASS; `preflight-sqlcmd-options.trx`; preflight SQLCMD trực tiếp trên rehearsal cũng đã PASS |
| JavaScript | 4/4 bộ PASS |
| E2E | 4/4 PASS trên bản restore riêng; 0 page error; kho, giao nhận, bàn giao, ca và COD |
| CHECKDB / CHECKCONSTRAINTS bản test | PASS; log chỉ có thông báo DBCC hoàn tất |
| Docker | Build PASS, image `sdms:somee-rehearsal-20261213`, user 1654, .NET 10.0.16; không chứa appsettings local/production |
| Giữ nguyên và cleanup | Schema/history rehearsal trước/sau bằng nhau; backup SHA-256 không đổi; giữ đủ 19 database có trước; dọn 32 database test đã đăng ký, còn 0 |

Chứng cứ trong `obj/SomeeRehearsalAudit`: `schema-comparison-14.json`, `preservation-and-cleanup.json`, `backup-preservation.json`, `TestResults/`, `e2e/*/result.json`, `rehearsal-preflight-readonly.log` và `copy-integrity.log`. Bản backup có một Admin và chưa có dữ liệu đơn/tồn/hành trình/COD; các trường hợp nghiệp vụ có dữ liệu được kiểm bằng fixture và E2E. Không suy ra chất lượng dữ liệu production hiện tại từ snapshot này. File fixture chứa thông tin đăng nhập test đã được xóa sau cleanup.

## Hook failed (exit code 1)

- Không tìm thấy Git hook thực thi hoặc cấu hình core.hooksPath trong repository. Lệnh `git config --get core.hooksPath` trả 1 khi không có cấu hình; đây không phải bằng chứng Git hook thất bại.
- Các exit 1 của công cụ đã xác định trong quá trình làm việc gồm lỗi TLS sandbox, parser chuỗi kết nối của test harness, deadlock nghiệp vụ và SQLCMD thiếu QUOTED_IDENTIFIER; những lỗi ảnh hưởng nghiệm thu đã được sửa và có kết quả PASS sau sửa.
- Chưa tìm được stderr hoặc tên/sự kiện hook tương ứng với thông báo giao diện. Có hook lifecycle của plugin Ponytail, nhưng việc plugin hiện diện không chứng minh nó gây lỗi. **Nguyên nhân chính xác của Hook failed chưa xác định**; không sửa/tắt hook hoặc cấu hình plugin ngoài phạm vi.

## File chính và sẵn sàng deploy

Dùng `somee-preflight.reviewed.readonly.sql` và `somee-14-to-26.reviewed.sql` cho bản backup đã kiểm chứng ở 14; giữ nguyên các preview gốc để đối chiếu. Generator `scratch/build_somee_review.py --from-count 14` dùng metadata và output CLI đã kiểm định. Các sửa đổi trước đó, bao gồm migration 23–25, vẫn được giữ nguyên; không commit/push/merge.

**Sẵn sàng về source, image và rehearsal trên snapshot này.** Không còn blocker migration/preflight đã biết cho bản backup này. Chưa kết nối hoặc áp dụng Somee production, chưa deploy Render: cần operator xác minh backup/history production mới nhất, network/TLS, secret runtime và storage bền vững trước cutover. Không chạy script mốc 22 khi database thực tế ở 14; không tự sửa history để khớp script.
