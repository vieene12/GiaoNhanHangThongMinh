# Báo cáo giai đoạn 2 — nghiệp vụ kho SDMS

Cập nhật 08/12/2026. Giữ ASP.NET Core MVC, EF Core, SQL Server và đúng ba Role. Không commit/push, không cập nhật database nguồn hoặc production, không thay đổi cấu hình production local đã được khôi phục theo yêu cầu trước đó.

## Điều kiện tiếp tục từ giai đoạn 1

[Nghiệm thu giai đoạn 1](phase1-acceptance.md) đã đạt trước khi sửa nghiệp vụ giai đoạn 2: 160/160 test .NET và 3/3 script JavaScript; đăng nhập và điều hướng ba Role qua Chrome, URL trực tiếp bị cấm đúng quyền, E2E giao khách và liên kho. Đã backup COPY_ONLY/VERIFYONLY/RESTORE database local sang `SDMS_Acceptance_*`, kiểm tra bảo toàn tài khoản và nhân viên, kiểm thử lịch sử không rỗng bằng fixture SQL riêng. Không dùng production.

Trước sửa đã lưu 57 file chưa commit cùng manifest SHA-256 tại temp `sdms-phase2-baseline-o783d6ap`. Không reset hoặc ghi đè các sửa đổi cũ. Migration giai đoạn 1 và migration lịch sử được giữ nguyên.

## Chức năng hoàn thành

- Admin tra mã, kiểm đếm, cân, ghi bao bì/tình trạng, phân loại và kết quả kiểm định. Lưu người, thời gian, phiên bản và ghi chú từng lần, không ghi đè lịch sử kiểm định.
- Bảy phân loại xử lý dùng danh mục `NhomHang`. Hàng cấm không được đạt; hàng đặc thù phải có lưu ý xử lý, hiển thị ở giao khách và liên kho. Không tự thêm phụ phí.
- Tách trường khối lượng khai báo, cân thực tế, tính cước; phí tạm tính, chính thức và căn cứ tính tại thời điểm chốt. `ShippingFeeService` chứa nguyên công thức server cũ. Không nhận phí gửi từ client. Giữ nguyên phí lịch sử, cả khi kiểm định lại đơn cũ.
- Phí tăng chờ đúng Customer xác nhận đúng phiên bản. Chặn phân công và xuất vận chuyển khi chưa chấp thuận. Phí giảm/bằng không cần xác nhận, thông báo trong tài khoản Customer. Không tự gửi SMS/email.
- Hàng không đạt: tạm giữ khi kho đã giữ; từ chối tại quầy không tạo tồn/phiếu nhập khi người gửi vẫn giữ; từ chối phí hoặc từ chối tiếp nhận sau khi đã giữ đưa vào chờ trả tại kho.
- Trả người gửi tại quầy: Admin kiểm đếm, xác nhận người nhận/biên nhận và tạo phiếu xuất trả. Không xóa chứng từ cũ, không tự triển khai giao hoàn bởi Shipper hoặc phí hoàn.
- Shipper báo sai lệch/hư hỏng, từ chối nhận giao khách; không tự nhập/xuất/hoàn kho. Hàng tiếp tục do Admin kho giữ. Admin thu hồi bằng phiếu nhập bù; sai lệch đưa vào tạm giữ, phải có giải trình khi kiểm định lại. Thu hồi thiếu toàn bộ ghi nhận sự cố 0 kiện, không giả lập nhận/trả thành công.
- Trách nhiệm giữ hàng suy ra từ tồn, hành trình, lệnh chuyển và chứng từ hiện có; không thêm bảng custody. Timeline Customer chỉ ghi Shipper đã nhận sau khi nhận thực tế, không coi phân công/phiếu xuất là bàn giao xong.
- Giao diện Admin: chờ tiếp nhận, kiểm định, chờ xác nhận phí, tạm giữ, tồn kho, chờ bàn giao và lịch sử nhập/xuất/hoàn; Customer có trang phí; Shipper có phân loại và lưu ý. Đã xem ảnh desktop 1440px và form mobile 390px.

