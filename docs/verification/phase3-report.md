# Nghiệm thu giai đoạn 3 — vận hành giao nhận

Ngày: 09/12/2026. Nhánh `vy`, không commit/push. Chỉ triển khai giai đoạn 3; giữ nguyên ASP.NET Core MVC, EF Core, SQL Server và 3 Role Admin, Customer, Shipper.

## Phạm vi đã hoàn thành

- Điểm danh, giờ vào/ra thực tế, ca qua đêm, chặn phân công trùng kể cả gia hạn; Admin duyệt gia hạn có lý do. Chỉ nhận nhiệm vụ mới trong ca hiệu lực và đã check-in. Không khóa hoàn tất nhiệm vụ đang thực hiện khi hết ca.
- Phân công cùng kho/tuyến/ca, tối đa 20 đơn/đợt; kiểm tra khối lượng cân, giới hạn kg nếu Admin đặt, nhiệm vụ giao/liên kho đang giữ. Chặn phân công trùng; không thêm đơn sau xuất phát.
- Admin xuất kho và Shipper nhận đủ kiện là hai xác nhận riêng. Không xuất phát khi thiếu kiện, thiếu phiếu xuất hoặc còn vi phạm kho/phí/kiểm định.
- Hết ca A: thu hồi nhiệm vụ chưa nhận/chưa xuất, giữ lịch sử. B: đã nhận chưa xuất phát phải bàn giao kho, Admin đếm và lập hoàn nhập rồi mới đóng đợt. C: đang giao được hoàn tất hoặc Admin duyệt bàn giao cho kho/Shipper khác, không tự đưa về tồn kho.
- Bàn giao có người duyệt, người giao, người nhận, ca nhận, số kiện, thời gian, lý do và kết quả. Người giao giữ trách nhiệm đến khi nhận thực tế. Bàn giao giữa Shipper tạo hành trình kế tiếp cùng lần giao, tham chiếu phiếu xuất gốc; không xuất kho giả.
- Giao có ảnh bằng chứng; thành công cần người thực nhận, kiểm đủ kiện; thất bại cần lý do và hoàn nhập được Admin xác nhận. Tối đa 3 lần giao khách mặc định, cấu hình được và lưu giới hạn theo đơn. Tạo hành trình giao lại mới sau xử lý/đóng đợt cũ.
- Hoàn người gửi là nhiệm vụ riêng dùng Role Shipper, phân biệt hoàn nhập kho. Chốt thông tin địa chỉ/người nhận hoàn từ người gửi. Phí hoàn 50% phí chính thức, cấu hình được, miễn khi lỗi vận chuyển; không khấu trừ COD. Tái kiểm định sau lần giao giữ nguyên phí vận chuyển đã chốt.
- Đóng đợt kiểm chứng từ, tồn kho, hàng hoàn và bàn giao; check-out/chốt ca kiểm công việc còn mở. Chụp số COD đã thu còn giữ để phục vụ giai đoạn 4, chưa đối soát/chi trả.
- Các trang mới: Admin bàn giao/gia hạn/chốt ca; Shipper điểm danh/bàn giao; Admin kho kiểm đếm hoàn nhập. Lịch sử Customer/Shipper hiển thị nhiệm vụ hoàn và bàn giao đúng mục đích. Bảng rộng cuộn trong khung trên điện thoại; sidebar ẩn theo chiều rộng thực tế.

## Migration và bảo toàn dữ liệu

Migration mới: `20261208074418_CompleteDeliveryShiftOperations` (kèm Designer, snapshot và [SQL preview](phase3-migration.preview.sql)). Không sửa migration cũ. So SHA256 với 93 file nền đầu giai đoạn: không mất file, các migration cũ nguyên vẹn. Không khôi phục/xóa thay đổi giai đoạn 1–2.

