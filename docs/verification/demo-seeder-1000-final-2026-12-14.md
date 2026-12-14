# Chốt Demo Data Seeder 1.000 đơn

Ngày 14/12/2026. Đã dừng tối ưu SqlBulkCopy và khôi phục `Services/DemoDataSeeder.cs` từ bản PASS lưu trước đợt tối ưu. Đối chiếu toàn file: chỉ đổi hai giá trị mặc định số đơn từ 1.500 thành 1.000. Không còn SqlBulkCopy, OPENJSON insert, instrumentation tối ưu hay thuật toán ghi mới trong Seeder. Cơ chế EF, transaction, marker/chống trùng, rollback và guard của bản PASS được giữ nguyên.

Không sửa schema/migration, không mất các thay đổi source khác, không kết nối Production, không audit/nghiên cứu Hook, không commit/push.

## Cấu hình chốt

- **1.000 đơn trong 12 tháng, 63 kho, 10 Shipper, 20 Customer**, giữ Admin hiện hữu.
- Seed `20261213`; ngày chốt `2026-12-13 16:00` theo giờ nghiệp vụ hiện tại.
- Bộ sinh kịch bản giữ nguyên: kiểm định/phí, nhập/xuất/chuyển kho/sai lệch, ca/bàn giao, giao thất bại/giao lại/hoàn hàng và toàn bộ luồng COD đã nghiệm thu; giữ kịch bản kho trống/bình thường/gần đầy/đầy/nguy cơ quá tải, mùa vụ và spike nhu cầu phục vụ AI. Không triển khai AI.
- 1.000 kiểm định; 1.101 phiếu nhập; 928 phiếu xuất; 918 hành trình; 12 chuyển kho; 11 sai lệch; 95 bàn giao; 779 tài khoản COD, 714 chứng từ, 2.344 phân bổ.
- Digest nghiệp vụ khớp bản 1.000 đơn đã PASS trước tối ưu: `66F288A20B76D5C148552A0985C9771EFEF685E3F8A7F6DA58F4035D4CA1AAD3`.

## Dung lượng local thực đo

SQL Server local `.\SQLEXPRESS`, database riêng đủ **26 migration**, recovery SIMPLE, file growth 1 MiB và **MAXSIZE 30 MiB cho từng file Data/Log**. Không shrink. MiB = 1.048.576 bytes.

| Mốc đo | Data Used | Data Allocated | Log Used | Log Allocated |
|---|---:|---:|---:|---:|
| Trước commit Seeder | 17,625 | 18 | 22,166 | 23 |
| Sau commit và kiểm tra hai đăng nhập | 17,875 | 18 | 15,690 | 23 |

**PASS: Data và Log đều không vượt 30 MiB riêng biệt.** Data Used cũng dưới 20 MiB. Log Used có thể giảm sau commit/checkpoint; file Log allocated vẫn là 23 MiB. Đây là cấu hình giảm xuống 1.000 đơn theo quyết định chốt, không phải kết quả tối ưu SqlBulkCopy. Số đo trên Somee có thể khác theo file đã cấp phát, log đang dùng và thiết lập nhà cung cấp; chưa chạy Production.

## Hai tài khoản demo

| Tài khoản | Mật khẩu | Role | Kết quả local |
|---|---|---|---|
| `demo.shipper01@sdms.example` | `Demo123@` | Shipper | PASS đăng nhập, phát cookie, xác thực cookie và role |
| `demo.customer01@sdms.example` | `Demo123@` | Customer | PASS đăng nhập, phát cookie, xác thực cookie và role |

Đã gọi `LoginModel.OnPostAsync` hiện hữu qua Identity thật với EF SQL Server và xác thực lại cookie bằng `AccountSessionValidation`. Không giả lập kết quả đăng nhập bằng cách chỉ kiểm tra password hash. Không thực hiện browser E2E. Seeder giữ cơ chế mật khẩu chung qua `SDMS_DEMO_PASSWORD`; lệnh dưới đặt `Demo123@` cho 30 tài khoản giả lập, không đổi Admin.

## Kiểm thử và cleanup

- Chỉ kiểm thử cấu hình **1.000 đơn** ở Release: **2/2 test PASS, 0 skipped**, gồm options/địa chỉ và tích hợp Seeder + hai đăng nhập.
- Bảo toàn Admin, rollback lỗi tài khoản thứ sáu, chống trùng, xung đột seed, digest, đầy đủ kịch bản, nhập–xuất–tồn/sức chứa, COD conservation, `DBCC CHECKCONSTRAINTS`, chấp thuận phí và trả hàng tại quầy: PASS.
- Database của các lượt thử được drop trong `finally`. Kiểm tra catalog cuối cùng: **RemainingDemoTestDatabases = 0**.
- Chứng cứ: `obj/DemoSeeder1000/TestResults/demo-seeder-1000-final.trx` và `demo-seeder-1000-final-2026-12-14.json` cùng thư mục báo cáo này.
- Không chạy lại regression toàn project, JavaScript, Docker, browser E2E hoặc migration Production.

## Lệnh chạy thủ công trên Production

Chạy từ thư mục publish có `SDMS.dll`. Cấp `ConnectionStrings__DefaultConnection` bằng secret runtime hiện hữu và thay đúng tên database; không chép connection string/mật khẩu Admin thật vào source.

```powershell
$env:SDMS_DEMO_PASSWORD = 'Demo123@'
try {
    dotnet SDMS.dll --seed-demo --database '<EXACT_DATABASE_NAME>' --orders 1000 --seed 20261213 --as-of 2026-12-13
    if ($LASTEXITCODE -ne 0) { throw 'Seeder failed; inspect the error before retrying.' }
}
finally {
    Remove-Item Env:SDMS_DEMO_PASSWORD -ErrorAction SilentlyContinue
}
```

Chưa chạy lệnh trên Production. Seeder chỉ dùng database đã đủ migration/ba role/Admin hợp lệ và nghiệp vụ rỗng; không tự migrate hoặc reset dữ liệu cũ. `Demo123@` là mật khẩu demo công khai, không dùng cho Admin hoặc tài khoản thật.
