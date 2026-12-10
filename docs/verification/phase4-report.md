# Giai đoạn 4 — COD và đối soát tài chính SDMS

Ngày 10/12/2026. Nhánh `vy`, nền `4796ec9`; Git sạch trước triển khai. Đã đọc TOBE và báo cáo giai đoạn 1–3, rà soát `ThanhToan`, luồng giao hàng, đóng đợt/chốt ca, báo cáo, menu, các action COD và migration. Không commit/push, không truy cập production, không áp migration lên nguồn đang dùng. Chỉ giai đoạn 4, không làm giai đoạn 5.

## Nghiệm thu COD trước mở rộng

Baseline **192/192 .NET, 0 bỏ qua và 3/3 bộ JavaScript đạt** trên SQL Server cục bộ. Nghiệp vụ kho, phân quyền và giao nhận giai đoạn trước được giữ.

COD cũ có unique theo đơn, luồng Admin chuyển đã thu → đã nộp → đối soát, snapshot tiền giữ theo ca/đợt và báo cáo phí tách COD. Các khoảng trống so với yêu cầu mới: xác nhận giao tự lấy COD đơn làm thực thu; một trạng thái dùng chung nhiều bước; chưa kê khai/nhận từng lần có phân bổ; chưa có điều chỉnh, số duyệt và trả Customer. Vì vậy giữ bản ghi cũ nhưng không coi nhãn cũ là bằng chứng tiền thực nhận hoặc đã trả.

## Chức năng hoàn thành

- Đúng Admin, Customer, Shipper; không thêm Role/Actor kế toán. Kiểm quyền cả controller, tài khoản nhân viên hoạt động, sở hữu khoản và chứng từ.
- Giao khách có COD phải nhập rõ thực thu; thiếu đầu vào bị chặn trước khi ghi thành công. Thu đủ/thiếu/thừa/0 được lưu độc lập số phải thu. Đơn không COD không sinh khoản thu; thất bại hoặc hoàn người gửi không thu COD. Giao xác nhận lặp không thu trùng.
- Shipper kê khai một phần, nhiều lần và gộp nhiều đơn của mình; kê khai giữ chỗ số tiền nhưng chưa làm giảm tiền đang giữ.
- Admin xác nhận số thực nhận từng dòng, có file chứng từ; số khác kê khai cần nguyên nhân/trách nhiệm/phương án. Không sửa số kê khai để làm khớp giả.
- Đối soát chặn khi chưa xác minh thu hoặc còn kê khai chờ nhận; số duyệt không vượt phải thu/thực nhận hoặc nhỏ hơn đã trả. Chênh lệch/duyệt thiếu phải có quyết định, trách nhiệm, phương án và chứng từ.
- Thanh toán thủ công một phần/toàn bộ, gộp các đơn cùng Customer, lưu chứng từ và người xác nhận. Chặn vượt số duyệt/thực nhận còn lại, không trừ phí vận chuyển/hoàn/lương.
- Điều chỉnh thu/nhận bằng bút toán cộng/trừ mới có chứng từ. Sau thay đổi tiền, đối soát cũ mất hiệu lực cấp quyền chi nhưng lịch sử và số đã trả vẫn giữ; phải đối soát lại. Không sửa/xóa chứng từ đã xác nhận; chỉ kê khai chưa nhận được hủy có lý do.
- Customer xem COD theo đơn, tiền chờ đối soát/duyệt/trả, đã trả, phần phải thu chưa được duyệt và lịch sử. Chỉ tải phiếu trả tiền của chính mình; không tải chứng từ bàn giao Shipper–Admin hoặc Customer khác.
- Shipper thấy tiền theo hành trình/ca/đợt, đang giữ, giữ chỗ và lịch sử. Admin thấy tổng phải thu, thực thu, thực nhận, chênh lệch và số chờ trả. Thu thiếu/thừa được trình bày riêng để không bù che sai lệch.
- Đóng đợt chỉ kiểm trách nhiệm hàng và snapshot tiền. Check-out lưu giờ kết thúc; chốt ca kiểm trách nhiệm tiền. Còn tiền/phiếu chờ hoặc chênh lệch chưa xử lý thì không chốt thông thường. Admin được duyệt phương án trách nhiệm có chứng từ để chốt khi còn giữ tiền; snapshot vẫn ghi đúng số giữ, không tạo nộp giả. Không đợi doanh nghiệp trả Customer mới chốt ca.
- Báo cáo doanh thu chỉ cộng phí vận chuyển; phí hoàn hiển thị riêng; COD không được cộng vào doanh thu. Các action COD một bước cũ chỉ điều hướng sang sổ mới, không còn đổi nhãn làm bằng chứng thu/nộp.

