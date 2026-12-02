# GiaoNhanHangThongMinh

Smart Delivery Management System (SDMS) is an ASP.NET Core MVC web application designed to optimize and manage delivery operations.

## Tạo Admin đầu tiên trên máy local

Sau khi database đã được tạo bằng EF Core migrations, chạy lệnh sau trong terminal tương tác:

```powershell
dotnet run -- --bootstrap-admin
```

Lệnh sẽ yêu cầu mã nhân viên, họ tên, số điện thoại, email và mật khẩu. Mật khẩu
được nhập ẩn, không truyền qua command line và không lưu trong file cấu hình.

Bootstrap chỉ được phép khi hệ thống chưa có Admin. Sau khi tạo thành công, các lần
chạy tiếp theo sẽ bị từ chối. Có thể đăng nhập bằng mã nhân viên, số điện thoại hoặc email.

Xem trợ giúp mà không tạo tài khoản:

```powershell
dotnet run -- --bootstrap-admin-help
```