| Schema | Thay đổi |
|---|---|
| `DonHang` | Số lần/giới hạn giao khách, phí/miễn phí/lý do hoàn, địa chỉ/tên/điện thoại người nhận hoàn |
| `HanhTrinhDonHang` | Loại nhiệm vụ, lần giao, người thực nhận, liên kết phiếu xuất gốc của bàn giao |
| `PhanCongCa` | Check-out, chốt ca/người chốt/ghi chú, gia hạn/người duyệt/lý do, giới hạn kg, snapshot COD, rowversion |
| `DotGiaoHang` | Giờ xuất phát, người đóng, snapshot COD |
| `NhapKho` | Liên kết biên bản bàn giao, index unique có lọc |
| `BanGiaoNhiemVu` (mới) | Nguồn/đích, trạng thái, số kiện, xác nhận ngoại lệ, người xác nhận, timestamps, rowversion; FK Restrict và một bàn giao hoạt động trên mỗi hành trình nguồn |

Migration chỉ suy ra số lần giao/ordinal từ kết quả giao khách lịch sử có thật; không thêm giờ vào/ra, ảnh hoặc người nhận giả. Hồ sơ cũ thiếu số kiện nhận vẫn được kiểm đếm hoàn nhập hiện tại dựa phiếu xuất, giữ nguyên trường lịch sử chưa biết. Down bị chặn để không xóa lịch sử; rollback triển khai dùng backup đã xác minh hoặc migration tiến được duyệt.

Bản sao `SDMS_Acceptance_*` tạo bằng COPY_ONLY backup, VERIFYONLY, RESTORE rồi migrate; database `SDMS_Phase1_Test_*`, `SDMS_Phase2_Test_*`, `SDMS_Phase3_Test_*` dùng fixture riêng. Không áp migration vào nguồn hoặc production. Database nguồn cục bộ vẫn dừng tại `20261116052700_RemoveNhanVienPlaintextPassword`. Production config local bị ignore giữ nguyên theo yêu cầu khôi phục trước đó; không in mật khẩu, không kết nối production.

## Transaction, concurrency, idempotency

Các thao tác dùng transaction Serializable, khóa nhân viên có thứ tự và khóa đơn, rowversion cùng unique index hiện có/mới. Mọi quyết định quyền theo tài khoản đăng nhập và nhiệm vụ được giao; Shipper không được nhập/xuất/hoàn kho. Lặp xác nhận không nhân đôi phiếu, số lần giao hoặc COD. Bàn giao sang người mới lưu cả hai hành trình trong cùng transaction; test cố tình làm lần Save thứ hai lỗi và chứng minh nguồn/đợt/biên bản được rollback. Nhật ký dùng bảng hệ thống hiện có.

## Kết quả kiểm thử

| Bộ kiểm thử | Kết quả / phạm vi |
|---|---|
| `dotnet test tests/SDMS.Tests/SDMS.Tests.csproj --no-restore` với `SDMS_SQL_TEST_SERVER=.\SQLEXPRESS` | **192 đạt, 0 lỗi, 0 bỏ qua**, bao gồm SQL Server thật |
| 3 bộ JS `customer-report`, `frontend-safety`, `shipping-estimate` | **3 đạt**, COD tách doanh thu, an toàn render, ước phí |
| EF pending-model check | Không có thay đổi model chưa migration |
| Migration copy/history | Role/account/nhân viên/đơn/tồn kho/hành trình/chứng từ/COD fixture cũ còn nguyên; kiểm constraints trên SQL Server |
| SQL giai đoạn 3 | Check-in đồng thời chỉ một audit; ca qua đêm; trùng/gia hạn; A/B/C; trả kho thiếu và nhận ngoại lệ; 20 đơn/kg; 3 lần giao; hoàn người gửi; COD không phát sinh khi hoàn; 2 Shipper tranh đơn, nhận lặp; bàn giao/rollback |
| Chrome giai đoạn 1 | Đăng nhập thật 3 Role, menu/URL trái quyền, tạo đơn, kiểm định, xuất/nhận/giao khách và vận chuyển liên kho |
| Chrome giai đoạn 2 | Kiểm định/phân loại, tăng/giảm/từ chối phí, hàng cấm/tạm giữ, từ chối nhận/thu hồi xuất, trả tại kho, phân loại liên kho, mobile |
| Chrome giai đoạn 3 | Nhận thiếu và chặn xuất phát; bàn giao hàng đã nhận chưa xuất phát; Admin hoàn nhập; 3 lần thất bại và nhập lại; hoàn người gửi; lịch sử và minh chứng; check-out/chốt ca; mobile |

