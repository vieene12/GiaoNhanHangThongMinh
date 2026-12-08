# Báo cáo triển khai giai đoạn 1 – 07/12/2026

## Kết quả và phạm vi

Đã thống nhất runtime về Admin, Customer, Shipper; kho và điều phối do Admin quản lý. Cả giao khách và liên kho dùng Shipper, kiểm tra người được giao, ca và phạm vi nhiệm vụ. Đã tách phiếu xuất Admin khỏi xác nhận thực nhận Shipper; thêm thu hồi xuất chưa bàn giao bằng chứng từ nhập bù và đối chiếu số kiện lịch sử. Không sửa kiến trúc công nghệ, không commit/push, không triển khai các giai đoạn tiếp theo.

Đã kiểm tra Git status trước sửa và lưu bản sao 22 file chưa commit tại thư mục temp `sdms-phase1-baseline-yylg3nb6` kèm manifest SHA-256 và baseline.patch. Những thay đổi trước đó về session, XSS, phí dự kiến, báo cáo và tra cứu được giữ lại; các test tương ứng tiếp tục chạy.

Migration mới và SQL preview nằm cạnh báo cáo. Chỉ model snapshot và migration mới thay đổi; migration lịch sử không bị chỉnh sửa. Chưa chạy migration vào database hiện tại hoặc production. SQL integration tạo database local riêng theo tiền tố `SDMS_Phase1_Test_`, giữ lại để kiểm tra, không xóa database.

## Kiểm thử và tiêu chí nghiệm thu

Kết quả cuối: **159/159 test .NET qua, 0 lỗi, 0 bỏ qua**, bao gồm integration SQL Server trên database riêng; **3/3 script JavaScript qua**. `git diff --check` qua; EF `has-pending-model-changes` xác nhận không còn thay đổi model thiếu migration. Đã sửa định dạng ngày tra cứu để giữ dấu `/` độc lập thiết lập Windows và bổ sung test dùng thời điểm thực nhận thay thời điểm phân công.

| Nhóm | Bằng chứng |
|---|---|
| Phân quyền | Attribute và HTTP thực: Shipper/Customer bị cấm các lệnh kho; Customer bị cấm điều phối/nhiệm vụ; Admin không nhận thay Shipper; Role cũ bị từ chối; anonymous bị từ chối |
| Migration | Chạy toàn bộ chuỗi migration cũ trên SQL Server mới, nạp dữ liệu cũ, chạy migration mới; đúng 3 Role, gộp membership không trùng, đổi stamp, không nâng quyền; giữ số đơn/tồn/hành trình/COD và người xuất cũ; có archive claim |
| Xung đột dữ liệu | Migration từ chối tài khoản vừa Admin vừa Role Shipper cũ; transaction fixture rollback |
| Xuất và nhận | Chưa Admin xuất thì không nhận; Shipper không xuất; sai người/sai số kiện bị chặn; xác nhận lặp không tạo chứng từ/audit trùng |
| Đồng thời | Hai yêu cầu xuất chỉ tạo một phiếu; nhận và thu hồi đồng thời chỉ một bên thành công, tồn khớp trách nhiệm giữ hàng |
| Thu hồi | Giữ phiếu xuất, thêm một phiếu nhập bù, trả tồn khả dụng, phân công lại được |
| Thiếu kiện | Số thực nhận null/thiếu không được giao thành công hoặc sinh COD; sai lệch chưa xử lý hoặc chỉ đánh dấu xử lý mà thiếu thông tin ngoại lệ vẫn bị chặn |
| Liên kho | Admin xuất, Shipper đúng nhiệm vụ/ca nhận và bàn giao, Admin nhập đích; sai người và ca hết hiệu lực bị chặn; Shipper bàn giao không tự sinh tồn đích |
| Hồi quy | Chạy toàn bộ bộ test .NET và ba script JavaScript hiện có; kết quả cuối được ghi bên dưới |

## Tồn tại và bước triển khai thật

Cập nhật sau nghiệm thu giai đoạn 1: theo yêu cầu người dùng, đã khôi phục kết nối production cùng mật khẩu cũ trong file local `appsettings.Production.json` từ bản build còn lưu. File vẫn bị Git ignore; chưa kiểm tra đăng nhập database production.