## Schema và migration

Migration mới **`20261210035421_CompleteCodFinancialLedger`**; [SQL preview](phase4-migration.preview.sql). Kiến trúc ASP.NET Core MVC, EF Core, SQL Server giữ nguyên; không thêm package ứng dụng.

| Bảng | Thay đổi |
|---|---|
| `ThanhToan` | Thêm `CodExpected`, `CodCollected` nullable decimal(18,2), `CodJourneyId` nullable FK Restrict, `CodRevision`, `RowVersion`; giữ toàn bộ cột/giá trị cũ và unique khoản COD/đơn |
| `ChungTuCOD` (mới) | Loại chứng từ, trạng thái, UUID chống lặp + fingerprint, người lập/xác nhận, thời gian, nguyên nhân/trách nhiệm/phương án, tên file chứng từ, duyệt chốt ca, rowversion; FK nhân viên Restrict |
| `PhanBoCOD` (mới) | Chứng từ, khoản theo đơn, số kê khai/điều chỉnh/duyệt/trả, thực nhận nullable, phiên bản; tiền decimal(18,2); unique chứng từ+khoản, FK Restrict |

Hai bảng mới dùng chung các loại chứng từ, tránh thêm bảng cho từng nghiệp vụ. Không backfill thực thu/thực nhận/đã trả hoặc tự suy ra từ nhãn cũ. Đã test ba trạng thái COD cũ đều giữ nguyên số tiền/trạng thái nhưng trường xác minh mới null, chưa có số dư được chi. Xác minh lịch sử là thao tác Admin mới có chứng từ, giữ nguyên số tiền gốc và chốt căn cứ phải thu tại thời điểm xác minh.

Không sửa migration lịch sử. Down giai đoạn 4 bị chặn để không xóa tiền/chứng từ; rollback triển khai dùng backup đã xác minh hoặc migration tiến. Chỉ migrate database test `SDMS_Phase4_Test_*`, các fixture hồi quy riêng và bản sao `SDMS_Acceptance_*`. Nguồn local vẫn ở migration trước giai đoạn 1; không mở kết nối production. Cấu hình production local đã khôi phục trước đó vẫn bị ignore và không thay đổi.

## Quy trình trạng thái và số dư

| Chiều | Trạng thái / cách xác định |
|---|---|
| Thu | Chưa thu (đơn chưa có khoản), chưa xác minh lịch sử, đã khai báo thu (thực thu nullable khác null, kể cả 0) |
| Bàn giao | Chưa nộp / nộp một phần / đã nộp đủ từ thực nhận so với thực thu; số thừa vẫn là chênh lệch cần giải trình |
| Đối soát | Chờ xác minh / có chênh lệch / đã đối soát đúng phiên bản tiền |
| Thanh toán | Chưa đủ điều kiện / chờ thanh toán / thanh toán một phần / đã thanh toán số được duyệt |
| Kê khai | Pending → Confirmed hoặc Cancelled; không sửa/xóa sau xác nhận |
| Các chứng từ Admin | Confirmed một lần; thay đổi bằng chứng từ điều chỉnh và đối soát lại |

Thực thu = khai báo/xác minh + điều chỉnh thu. Thực nhận = phân bổ nhận đã xác nhận + điều chỉnh nhận. Đang giữ = max(0, thực thu − thực nhận). Kê khai pending chỉ giữ chỗ, chưa phải tiền đã nhận. Đã trả = tổng phiếu trả đã xác nhận. Còn trả được phép = số duyệt còn hiệu lực − đã trả, đồng thời không vượt thực nhận còn lại. Không đồng nhất số kê khai, số nộp và số đã trả Customer.

Chốt ca ngoại lệ không xóa nghĩa vụ tiền: phải đối soát đúng phiên bản, có người chịu trách nhiệm, phương án, file và Admin chọn duyệt chốt ca. Tiền vẫn hiện đang giữ. Số duyệt thiếu hiển thị riêng phần chưa được duyệt, không tuyên bố Customer đã nhận đủ COD khai báo.

## An toàn ghi sổ