## Schema và migration

Migration mới: `20261207075150_AddWarehouseInspectionAndFeeApproval`. File SQL preview đi kèm chỉ để rà soát; chưa dùng cho production. Không sửa migration giai đoạn 1 hay trước đó.

| Bảng | Thay đổi |
|---|---|
| `DonHang` | Thêm nullable `KhoiLuongKhaiBao`, `KhoiLuongThucTe`, `KhoiLuongTinhCuoc`, `PhiTamTinh`, `PhiChinhThuc`, `CanCuTinhPhi`, `TrangThaiXacNhanPhi`, `ThoiGianXacNhanPhi`, `MaPhanLoaiHang`, `LuuYXuLy`; thêm `PhienBanPhi`; FK phân loại tới `NhomHang` |
| `KiemDinhHang` (mới) | Lịch sử kiểm định theo đơn/phiên bản: Admin/kho, kiện, cân, phân loại, bao bì, tình trạng, ghi chú/lưu ý, kết quả, kho có thực giữ, phí và căn cứ snapshot; FK đơn/nhân viên/kho, unique đơn+phiên bản |
| `HanhTrinhDonHang` | Lý do, số kiện kiểm đếm và thời điểm Shipper từ chối nhận |
| `XuatKho` | Ghi chú biên nhận; mở rộng CHECK để cho phép phiếu trả tại kho không gắn nhiệm vụ; phiếu vận chuyển tiếp tục gắn hành trình hoặc lệnh chuyển |
| `TonKho` | Unique tồn đang giữ mở rộng cho `Trong kho` và `Tạm giữ`, không cho một đơn xuất hiện ở hai kho đang giữ |
| `NhatKyHeThong` | Thêm FK tài khoản `UserId`; `MaNhanVien` nullable để lưu quyết định Customer bằng đúng người thao tác, không tạo nhân viên giả |
| `NhomHang` | Bổ sung 7 mã `XL_*` nếu chưa có, không ghi đè danh mục cũ |

Bảng kiểm định mới cần thiết để giữ nhiều lần kiểm tra/kết quả từ chối khi chưa nhập hàng; không dùng phiếu nhập giả làm lịch sử kiểm định. Không backfill phí hay thời gian nhận/kiểm định giả cho dữ liệu cũ. Down chủ động từ chối vì sẽ làm mất lịch sử mới; rollback triển khai bằng backup đã xác minh hoặc migration tiến được duyệt.

## Transaction và bảo vệ tính nhất quán

Kiểm định, quyết định phí và trả tại kho chạy Serializable, khóa dòng đơn bằng UPDLOCK/HOLDLOCK; giữ rowversion hiện có và phiên bản phí. Khóa/index duy nhất ngăn hai kiểm định cùng phiên bản và hai tồn đang giữ. Xuất, nhận, từ chối và thu hồi giữ cơ chế transaction giai đoạn 1. Gửi lại thao tác đã hoàn tất không tạo thêm chứng từ/audit; báo giá cũ hoặc quyết định mâu thuẫn bị từ chối. Khách quyết định phí phải sở hữu đơn; Admin/Shipper đều không được quyết định thay Customer.

Snapshot phí dùng Unicode trực tiếp trong JSON để địa chỉ tiếng Việt dài vẫn vừa cột 2000 ký tự; nội dung khi hiển thị được Razor encode. Truy vấn trang kho giới hạn 200 đơn và dùng split query tránh nhân bản tích Descartes giữa các collection; tra mã để xem đơn cũ. Không đổi policy tiền hoặc công thức quy đổi thể tích chưa được duyệt.

## Kiểm thử

Kết quả cuối trên mã hoàn tất: **179/179 test .NET qua, 0 lỗi, 0 bỏ qua; 3/3 script JavaScript qua**. E2E giai đoạn 1 chạy lại trên giai đoạn 2 và E2E nghiệp vụ kho đều qua trên Chrome; không pageerror, form 390px không tràn ngang. Đã kiểm tra form ghi chú tùy chọn để trống, timeline chưa nhận hàng và người quyết định phí trong trang audit. `git diff --check` qua; EF xác nhận model khớp migration.