- Cần sao lưu/restore thử và đối chiếu trên bản sao dữ liệu thực trước khi triển khai. Test dùng dữ liệu dựng riêng, chưa xác nhận chất lượng dữ liệu production.
- Đã làm trống cấu hình production local bị ignore; file này không được track và không có trong lịch sử Git hiện có. Script kiểm thử vốn dùng biến môi trường và được giữ nguyên. Chủ hosting cần đổi mật khẩu production đã có trên workspace; chưa thể vô hiệu hóa các bản sao bên ngoài và chưa kết nối hosting.
- Chưa kiểm thử giao diện bằng trình duyệt và chưa kiểm thử tải lớn. Razor được biên dịch, phân quyền được kiểm tra qua HTTP và nghiệp vụ qua SQL Server.
- Điểm danh/chốt ca, hàng đã nhận nhưng hết ca chưa xuất phát, phí sau kiểm định, giao lại/hoàn người gửi, COD thực thu/thực nộp và gợi ý điều phối thuộc giai đoạn sau. COD hiện tại được bảo toàn, chưa hoàn thiện mô hình kế toán tiền COD mới.
- Không tự động Down migration: phục hồi bằng backup hoặc migration tiến được duyệt. Không chạy ứng dụng cũ song song sau chuyển Role.

Xem [nghiệp vụ TO-BE và hướng dẫn migration](../TOBE.md).

## Danh sách file

Danh sách tự động bên dưới so sánh với bản chưa commit trước giai đoạn này; những file chỉ chứa sửa đổi cũ được liệt kê riêng để tránh nhầm phạm vi.

### File thay đổi hoặc thêm trong giai đoạn 1

- `Controllers/AdminController.cs`
- `Controllers/HomeController.cs`
- `Controllers/InterWarehouseController.cs`
- `Controllers/ShipperController.cs`
- `Controllers/WarehouseController.cs`
- `Data/ApplicationDbContext.cs`
- `Data/DbInitializer.cs`
- `Data/Migrations/20261207063047_MergeShipperRolesAndSeparateDeliveryHandover.Designer.cs`
- `Data/Migrations/20261207063047_MergeShipperRolesAndSeparateDeliveryHandover.cs`
- `Data/Migrations/ApplicationDbContextModelSnapshot.cs`
- `Models/Entities.cs`
- `Models/RoleMigrationArchive.cs`
- `Program.cs`
- `README.md`
- `Services/DeliveryBatchState.cs`
- `Services/DeliveryHandoverService.cs`
- `Services/DeliveryJourneyState.cs`
- `Services/OrderStateMachine.cs`
- `Services/OrderTracking.cs`
- `Services/RoleNames.cs`
- `Services/ShipperTaskAccess.cs`
- `Views/Admin/DeliveryAssignments.cshtml`
- `Views/Admin/Shifts.cshtml`
- `Views/Admin/Staff.cshtml`
- `Views/Admin/WarehouseAssignments.cshtml`
- `Views/Admin/WarehouseTransfers.cshtml`
- `Views/Shared/_Layout.cshtml`
- `Views/Shipper/Index.cshtml`
- `Views/Shipper/MyDeliveries.cshtml`
- `Views/Shipper/WorkSchedule.cshtml`
- `Views/Warehouse/DeliveryHandover.cshtml`
- `Views/Warehouse/ReceiveOrder.cshtml`
- `appsettings.Production.example.json`
- `docs/TOBE.md`
- `docs/verification/phase1-migration.preview.sql`
- `docs/verification/phase1-report.md`
- `tests/SDMS.Tests/AccountSessionTests.cs`
- `tests/SDMS.Tests/DeliveryBatchRulesTests.cs`
- `tests/SDMS.Tests/OrderTrackingTests.cs`
- `tests/SDMS.Tests/Phase1SqlServerTests.cs`
- `tests/SDMS.Tests/RoleHttpAccessTests.cs`
- `tests/SDMS.Tests/RoleInitializationTests.cs`
- `tests/SDMS.Tests/ShipperAuthorizationTests.cs`
- `tests/SDMS.Tests/WarehouseTransferWorkflowTests.cs`

### File giữ nguyên sửa đổi có sẵn trước giai đoạn 1

- `Controllers/CustomerController.cs`
- `Services/AccountSessionValidation.cs`
- `Views/Admin/Categories.cshtml`
- `Views/Admin/Customers.cshtml`
- `Views/Admin/Routes.cshtml`
- `Views/Admin/Warehouses.cshtml`
- `Views/Customer/CreateOrder.cshtml`
- `Views/Customer/Index.cshtml`
- `Views/Warehouse/Index.cshtml`
- `tests/SDMS.Tests/AdminInputEncodingTests.cs`
- `tests/frontend-safety.test.cjs`
- `tests/shipping-estimate.test.cjs`
- `wwwroot/js/site.js`

Ngoài Git: `appsettings.Production.json` local đang bị ignore đã bỏ thông tin kết nối nhạy cảm.