Script Chrome chạy Chrome headless qua Playwright cài ở thư mục temp; không thêm dependency sản phẩm. Kết nối Browser tích hợp gặp lỗi runtime `missing sandboxPolicy`, dùng fallback Chrome trên localhost. Chạy bằng tài khoản test ngẫu nhiên trên bản sao, không dùng mật khẩu production. Minh chứng `phase1-ui/`, `phase2-ui/`, `phase3-ui/` có ảnh và `result.json` cùng database test.

Lần chạy mobile ban đầu đo trước hiệu ứng/font hoàn tất nên báo tràn không ổn định; sửa test chờ font/animation. Qua kiểm ảnh cũng sửa độ ẩn sidebar và bảng bị ép cột; không đổi nghiệp vụ.

## Giới hạn và việc chưa triển khai

- Ca hết hạn, ca qua đêm, tranh chấp đồng thời và bàn giao giữa Shipper được kiểm thử SQL/controller, chưa tự động hóa từng tổ hợp đó qua Chrome. Chrome đã chạy các luồng chính nêu trên; không tuyên bố mọi trường hợp đều có E2E giao diện.
- Dữ liệu nguồn hiện không có đơn nghiệp vụ; fixture SQL có lịch sử cũ để kiểm migration nhưng chưa thay thế nghiệm thu trên bản sao dữ liệu production có tải thực tế. Chưa kiểm tải, không chạy production.
- Giới hạn kg do Admin đặt theo ca; chưa có danh mục phương tiện/tải trọng. Chưa triển khai GPS, lương, COD nâng cao, Smart Dispatch, bồi thường/giải quyết tài chính sai lệch. Sai lệch kho được ghi biên bản và tạm giữ để Admin xử lý.
- Một số trang cũ có cảnh báo EF nhiều collection Include; cần đánh giá hiệu năng với dữ liệu lớn sau đồ án. HTTP localhost có cảnh báo thiếu HTTPS port; không phải kiểm thử cấu hình hosting.
- Chứng từ ảnh lưu theo cơ chế file hiện có. Chưa tích hợp kho ảnh ngoài; khi triển khai cần sao lưu cả file minh chứng cùng database.
- Các ca cũ không có điểm danh không được tự backfill; Admin phải đối chiếu. Không chuyển nhân viên cũ thành Admin.

Dừng sau giai đoạn 3 để chủ dự án nghiệm thu; không chạy giai đoạn 4, không commit/push, không áp migration production.

## Danh sách file thay đổi của riêng giai đoạn 3

So sánh với manifest trước giai đoạn 3 và trạng thái Git ban đầu, không gộp thay đổi có sẵn của các giai đoạn trước (bao gồm scratch/test_interwarehouse_http.py được giữ nguyên). Danh sách dưới gồm 69 file, kể cả ảnh và kết quả được tạo lại khi chạy hồi quy.

