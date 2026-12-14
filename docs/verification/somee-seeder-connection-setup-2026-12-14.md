# Chuẩn bị Connection String Somee cho Demo Seeder

## Kết quả kiểm tra source

- `Program.cs` dùng `WebApplication.CreateBuilder(args)`, đọc `GetConnectionString("DefaultConnection")`. Theo cấu hình mặc định, biến môi trường `ConnectionStrings__DefaultConnection` ánh xạ sang `ConnectionStrings:DefaultConnection` và ưu tiên hơn JSON cấu hình. Chưa có kiểm tra server trong CLI.
- Nhánh `--seed-demo` nhận `--database`, `--orders`, `--seed`, `--as-of`; mật khẩu demo đọc từ `SDMS_DEMO_PASSWORD`. Seeder so tên database bằng Ordinal trước bước kiểm tra schema/kết nối. Không sửa business logic hoặc CLI trong tác vụ này.

## File tạo/sửa

- Tạo `scripts/prepare-somee-demo-seeder.ps1`: nhập ẩn, parse, kiểm tra đích, chuẩn bị environment Process và in lệnh thủ công. Không có chức năng thực thi Seeder.
- Tạo `tests/prepare-somee-demo-seeder.test.ps1`: self-check hoàn toàn offline, dùng credential giả, khôi phục environment của tiến trình test sau khi kết thúc.
- Sửa `docs/demo-data-seeder.md`: hướng dẫn nhập kín và chạy thủ công trong cùng phiên.

## Quy tắc kiểm tra

`System.Data.SqlClient.SqlConnectionStringBuilder` có sẵn trong Windows PowerShell 5.1 chỉ parse chuỗi trong bộ nhớ; không tạo/mở `SqlConnection`. Đích cho phép duy nhất:

- Server `SDMS_Production.mssql.somee.com`, so DNS không phân biệt hoa/thường, không prefix/port/host phụ.
- Database `SDMS_Production`, so chính xác Ordinal.
- SQL authentication có User ID và Password không rỗng. Không chấp nhận failover partner, attach file, user instance, context connection, network library riêng hoặc ReadOnly routing.

Chỉ sau khi tất cả kiểm tra hợp lệ mới đặt `ConnectionStrings__DefaultConnection` và `SDMS_DEMO_PASSWORD=Demo123@` ở phạm vi **Process**. Chuỗi được chuẩn hóa và đặt Persist Security Info=False; các tùy chọn kết nối khác được giữ theo chuỗi đã nhập. Output chỉ chứa đích và lệnh không có SQL credentials. Exception parser được thay bằng thông báo cố định để không lộ keyword hoặc nội dung người dùng dán nhầm. BSTR tạm được xóa và SecureString nhập ở entry point được dispose.

Script không dùng Get-Clipboard, Invoke-Expression, SQL connectivity check, backup, migration, User/Machine environment, file secret hoặc gọi dotnet. Chuỗi trong environment tiến trình vẫn là plaintext trong bộ nhớ để ứng dụng sử dụng; không tuyên bố đây là secret vault.

## Kiểm thử

**24/24 PASS trên Windows PowerShell 5.1**, không kết nối database hoặc chạy Seeder:

- Rỗng/chuỗi sai định dạng và dán nhầm toàn bộ lệnh PowerShell.
- 5 biến thể sai server, gồm host giả có suffix, prefix tcp và port.
- 4 biến thể sai database, gồm sai hoa/thường và thiếu database.
- 9 trường hợp authentication/routing/attach không cho phép hoặc thiếu User ID/Password.
- 2 chuỗi hợp lệ: keyword chuẩn và alias Server/Database/Pwd, gồm password chứa `;` và `=`. Kiểm tra giữ nguyên password khi chuẩn hóa, đúng hai biến Process và không lộ credential ra output.
- 1 ca entry point: mock Read-Host kiểm tra bắt buộc AsSecureString, mock dotnet để phát hiện tự chạy; xác nhận chỉ in lệnh và không lộ credential.

Các ca bị từ chối kiểm tra environment không đổi và error/output không chứa credential giả. Không đọc/nhập mật khẩu SQL thật. Lệnh test đã chạy:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\prepare-somee-demo-seeder.test.ps1
```

Bypass chỉ dành cho tiến trình test, do Execution Policy hiện tại chặn file `.ps1`; không thay đổi policy hệ thống. Không chạy lại .NET/E2E hoặc test database vì source ứng dụng không đổi.

## Operator chạy thủ công

Trong PowerShell tại thư mục source, gọi script trực tiếp bằng `&` để giữ environment trong cùng phiên:

```powershell
& .\scripts\prepare-somee-demo-seeder.ps1
```

Nếu policy chặn, chỉ cho phép trong phiên: `Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass`. Dán một dòng Connection String vào prompt ẩn, không dán cả khối lệnh. Nếu script báo lỗi thì dừng; không chạy Seeder.

Script hợp lệ sẽ in đường dẫn tuyệt đối tương ứng với lệnh dưới đây, để operator **chạy riêng khi đã sẵn sàng**:

```powershell
dotnet '.\publish-seeder\SDMS.dll' --seed-demo --database SDMS_Production --orders 1000 --seed 20261213 --as-of 2026-12-13
```

Không đưa Connection String vào lệnh dotnet. Sau khi xong, đóng phiên hoặc xóa hai biến Process. **Chưa mở kết nối Production, chưa chạy Seeder, chưa ghi database, không backup/migration và không commit/push.** Chưa kiểm tra credential thật, DNS, TLS hoặc khả năng đăng nhập Somee vì các bước đó cần kết nối và không thuộc phạm vi được phép.