Transaction Serializable và SQL application lock chung bảo vệ các giao dịch sổ, việc ghi thu khi giao và chốt ca. Request UUID unique + fingerprint nội dung ngăn lặp; dùng lại UUID với nội dung khác bị từ chối. Rowversion, FK Restrict và unique phân bổ bổ sung bảo vệ. Server kiểm số tiền, sở hữu, phiên bản và số dư; không dùng tổng tiền client gửi làm số dư thật. Không có endpoint sửa/xóa chứng từ đã xác nhận.

Khóa chung là lựa chọn chủ động cho quy mô đồ án, có comment `shortcut:`; nếu có tải lớn thực tế mới chuyển khóa theo khoản, phải giữ thứ tự tránh deadlock. Không đo tải trong giai đoạn này.

Chứng từ thật PDF/PNG/JPEG tối đa 5 MB, kiểm chữ ký file, tên do server sinh, lưu ngoài wwwroot tại `App_Data/cod-proofs` (Git ignore). Tải qua controller kiểm quyền. File mới không được tham chiếu sau lỗi hoặc request lặp được dọn; chứng từ lịch sử không bị xóa. Cần backup thư mục file cùng database.

## Kiểm thử

Lệnh .NET: `SDMS_SQL_TEST_SERVER=.\SQLEXPRESS dotnet test tests/SDMS.Tests/SDMS.Tests.csproj --no-restore` (đặt biến môi trường theo PowerShell). Kết quả **209/209 đạt, 0 lỗi, 0 bỏ qua**: 192 baseline giữ nguyên số lượng, thêm 17 test case; các SQL test cũ được cập nhật đầu vào thực thu và quy tắc chốt ca có tiền, không bỏ các kiểm tra trước.

Ba bộ JavaScript hiện có đều đạt. Build không có lỗi hoặc warning biên dịch. EF pending-model check khớp migration; git diff --check không lỗi khoảng trắng.

| Yêu cầu bắt buộc | Bằng chứng |
|---|---|
| Không COD, thu đủ/thiếu/thừa/0 | SQL controller giao thật, không nhập thực thu bị chặn, COD=0 không tạo khoản, xác nhận lặp một khoản |
| Nộp một phần/nhiều lần/gộp | SQL và Chrome hai đợt kê khai nhiều đơn, giữ chỗ và số giữ độc lập |
| Admin nhận khác kê khai | SQL/Chrome, không đủ giải trình bị chặn, lưu cả số kê khai/thực nhận |
| Điều chỉnh và chênh lệch | SQL điều chỉnh có dấu, giữ lịch sử, không cho âm hoặc giảm dưới đã trả, đối soát cũ mất hiệu lực |
| Đối soát còn chưa xác minh | SQL/Chrome chặn khi legacy chưa xác minh hoặc phiếu đang pending |
| Trả một phần/toàn bộ/vượt số dư | SQL/Chrome, gộp đúng Customer, không vượt phê duyệt/thực nhận, giữ lịch sử từng lần |
| Trùng/đồng thời | SQL hai payout tranh cùng số dư chỉ một thắng; cùng UUID kê khai hai request chỉ một chứng từ; giao hàng lặp không thu trùng |
| Quyền | 9 case HTTP mới trái Role; SQL Shipper khác khoản không kê khai được; Chrome Customer khác không xem khoản/tải phiếu, Customer không tải phiếu nhận tiền hoặc POST Admin |
| Chốt ca | SQL và Chrome chặn còn giữ tiền; SQL duyệt phương án giữ 60 vẫn chốt, giữ đúng snapshot; Chrome chốt sau nhận tiền trước lần trả Customer cuối |
| Migration lịch sử | SQL tạo trước migration 4, ba nhãn cũ giữ nguyên tiền/trạng thái, trường xác minh null; fixture hồi quy lịch sử đơn/kho/COD vẫn chạy |
| Rollback | SQL cố tình lỗi CHECK ở dòng phân bổ thứ hai; cả phiếu trả nhiều đơn và audit rollback, hai khoản không bị trả dở |
| Doanh thu | SQL gọi Admin OrderReport: phí vận chuyển 12.345, phí hoàn 500 riêng, không cộng COD dù có khoản phải thu/đã trả lớn hơn |
| Biên tiền | decimal giới hạn 0/0.01/1 tỷ, quá 2 số lẻ, âm, quá trần và decimal.MinValue bị từ chối không overflow |