- `Controllers/AdminController.cs`
- `Controllers/InterWarehouseController.cs`
- `Controllers/ShipperController.cs`
- `Controllers/WarehouseController.cs`
- `Data/ApplicationDbContext.cs`
- `Data/Migrations/20261208074418_CompleteDeliveryShiftOperations.Designer.cs`
- `Data/Migrations/20261208074418_CompleteDeliveryShiftOperations.cs`
- `Data/Migrations/ApplicationDbContextModelSnapshot.cs`
- `Models/Entities.cs`
- `Models/TaskHandover.cs`
- `Program.cs`
- `Services/DeliveryBatchState.cs`
- `Services/DeliveryHandoverService.cs`
- `Services/DeliveryJourneyState.cs`
- `Services/DeliveryOperationsOptions.cs`
- `Services/DeliveryOperationsService.cs`
- `Services/DeliveryTaskKind.cs`
- `Services/OrderCustody.cs`
- `Services/OrderStateMachine.cs`
- `Services/OrderTracking.cs`
- `Services/ShipperTaskAccess.cs`
- `Services/WarehouseInspectionService.cs`
- `Views/Admin/DeliveryAssignments.cshtml`
- `Views/Admin/ShiftOperations.cshtml`
- `Views/Admin/Shifts.cshtml`
- `Views/Customer/Track.cshtml`
- `Views/Shared/_Layout.cshtml`
- `Views/Shared/_WarehouseOrderInfo.cshtml`
- `Views/Shipper/DeliveryHistory.cshtml`
- `Views/Shipper/MyDeliveries.cshtml`
- `Views/Shipper/Operations.cshtml`
- `Views/Shipper/UpdateStatus.cshtml`
- `Views/Shipper/WorkSchedule.cshtml`
- `Views/Warehouse/History.cshtml`
- `Views/Warehouse/Index.cshtml`
- `Views/Warehouse/TaskReturns.cshtml`
- `appsettings.json`
- `docs/TOBE.md`
- `docs/verification/phase1-ui/admin-handover.png`
- `docs/verification/phase1-ui/result.json`
- `docs/verification/phase1-ui/shipper.png`
- `docs/verification/phase2-ui/customer-fee.png`
- `docs/verification/phase2-ui/customer-returned.png`
- `docs/verification/phase2-ui/history.png`
- `docs/verification/phase2-ui/inspection-desktop.png`
- `docs/verification/phase2-ui/inspection-mobile.png`
- `docs/verification/phase2-ui/result.json`
- `docs/verification/phase2-ui/shipper-handling.png`
- `docs/verification/phase3-migration.preview.sql`
- `docs/verification/phase3-report.md`
- `docs/verification/phase3-ui/closed-shift.png`
- `docs/verification/phase3-ui/inspection-desktop.png`
- `docs/verification/phase3-ui/operations-mobile.png`
- `docs/verification/phase3-ui/result.json`
- `docs/verification/phase3-ui/sender-return-history.png`
- `docs/verification/phase3-ui/warehouse-count.png`
- `tests/SDMS.Tests/DeliveryPhase3Tests.cs`
- `tests/SDMS.Tests/ExpiredBatchWithdrawalTests.cs`
- `tests/SDMS.Tests/OperationalTestFactory.cs`
- `tests/SDMS.Tests/OrderTrackingTests.cs`
- `tests/SDMS.Tests/Phase1CopyAcceptanceTests.cs`
- `tests/SDMS.Tests/Phase1SqlServerTests.cs`
- `tests/SDMS.Tests/PickupBatchValidationTests.cs`
- `tests/SDMS.Tests/RoleHttpAccessTests.cs`
- `tests/SDMS.Tests/WarehouseTransferWorkflowTests.cs`
- `tests/phase1-browser-acceptance.cjs`
- `tests/phase2-browser-acceptance.cjs`
- `tests/phase3-browser-acceptance.cjs`
- `wwwroot/css/site.css`

## Đối chiếu sau Chrome cuối

Bản sao cuối: `SDMS_Acceptance_164b551efd`. Cả 3 result.json `passed=true`, không page error. SQL DBCC CHECKCONSTRAINTS không có vi phạm; đúng 3 Role. Ca UI_PC có check-in, check-out và Admin chốt ca; COD snapshot 50.000, không tự nộp/khấu trừ/thanh toán. Không còn biên bản bàn giao hoạt động. Database nguồn cục bộ giữ 0 đơn, 1 tài khoản và migration trước giai đoạn 1. Không đọc hoặc thay đổi database production.
