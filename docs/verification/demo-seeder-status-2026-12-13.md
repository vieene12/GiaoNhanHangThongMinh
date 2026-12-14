# SDMS One-time Demo Data Seeder — nghiệm thu

> Quyết định mới ngày 14/12/2026: **chốt 1.000 đơn**, dừng tối ưu SqlBulkCopy, giữ cơ chế EF đã PASS. Dùng `demo-seeder-1000-final-2026-12-14.md` và JSON cùng tên làm báo cáo hiện hành. Nội dung dưới đây giữ nguyên làm bằng chứng lịch sử.

Mốc dữ liệu: **13/12/2026 16:00**. Nghiệm thu local hoàn tất ngày **14/12/2026**. Seed `20261213`, cấu hình mặc định 1.500 đơn. Không kết nối Production, không audit lại project, không chạy migration Production, không thay đổi schema nghiệp vụ, không commit/push. Giữ các thay đổi chưa commit có trước tác vụ.

## File trong phạm vi tác vụ

| File | Thay đổi |
|---|---|
| `Program.cs` | Nhánh CLI `--seed-demo`, thoát trước startup/bootstrap Admin; không tự chạy |
| `SDMS.csproj` | Nhúng snapshot địa giới; giữ nguyên các chỉnh sửa có trước |
| `Services/DemoDataSeeder.cs` | CLI options, transaction/lock/marker, sinh dữ liệu và kiểm tra invariant |
| `Data/Demo/addresses.json` | 63 cặp tỉnh/huyện/xã từ đúng API địa chỉ của ứng dụng, UTF-8, chạy offline |
| `wwwroot/images/demo-proof.png` | Chứng từ mẫu dùng chung, ghi rõ giả lập |
| `tests/SDMS.Tests/DemoDataSeederTests.cs` | Test local riêng, đo dung lượng, rollback/bảo toàn/chống trùng/tái lập và cleanup |
| `docs/demo-data-seeder.md` | Lệnh chạy, điều kiện, ma trận kịch bản, cách kiểm thử và giới hạn |
| `docs/verification/demo-seeder-measurements-2026-12-13.json` | Số lượng, dung lượng, footprint theo bảng, phân bố tháng/kho, digest và cleanup |
| `docs/verification/demo-seeder-status-2026-12-13.md` | Báo cáo này |

Không sửa migration, model/schema, service nghiệp vụ hiện hữu, cấu hình kết nối hoặc Seeder cũ.

## Bộ 1.500 đơn

| Dữ liệu | Số lượng |
|---|---:|
| Admin | Giữ nguyên Admin fixture hiện hữu, toàn bộ Identity/membership được fingerprint trước/sau |
| Shipper / Customer / kho / tuyến | 10 / 20 / 63 / 63 |
| Đơn / tháng | 1.500 / 12 |
| Kiểm định | 1.500, gồm kiểm định lại |
| Phiếu nhập / xuất / dòng tồn | 1.655 / 1.482 / 1.507 |
| Hành trình / đợt / ca được phân công | 1.472 / 1.472 / 892 |
| Lệnh chuyển kho / sai lệch liên kho | 12 / 11 |
| Biên bản bàn giao nhiệm vụ | 149 |
| Tài khoản COD / chứng từ / phân bổ | 1.257 / 986 / 3.785 |

Đơn theo tháng 01→12/2026: **104, 91, 65, 78, 91, 78, 104, 92, 135, 109, 160, 393**. Phân bố tập trung các hub, không chia đều 63 kho. Có đỉnh cuối kỳ và spike đầu tháng cuối kỳ.

| Kho minh họa | Kiện đang giữ / sức chứa | Tình huống |
|---|---:|---|
| `DMOK63` Cà Mau | 0 / 100 | Trống |
| `DMOK20` Hải Phòng | 12 / 24 | Bình thường |
| `DMOK50` TP.HCM | 36 / 40 | Gần đầy |
| `DMOK01` Hà Nội | 39 / 39 | Đầy |
| `DMOK32` Đà Nẵng | 37 / 38 | Chỉ còn một chỗ, có hàng liên kho đang đến và nhu cầu tăng |

Tồn không vượt sức chứa; tình huống nguy cơ quá tải dùng tồn gần đầy + nhu cầu/inbound, không tạo trạng thái hoặc tồn trái quy tắc. Chưa triển khai AI.

Bao phủ kiểm định đạt/tạm giữ/từ chối/kiểm định lại, đủ bảy phân loại; tăng/giảm phí, chờ duyệt/chấp thuận/từ chối; nhập/xuất và chuyển kho; sai lệch ba giai đoạn, chờ/đã xử lý và thiếu toàn bộ; check-in/check-out/chốt/gia hạn ca; từ chối nhận và thu hồi; bàn giao kho/giữa Shipper, nhận đủ/theo biên bản/chờ nhận; giao thành công/thất bại, hoàn nhập, giao lại, ba lần thất bại, chờ/đang/đã hoàn người gửi và hoàn thất bại; COD thu/kê khai chờ nhận/hủy/nộp đủ/một phần, điều chỉnh thu/nhận, xác minh lịch sử, đối soát, phương án tiền giữ và chi trả Customer chưa/một phần/đủ. Ma trận chi tiết trong tài liệu chạy.

