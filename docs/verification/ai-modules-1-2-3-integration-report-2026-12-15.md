# Báo cáo nghiệm thu tích hợp AI Admin (Module 1, 2 & 3) – 15/12/2026

Môi trường kiểm thử: bản build **Release** chạy local (`http://127.0.0.1:5197`, `.\SQLEXPRESS`, database `SDMS_DemoSeed_LocalTest` với 1.000 đơn, 63 kho, 10 Shipper, 20 Customer). **Không kết nối Production/Somee, không chạy lại Seeder, không commit/push.**

## 1. Tính nhất quán dữ liệu & chống tính trùng (Module 1, 2 & 3)
- **Không tính trùng đơn nhận lần đầu (`FirstReceipts`)**: Trong 180 ngày gần nhất (`2026-06-19` → `2026-12-15`), có `771` phiếu `NhapKho` nhưng chỉ `699` phiếu nhập lần đầu (loại trừ `72` phiếu nhập chuyển kho/hoàn kho), số đơn trùng = `0`. Cả Module 1 (dự báo đơn) và Module 2 (quy đổi đơn → kiện) đều dùng chung `FirstReceipts`.
- **Không tính trùng tồn kho & sức chứa giữa Module 2 và Module 3**:
  - Tổng tồn kho (`Trong kho` + `Tạm giữ`) = `180` kiện (`2` kiện tạm giữ).
  - Đối chiếu trực tiếp trên HTML đã render giữa `/DemandForecast` (Module 2) và `/OperationsAnalytics` (Module 3):
    - `DMOK01`: `39/39` = `39/39` (khớp)
    - `DMOK32`: `37/38` = `37/38` (khớp)
    - `DMOK50`: `36/40` = `36/40` (khớp)
    - `DMOK20`: `12/24` = `12/24` (khớp)
- **Không tính trùng lệnh chuyển kho & hành trình**:
  - Số đơn có > 1 `LenhChuyenKho` đang hoạt động = `0` (được bảo vệ bởi `sp_getapplock` + transaction `Serializable`).
  - Trong `OperationsAnalyticsTests`, tổng `CustomerJourneys` theo kho bằng chính xác `Summary.TotalCustomerJourneys`, và tổng `Shippers.TotalJourneys` bằng chính xác tổng hành trình giao khách + hoàn hàng trong kỳ.

## 2. Công thức dự báo, tồn kho, điều chuyển & hiệu suất
- **Module 1**: ML.NET SSA khi đủ ≥ 90 ngày lịch sử & ≥ 30 ngày phát sinh đơn; fallback trung bình trượt 7 ngày, không dự báo số âm.
- **Module 2**: `Tồn dự kiến = max(0, Tồn hiện tại + Đang chuyển đến + Nhập dự báo - Xuất dự báo)`; quy đổi đơn → kiện theo lịch sử 180 ngày (`FirstReceipts`); kiểm tra kho đích không vượt `SucChuaKho` (kể cả kiện đang chuyển đến) trong transaction; hỗ trợ Admin phê duyệt (chỉ Shipper có ca hợp lệ) và từ chối lưu `NhatKyHeThong`.
- **Module 3**: Tính chính xác tỷ lệ thành công, thất bại, giao lại (`LanGiao ≥ 2`), hoàn người gửi (`HoanNguoiGui`), so sánh kỳ trước, so sánh 2 kho, phát hiện bất thường và khuyến nghị có giải thích.

## 3. Phân quyền Admin & điều hướng
- Anonymous truy cập `/DemandForecast` và `/OperationsAnalytics` → `302` về `/Identity/Account/Login`.
- Shipper (`demo.shipper01@sdms.example`) & Customer (`demo.customer01@sdms.example`) truy cập `/DemandForecast` và `/OperationsAnalytics` → chuyển về `/Identity/Account/AccessDenied`.
- Trang tổng quan `/Admin` chứa đủ liên kết `/DemandForecast` và `/OperationsAnalytics`; sidebar đánh dấu `active` chính xác trên từng trang. Không có `NaN`/`Infinity`, `stderr = 0 bytes`.

## 4. Hiệu năng trên 63 kho & 1.000 đơn (Release)
| Endpoint | Cold (ms) | Warm (ms) | HTTP |
|---|---:|---:|---:|
| `GET /DemandForecast` (M1 + M2, 63 kho) | 744 | 160 | 200 |
| `GET /DemandForecast?warehouseId=DMOK01` | — | 195 | 200 |
| `GET /OperationsAnalytics` (M3, 30 ngày, 63 kho) | 304 | 136 | 200 |
| `GET /OperationsAnalytics?rangeDays=365&warehouseId=DMOK01&compareWarehouseId=DMOK50` | — | 132 | 200 |

Tổng số lệnh SQL EF Core qua startup + đăng nhập + 6 request đầy đủ: `101` lệnh (không có N+1 query trên 63 kho / 1.000 đơn).

## 5. Kết quả build & kiểm thử tự động (Release)
- `dotnet build SDMS.csproj -c Release`: **PASS (0 Warning, 0 Error)**.
- `dotnet test -c Release` (`DemandForecastTests`, `OperationsAnalyticsTests`, `WarehouseTransferWorkflowTests` với `SDMS_SQL_TEST_SERVER=.\SQLEXPRESS`): **33/33 PASS** (19.3 s).
- Số lỗi ứng dụng phát hiện thêm trong đợt tích hợp: **0** (không cần sửa code ứng dụng đã PASS).