| Nhóm | Nội dung đã kiểm tra |
|---|---|
| Hồi quy | Toàn bộ test .NET giai đoạn 1, ba script JavaScript hiện có, URL/POST trái quyền |
| Migration | Chuỗi migration trên bản sao local; fixture lịch sử giữ nguyên phí 12345, các phí mới null, không tự backfill; bổ sung đủ 7 phân loại |
| Phí | Các ngưỡng nhỏ, 2/3/100/101kg; nội/cận/liên miền; tăng/giảm; bảo toàn phí lịch sử khi kiểm định lại; chống tiền client gửi; chống làm tròn cân sai sau tính phí; snapshot địa chỉ Unicode dài |
| Phân quyền và phiên bản | Admin mới được kiểm định/trả, Shipper không thao tác kho/không xác nhận phí; Customer sở hữu đúng đơn, từ chối revision cũ, không đảo quyết định đã chốt |
| Ngoại lệ | Hàng cấm/dễ vỡ; thiếu lưu ý; tạm giữ và giải phóng phải giải trình; từ chối không giữ không tạo nhập/tồn; khách từ chối phí; người gửi nhận tại kho đủ kiện; Shipper từ chối, thu hồi thiếu kiện có chứng từ bù |
| SQL đồng thời/lặp | Hai kiểm định, hai quyết định ngược nhau và hai xác nhận trả đồng thời; xác nhận lặp không tạo thêm phiếu; chỉ một kết quả quyết định phí thắng |
| Rollback | Cưỡng bức lỗi CHECK tại SQL Server lúc ghi kiểm định; kiểm định/nhập/tồn/audit/phiên bản không được ghi dở |
| Chrome E2E | Đăng nhập thật, form kiểm định, xác nhận/từ chối phí, chặn phân công trước xác nhận, tạm giữ/từ chối tại quầy, Shipper từ chối/thu hồi, trả tại kho, phí giảm và hiển thị phân loại qua liên kho; không pageerror |

Ảnh và kết quả: [giai đoạn 1](phase1-ui/result.json), [giai đoạn 2](phase2-ui/result.json). Bộ trình duyệt dùng Chrome local và playwright-core cài trong temp vì trình duyệt tích hợp lỗi môi trường; không thêm dependency ứng dụng. Database test được giữ lại để kiểm tra, không xóa.

## Giới hạn và phần chưa kiểm thử

- Chưa thử production hoặc bản sao production, tải lớn, trình đọc màn hình và thiết bị di động thật. Mobile là viewport Chrome mô phỏng; chưa chạy Firefox/Safari.
- Nguồn local có tài khoản thật nhưng chưa có lịch sử đơn; kiểm thử dữ liệu nghiệp vụ không rỗng dùng fixture dựng riêng và E2E trên bản sao. Cần sao lưu/restore thử và kiểm kê bản sao dữ liệu triển khai thực trước phát hành.
- Thông báo phí hiện là thông báo trong tài khoản. Trả tại kho lưu nội dung người nhận/biên nhận dạng ghi chú, chưa có upload chứng từ cho nghiệp vụ này.
- Thiếu toàn bộ hàng giữ trạng thái sự cố; không tự đóng bằng giao thành công/trả giả, chưa có quyết toán bồi thường.
- Không triển khai COD mới, chốt ca nâng cao, nhiệm vụ giao hoàn người gửi, phí hoàn hoặc Smart Dispatch. Cấu hình production local giữ nguyên theo yêu cầu khôi phục mật khẩu; không đưa vào Git.

Không còn lỗi chặn đã biết trong các luồng đã kiểm thử; các giới hạn trên không được coi là đã nghiệm thu tải/thực địa/production.