## Dung lượng thực tế

SQL Server 2025 Express local `.\SQLEXPRESS`, database mới đủ 26 migration, SIMPLE, tăng file 1 MiB. Không shrink. **MiB = 1.048.576 bytes**. Data used gồm không gian thực dùng của toàn database, không chỉ payload các bảng demo. Không đổi cấu hình Production.

| Đơn | Data dùng sau commit | Data cấp phát | Log dùng trước commit | Log dùng sau commit | Log cấp phát |
|---:|---:|---:|---:|---:|---:|
| 500 | 13,938 | 14 | 10,552 | 7,469 | 11 |
| 1.000 | 17,625 | 18 | 24,109 | 17,341 | 25 |
| 1.500 | 22,063 | 23 | 35,787 | 25,554 | 36 |
| 2.000 | 25,188 | 26 | 44,368 | 30,693 | 45 |

Các số trước commit được lưu trong `SeedResult` của JSON; `Size` là sau commit, trước các thao tác kiểm chứng làm thay đổi dữ liệu. Log used thay đổi theo checkpoint/truncation; Log allocated là kích thước file thực tế sau transaction. Database 500 đơn độc lập thứ hai có Data used/cấp phát giống nhau và digest nghiệp vụ giống nhau; Log used có dao động nhỏ theo hoạt động SQL Server.

**Data đạt dưới 30 MiB ở cả bốn mốc. Mục tiêu ưu tiên dưới 20 MiB chỉ đạt ở 500 và 1.000, chưa đạt ở 1.500 và 2.000.** Không xóa lịch sử, bỏ chứng từ hoặc thay đổi schema để che hạn chế này. Đã giảm lặp bằng mã ngắn, căn cứ phí gọn và chứng từ COD gom hợp lệ.

**Không kết luận rằng 1.500 đơn chắc chắn chạy được trên quota tổng 30 MiB.** Nếu Somee tính tổng Data + Log, hoặc giới hạn Log dưới khoảng 36 MiB, bộ 1.500 hiện chưa đủ điều kiện. Nếu 30 MiB chỉ áp dụng Data, bộ 1.500 có Data cấp phát 23 MiB trên local, nhưng phải tính thiết lập và khoảng trống thực của nhà cung cấp trước khi operator chạy. Seeder bảo vệ Data 30 MiB và rollback khi lỗi; rollback không thu nhỏ file đã tăng. Không tự đổi recovery, file size, index hoặc schema trên Production.

## Kết quả kiểm chứng

- Release build: **PASS, 0 warning, 0 error**.
- Test liên quan Seeder: **2/2 PASS, 0 skipped** ở Release; bao gồm một test tích hợp chạy năm database: 500, 1.000, 1.500, 2.000, và 500 lần hai để kiểm chứng tái lập. Không chạy lại toàn bộ 219 test cũ.
- Kiểm tra Admin/role/membership, lỗi giữa chừng ở tài khoản thứ sáu và rollback, sai tên database, lặp cùng tham số, xung đột seed, mã địa giới, khối lượng khai báo, quyền tuyến/ca, số đơn và khối lượng đợt, thời gian, một nơi giữ hàng, cân bằng nhập–xuất–tồn từng đơn/kho, sức chứa, COD conservation và các trạng thái trong ma trận: **PASS**.
- `DBCC CHECKCONSTRAINTS` cho từng snapshot: **PASS**, không có dòng lỗi.
- Chấp thuận phí và trả hàng tại quầy qua service nghiệp vụ hiện có sau seed; từ chối số kiện trả sai rồi chấp nhận số đúng: **PASS**.
- CLI smoke: sai tên database và trộn cờ bootstrap Admin đều exit 1 trước truy cập database: **2/2 PASS**.
- Cleanup: drop các database tạm trong `finally`; kiểm tra catalog local cuối cùng **RemainingDemoTestDatabases = 0**. Database của lượt hiệu năng bị dừng cũng đã được dọn đúng tên. Không drop database có sẵn.
- Không chạy lại JavaScript/E2E/Docker; không kiểm chứng trên Somee Production.

Chứng cứ: `obj/DemoSeeder/TestResults/demo-seeder.trx` và JSON đi kèm. Mật khẩu Admin thật, password hash/stamp thật và connection string Production không được đọc/ghi vào báo cáo.

## Lệnh operator chạy thủ công

Đặt `ConnectionStrings__DefaultConnection` qua secret runtime và `SDMS_DEMO_PASSWORD` qua nhập mật khẩu bảo mật như hướng dẫn. Chạy từ thư mục publish:

```powershell
dotnet SDMS.dll --seed-demo --database '<EXACT_DATABASE_NAME>' --orders 1500 --seed 20261213 --as-of 2026-12-13
```

Chưa chạy lệnh này trên Production. Nếu cần ưu tiên Data dưới 20 MiB, chọn **1.000** đơn ngay từ lần chạy đầu sau khi kiểm tra quota Log. Không đổi số đơn trên một database đã có marker để yêu cầu ghi đè; Seeder sẽ từ chối.
