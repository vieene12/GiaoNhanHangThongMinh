# Báo cáo Final Release Verification – SDMS AI Admin Modules 1–4 (15/12/2026)

- **Phạm vi**: Kiểm định tích hợp cuối cùng cho Module 1 (Dự báo nhu cầu đơn), Module 2 (Dự báo quá tải 7/30 ngày & Điều chuyển kho), Module 3 (AI phân tích hiệu suất 63 kho & Shipper) và Module 4 (AI Operations Assistant chỉ đọc).
- **Môi trường**: Local `.\SQLEXPRESS`, database UAT `SDMS_DemoSeed_LocalTest` (1.000 đơn, 63 kho, 10 Shipper, 20 Customer, 26 migrations), bản build **Release** (`bin/Release/net10.0/SDMS.dll`).
- **Cam kết tuân thủ**: Không kết nối Production/Somee, không chạy lại Seeder, không reset database, chưa commit/push, không sửa code ứng dụng trong đợt verification cuối.

---

## 1. Kết quả Build Release & Regression Tests

| Hạng mục | Kết quả | Chi tiết |
|---|---|---|
| `dotnet build SDMS.csproj -c Release --no-restore` | **PASS** | **0 Warning, 0 Error** (23.1 s) |
| `DemandForecastTests` (M1 & M2) | **PASS** | 6/6 test |
| `WarehouseTransferWorkflowTests` (Nghiệp vụ chuyển kho) | **PASS** | 24/24 test |
| `OperationsAnalyticsTests` (M3 & đối chiếu M1–M3) | **PASS** | 3/3 test |
| `OperationsAssistantTests` (M4 – đủ 8 intent, RBAC, read-only) | **PASS** | 17/17 test |
| **Tổng cộng Regression Suite (Release)** | **50/50 PASS** | 36.0 s (`SDMS_SQL_TEST_SERVER=.\SQLEXPRESS`) |

---

## 2. Xác nhận hoạt động thực tế Module 1–4 trên `SDMS_DemoSeed_LocalTest`

Kiểm thử trực tiếp trên server Release (`http://127.0.0.1:5195`, đã dừng sạch sau khi kiểm thử):

- **HTTP Status**:
  - `GET /DemandForecast` (M1 + M2): `200 OK`
  - `GET /OperationsAnalytics` (M3): `200 OK`
  - `GET /OperationsAssistant` & `POST /OperationsAssistant/Ask` (M4): `200 OK`
  - Server `stderr`: `0 bytes` (không có ngoại lệ).
- **Tính nhất quán dữ liệu liên module (`DMOK01`)**:
  - Module 2 (`/DemandForecast`): `39/39` kiện
  - Module 3 (`/OperationsAnalytics`): `39/39` kiện
  - Module 4 (`POST /OperationsAssistant/Ask` → `"Tình trạng kho DMOK01"`): `39/39` kiện (`ALL_MATCH = True`).
- **RBAC (Phân quyền Admin)**:
  - `/DemandForecast`, `/OperationsAnalytics`, `/OperationsAssistant`:
    - Anonymous → `302` chuyển về `/Identity/Account/Login`
    - Shipper (`demo.shipper01@sdms.example`) → `AccessDenied`
    - Customer (`demo.customer01@sdms.example`) → `AccessDenied`
- **CSRF Protection**:
  - `POST /DemandForecast/ApproveTransfer` thiếu token → `400 Bad Request`
  - `POST /DemandForecast/RejectRecommendation` thiếu token → `400 Bad Request`
  - `POST /OperationsAssistant/Ask` thiếu token → `400 Bad Request`
- **Read-only & Toàn vẹn DB**:
  - Snapshot `DonHang|TonKho|LenhChuyenKho|NhatKyHeThong|HanhTrinhDonHang` trước và sau phiên kiểm thử: `1000|1007|13|3027|918` → `1000|1007|13|3027|918` (`UNCHANGED = True`).

---

## 3. Backup Database UAT

- **Đường dẫn backup**: `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\SDMS_DemoSeed_LocalTest_FinalUAT_20261215.bak`
- **Chế độ**: `BACKUP DATABASE [SDMS_DemoSeed_LocalTest] ... WITH COPY_ONLY, INIT, CHECKSUM` (2.321 pages trong 0.223 s).
- **Xác minh**: `RESTORE VERIFYONLY ... WITH CHECKSUM` → **The backup set on file 1 is valid.**