Chrome dùng `tests/phase4-browser-acceptance.cjs`, đăng nhập thật, CSRF và upload file thật. Trình duyệt tích hợp lỗi `missing sandboxPolicy`; dùng Chrome headless qua playwright-core trong temp, không thêm dependency dự án. Minh chứng [phase4-ui/result.json](phase4-ui/result.json) và ảnh cùng thư mục. Luồng hồi quy Chrome giai đoạn 1–3 được chạy riêng, không trộn số dư demo COD vào lần nghiệm thu tài chính.

## Kịch bản demo COD

1. Customer tạo A COD 50.000, B COD 30.000 và C không COD. Admin kiểm định/nhập, phân ca và điều phối; Admin xuất riêng, Shipper nhận đủ và xuất phát.
2. Shipper giao A thực thu 45.000, B 35.000, C 0; A thiếu 5.000, B thừa 5.000 được hiển thị riêng. C không có giao dịch COD. Bỏ trống thực thu A bị chặn.
3. Đóng đợt hàng, check-out giờ làm. Admin chốt ca thử bị chặn do tiền còn giữ.
4. Shipper kê khai lần 1 A 20.000 + B 15.000. Admin đếm A 18.000 + B 15.000, ghi lý do/trách nhiệm/phương án/chứng từ cho sai lệch 2.000. Chưa nhận đủ tiền không được đối soát để chi vượt thực nhận.
5. Kê khai/nhận lần 2 A 27.000 + B 20.000. Admin thực nhận tổng A 45.000, B 35.000; khoản thiếu kê khai cũ và thu thiếu/thừa vẫn lưu lịch sử.
6. Admin đối soát theo biên bản: duyệt A 45.000, B 30.000. Phần phải thu A chưa được duyệt 5.000 và khoản thừa B 5.000 có phương án riêng; không bù trừ hoặc trừ phí vận chuyển.
7. Admin trả lần 1 A 25.000 + B 15.000 với chứng từ. Gửi lặp cùng UUID không trả lại; thử A 20.001 bị chặn vì còn được trả 20.000.
8. Admin chốt ca sau bàn giao tiền; không đợi Customer nhận hết. Sau đó trả lần 2 A 20.000 + B 15.000. Customer thấy đã nhận 75.000, lịch sử hai lần trả, phần chưa được duyệt và chỉ tải được phiếu của mình.
9. Demo bổ sung bằng SQL: điều chỉnh thực nhận/thu có dấu, đối soát lại; phương án chốt ca ngoại lệ khi còn giữ tiền; request đồng thời và rollback.

## Giới hạn và vấn đề còn tồn tại

- Chưa chạy production, bản sao production, tải lớn, thiết bị mobile thật, Firefox/Safari hoặc quyền SQL của hosting. Nguồn local không có lịch sử đơn; fixture SQL và Chrome có dữ liệu giả lập không rỗng để kiểm bảo toàn.
- Chrome chạy luồng đầy đủ ba Role; các hoán vị điều chỉnh, rollback, request đồng thời, xác minh legacy và chốt ca ngoại lệ chủ yếu kiểm SQL/controller, không tuyên bố mọi tổ hợp đều có E2E UI.
- Tài chính thủ công có bằng chứng; không xác minh giao dịch ngân hàng, không tự trả tiền. Chưa có chuyển khoản tự động, kế toán tổng hợp, lương, AI hoặc Smart Dispatch. Phương án bồi thường/hoàn tiền thừa lưu biên bản và điều chỉnh, chưa có module bồi thường riêng.
- Form tối đa 5 dòng/phiếu trên UI, service tối đa 100 dòng và hỗ trợ nhiều lần. Trang sổ tính tổng tất cả khoản thuộc quyền, lịch sử hiển thị 200 phiếu gần nhất; chưa tối ưu phân trang khi dữ liệu lớn.
- File chứng từ lưu filesystem cục bộ, cần cấu hình quyền ghi và backup khi triển khai. Không được triển khai phiên bản cũ song song vì endpoint cũ không hiểu sổ/phiên bản mới.
- Cảnh báo EF nhiều collection trên một số màn hình cũ và thiếu HTTPS port ở localhost vẫn là giới hạn môi trường/hiệu năng đã nêu trước; không làm thay đổi kết quả kiểm thử.

Không còn lỗi chặn đã biết trong phạm vi đã kiểm thử. Dừng để nghiệm thu giai đoạn 4; không commit/push và chưa triển khai giai đoạn 5.

## Danh sách file thay đổi

Danh sách lấy từ Git so với `4796ec9`; gồm code, test, migration, tài liệu và ảnh hồi quy.

