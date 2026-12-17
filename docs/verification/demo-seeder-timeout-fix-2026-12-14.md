# Demo Seeder – xử lý SQL Timeout (-2), ngày 14/12/2026

Chỉ kiểm thử trên local `.\SQLEXPRESS` (database tạm, MAXSIZE 30 MiB mỗi file Data/Log, recovery SIMPLE). **Chưa chạy trên Somee/Production**, nên chưa thể khẳng định lỗi Somee đã hết.

## Thay đổi
- `ValidateAsync`: projection tối thiểu, `AsNoTracking`, `TagWith`, keyset pagination 200 bản ghi (orders/batches/COD accounts), stock/receipts/exports/journeys/COD entries đọc một lần rồi dùng lookup trong bộ nhớ. Mọi lệnh dùng CommandTimeout mặc định 30 s.
- Ghi thời gian từng giai đoạn (`[DemoSeeder] BEGIN/END … elapsed_ms`) và `FAILED … sql_error`.
- Transaction đã bị SQL Server kết thúc: nếu `RollbackAsync` lỗi, Seeder xoá pool/đóng kết nối hỏng, mở kết nối mới kiểm tra marker và dữ liệu `DMO%`/tài khoản demo. Bằng 0 thì báo `ROLLBACK confirmed by server state` và ném lỗi gốc; nếu không kiểm tra được/còn dữ liệu thì ném `AggregateException` "rollback could not be confirmed".

## Kết quả (Release, 1/1 test PASS, 44 s)
- Timeout -2 (`SET XACT_ABORT ON` + WAITFOR, timeout 1 s) tại `validate.orders page=1` sau khi đã ghi 1.000 đơn: rollback thường thành công, không còn dữ liệu, Admin không đổi.
- KILL session 52 tại cùng điểm: `RollbackAsync` lỗi (`InvalidOperationException`), kiểm tra trên server `demo_rows=0`, xác nhận rollback; không còn dữ liệu, Admin không đổi.
- Lần chạy thật: 1.000 đơn, 63 kho, 10 Shipper, 20 Customer; digest `66F288A2…AAD3` khớp bản PASS trước; hai login demo `Demo123@` PASS (cookie + role); chạy lại/xung đột seed, business rules, `DBCC CHECKCONSTRAINTS`: PASS. Còn 0 database test.

| Giai đoạn | ms |
|---|---:|
| accounts.create-30 | 1.785 |
| snapshot.build | 1.506 |
| snapshot.save-ef-batches | 4.500 |
| source-pointers | 129 |
| validate (tổng) | ≈440 (truy vấn chậm nhất 65 ms) |
| size.check / marker / commit | 22 / 3 / 15 |

| Dung lượng (MiB) | Data Used | Data Alloc | Log Used | Log Alloc |
|---|---:|---:|---:|---:|
| Trước commit | 19,250 | 20 | 22,135 | 25 |
| Sau commit | 19,438 | 20 | 16,604 | 25 |

Chứng cứ: `obj/DemoSeederTimeout/read-batch-200-terminated-tx.json`, `obj/DemoSeederTimeout/TestResults/demo-seeder-batch200-terminated.trx`. Publish: `publish-seeder/SDMS.dll` (SHA256 `C195830C…43C1`).