---

## 4. Tổng hợp danh sách file thay đổi (chưa commit)

### Nhóm AI Admin Modules 1–4 & Chuyển kho dùng chung
- **Thêm mới**:
  - `Models/DemandForecastDto.cs`, `Services/DemandForecastService.cs`, `Controllers/DemandForecastController.cs`, `Views/DemandForecast/Index.cshtml`, `Properties/DemandForecastTestVisibility.cs`
  - `Services/WarehouseTransferService.cs`
  - `Models/OperationsAnalyticsDto.cs`, `Services/OperationsAnalyticsService.cs`, `Controllers/OperationsAnalyticsController.cs`, `Views/OperationsAnalytics/Index.cshtml`
  - `Models/OperationsAssistantDto.cs`, `Services/OperationsAssistantService.cs`, `Controllers/OperationsAssistantController.cs`, `Views/OperationsAssistant/Index.cshtml`
  - `tests/SDMS.Tests/DemandForecastTests.cs`, `tests/SDMS.Tests/OperationsAnalyticsTests.cs`, `tests/SDMS.Tests/OperationsAssistantTests.cs`
  - `docs/verification/ai-modules-1-2-3-integration-report-2026-12-15.md`, `docs/verification/ai-modules-1-4-final-release-verification-2026-12-15.md`
- **Chỉnh sửa**:
  - `Program.cs` (đăng ký DI `DemandForecastService`, `OperationsAnalyticsService`, `OperationsAssistantService` + batch/timeout cho `--seed-demo`)
  - `SDMS.csproj` (gói `Microsoft.ML.TimeSeries` 6.0.0)
  - `Controllers/AdminController.cs` (gọi `WarehouseTransferService.CreateAsync` dùng chung)
  - `Views/Admin/Index.cshtml`, `Views/Shared/_Layout.cshtml` (liên kết điều hướng 3 màn hình AI Admin)

### Nhóm có sẵn trong working tree từ trước (Seeder & UI/UX)
- **Chỉnh sửa**: `Services/DemoDataSeeder.cs`, `tests/SDMS.Tests/DemoDataSeederTests.cs`, `wwwroot/css/site.css` và 14 Razor views (`Views/Admin/ShiftOperations.cshtml`, `Views/Cod/Index.cshtml`, `Views/Customer/Fees.cshtml`, `Views/Home/Privacy.cshtml`, `Views/Shared/Error.cshtml`, `Views/Shared/_WarehouseOrderInfo.cshtml`, `Views/Shipper/*`, `Views/Warehouse/*`).
- **Untracked phụ trợ**: `docs/verification/demo-seeder-timeout-fix-2026-12-14.md`, `verification/ai2-seed-local.log`, `scratch/__pycache__/`, `scratch/repos/`.

---

## 5. Các giới hạn còn tồn tại cần lưu ý
1. **Chưa kiểm thử trên Production/Somee**: Toàn bộ kiểm định mới thực hiện trên `.\SQLEXPRESS` local; chưa kiểm tra độ trễ mạng hay giới hạn CPU/RAM thực tế của hosting Somee cho ML.NET SSA.
2. **Khoảng tin cậy dự báo (Confidence Interval)**: Module 1/2 chưa tính và chưa kiểm định khoảng tin cậy thống kê (upper/lower bound); dự báo xuất kho Module 2 giả định tốc độ xuất trung bình 30 ngày gần nhất duy trì ổn định.
3. **Ngôn ngữ tự nhiên Module 4**: Bộ phân loại Intent dựa trên từ khóa chuẩn hóa tiếng Việt (có dấu/không dấu) + nhận diện mã/tên kho để đảm bảo **0% bịa số liệu**, nên câu hỏi phức tạp đa điều kiện ngoài 8 nhóm Intent sẽ yêu cầu Admin làm rõ thay vì tự suy diễn.
4. **Dọn dẹp trước khi commit/deploy**: Cần rà soát các thư mục/file tạm untracked (`scratch/__pycache__/`, `scratch/repos/`, `verification/ai2-seed-local.log`) trước khi tạo commit chính thức; tài khoản `UAT_ADMIN` và ca `UAT_PCC1` chỉ tồn tại trong database kiểm thử `SDMS_DemoSeed_LocalTest`.