Kiểm kê SQL sau E2E cuối: **0** đơn có nhiều tồn đang giữ, **0** hành trình giao thành công thiếu xác nhận nhận kiện khớp phiếu xuất; có audit quyết định Customer; DBCC CHECKCONSTRAINTS không báo vi phạm. Migration cuối của database nguồn vẫn là `20261116052700_RemoveNhanVienPlaintextPassword`, xác nhận chỉ bản sao được nâng schema. Manifest không thiếu file baseline; cả hai file migration giai đoạn 1 giữ nguyên SHA-256, không có migration lịch sử tracked bị sửa.

## Danh sách file thay đổi

Danh sách cuối báo cáo so sánh với snapshot trước lượt nghiệm thu, bao gồm phần A và B; không nhận các sửa đổi có sẵn của giai đoạn 1 là thay đổi mới.

### File sửa hoặc thêm trong lượt nghiệm thu và giai đoạn 2

- `Controllers/AdminController.cs`
- `Controllers/CustomerController.cs`
- `Controllers/ShipperController.cs`
- `Controllers/WarehouseController.cs`
- `Data/ApplicationDbContext.cs`
- `Data/Migrations/20261207075150_AddWarehouseInspectionAndFeeApproval.Designer.cs`
- `Data/Migrations/20261207075150_AddWarehouseInspectionAndFeeApproval.cs`
- `Data/Migrations/ApplicationDbContextModelSnapshot.cs`
- `Models/Entities.cs`
- `Models/GoodsInspection.cs`
- `Models/InspectionInput.cs`
- `Program.cs`
- `README.md`
- `Services/DeliveryHandoverService.cs`
- `Services/OrderCustody.cs`
- `Services/OrderStateMachine.cs`
- `Services/OrderTracking.cs`
- `Services/ShippingFeeService.cs`
- `Services/WarehouseInspectionService.cs`
- `Services/WarehouseRules.cs`
- `Views/Admin/AuditLogs.cshtml`
- `Views/Admin/WarehouseTransfers.cshtml`
- `Views/Customer/Fees.cshtml`
- `Views/Customer/Index.cshtml`
- `Views/Customer/Orders.cshtml`
- `Views/Customer/Track.cshtml`
- `Views/InterWarehouse/Index.cshtml`
- `Views/Shared/_Layout.cshtml`
- `Views/Shared/_WarehouseOrderInfo.cshtml`
- `Views/Shipper/MyDeliveries.cshtml`
- `Views/Warehouse/DeliveryHandover.cshtml`
- `Views/Warehouse/History.cshtml`
- `Views/Warehouse/Operations.cshtml`
- `Views/Warehouse/ReceiveOrder.cshtml`
- `Views/Warehouse/Transfers.cshtml`
- `docs/TOBE.md`
- `docs/verification/phase1-acceptance.md`
- `docs/verification/phase1-ui/admin-handover.png`
- `docs/verification/phase1-ui/customer.png`
- `docs/verification/phase1-ui/result.json`
- `docs/verification/phase1-ui/shipper.png`
- `docs/verification/phase2-migration.preview.sql`
- `docs/verification/phase2-report.md`
- `docs/verification/phase2-ui/customer-fee.png`
- `docs/verification/phase2-ui/customer-returned.png`
- `docs/verification/phase2-ui/history.png`
- `docs/verification/phase2-ui/inspection-desktop.png`
- `docs/verification/phase2-ui/inspection-mobile.png`
- `docs/verification/phase2-ui/result.json`
- `docs/verification/phase2-ui/shipper-handling.png`
- `tests/SDMS.Tests/OrderTrackingTests.cs`
- `tests/SDMS.Tests/Phase1CopyAcceptanceTests.cs`
- `tests/SDMS.Tests/Phase1SqlServerTests.cs`
- `tests/SDMS.Tests/RoleHttpAccessTests.cs`
- `tests/SDMS.Tests/WarehousePhase2Tests.cs`
- `tests/phase1-browser-acceptance.cjs`
- `tests/phase2-browser-acceptance.cjs`
- `wwwroot/css/site.css`