- `.gitignore`
- `Controllers/AdminController.cs`
- `Controllers/CodController.cs`
- `Controllers/ShipperController.cs`
- `Data/ApplicationDbContext.cs`
- `Data/Migrations/20261210035421_CompleteCodFinancialLedger.Designer.cs`
- `Data/Migrations/20261210035421_CompleteCodFinancialLedger.cs`
- `Data/Migrations/ApplicationDbContextModelSnapshot.cs`
- `Models/CodLedger.cs`
- `Models/Entities.cs`
- `Program.cs`
- `Services/CodLedgerService.cs`
- `Services/DeliveryOperationsService.cs`
- `Views/Admin/OrderReport.cshtml`
- `Views/Cod/Index.cshtml`
- `Views/Customer/Index.cshtml`
- `Views/Shared/_Layout.cshtml`
- `Views/Shipper/MyDeliveries.cshtml`
- `Views/Shipper/UpdateStatus.cshtml`
- `Views/Shipper/WorkSchedule.cshtml`
- `docs/TOBE.md`
- `docs/verification/phase1-ui/admin-handover.png`
- `docs/verification/phase1-ui/customer.png`
- `docs/verification/phase1-ui/result.json`
- `docs/verification/phase1-ui/shipper.png`
- `docs/verification/phase2-ui/customer-fee.png`
- `docs/verification/phase2-ui/customer-returned.png`
- `docs/verification/phase2-ui/history.png`
- `docs/verification/phase2-ui/inspection-desktop.png`
- `docs/verification/phase2-ui/inspection-mobile.png`
- `docs/verification/phase2-ui/result.json`
- `docs/verification/phase2-ui/shipper-handling.png`
- `docs/verification/phase3-ui/closed-shift.png`
- `docs/verification/phase3-ui/inspection-desktop.png`
- `docs/verification/phase3-ui/operations-mobile.png`
- `docs/verification/phase3-ui/result.json`
- `docs/verification/phase3-ui/sender-return-history.png`
- `docs/verification/phase3-ui/warehouse-count.png`
- `docs/verification/phase4-migration.preview.sql`
- `docs/verification/phase4-report.md`
- `docs/verification/phase4-ui/customer-paid.png`
- `docs/verification/phase4-ui/customer-partial.png`
- `docs/verification/phase4-ui/inspection-desktop.png`
- `docs/verification/phase4-ui/partial-remittance.png`
- `docs/verification/phase4-ui/result.json`
- `docs/verification/phase4-ui/shipper-mobile.png`
- `tests/SDMS.Tests/CodPhase4Tests.cs`
- `tests/SDMS.Tests/DeliveryPhase3Tests.cs`
- `tests/SDMS.Tests/Phase1CopyAcceptanceTests.cs`
- `tests/SDMS.Tests/Phase1SqlServerTests.cs`
- `tests/SDMS.Tests/RoleHttpAccessTests.cs`
- `tests/phase1-browser-acceptance.cjs`
- `tests/phase3-browser-acceptance.cjs`
- `tests/phase4-browser-acceptance.cjs`

## Đối chiếu nghiệm thu cuối

- Bản sao Chrome hồi quy giai đoạn 1–3: `SDMS_Acceptance_fa81a6b2a6`; cả 3 script đạt.
- Bản sao COD cuối: `SDMS_Acceptance_c96c18ffeb`; E2E đạt, không page error. Phải thu/thực thu 80.000; kê khai 82.000, thực nhận 80.000; duyệt 75.000, trả 75.000 qua 2 phiếu. Sai lệch −2.000 kê khai và thiếu/thừa thu riêng vẫn giữ lịch sử, không tự khấu trừ.
- Không còn phiếu pending; ca UI_PC đã chốt, snapshot đang giữ 0. DBCC CHECKCONSTRAINTS trên bản sao và nguồn local không có vi phạm.
- Nguồn local: 0 đơn, 1 tài khoản; migration cuối `20261116052700_RemoveNhanVienPlaintextPassword`. Không migrate nguồn/production, không dùng mật khẩu production.
- SHA-256 migration cũ so với manifest đầu giai đoạn giữ nguyên (trừ model snapshot phải cập nhật); không mất file migration. File bí mật và `App_Data/cod-proofs` bị Git ignore.
- Danh sách trên gồm 54 file của riêng giai đoạn 4, kể cả ảnh/kết quả hồi quy. Git vẫn ở nền `4796ec9`; không commit/push.
