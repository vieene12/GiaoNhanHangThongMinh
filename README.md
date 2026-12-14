# GiaoNhanHangThongMinh

Smart Delivery Management System (SDMS) is an ASP.NET Core MVC web application designed to optimize and manage delivery operations.

Phase 1 now uses Admin, Customer and Shipper. Admin confirms warehouse export;
the assigned Shipper separately confirms the actual package count. See
[approved TO-BE and migration instructions](docs/TOBE.md).

Phase 1 acceptance is recorded in [phase1-acceptance](docs/verification/phase1-acceptance.md).
Phase 2 adds warehouse inspection, handling classification, official fees and
customer fee approval. Admin opens `/Warehouse/Operations`; Customer opens
`/Customer/Fees`. See [phase2 report](docs/verification/phase2-report.md).

Production must supply `ConnectionStrings__DefaultConnection` through deployment
configuration. `appsettings.Production.example.json` contains no credentials.
The historical HTTP scratch scripts require `SDMS_TEST_PASSWORD` for their test accounts.
Rotate any previously exposed hosting password outside this repository.

Docker deployment on Render, runtime environment variables and remaining security
requirements are documented in [Render deployment](docs/render-deploy.md).
See the [final security and deployment checks](docs/verification/render-security-final-2026-12-12.md)
for the latest results and credential-history scope.

Run `dotnet test tests/SDMS.Tests/SDMS.Tests.csproj` and
`node --test tests/*.test.cjs`. SQL integration tests require
`SDMS_SQL_TEST_SERVER` set to a local SQL Server instance (for example
`.\SQLEXPRESS`); each run creates and retains a dedicated `SDMS_Phase1_Test_*`
database. Without this variable, the SQL integration test is explicitly skipped.
Do not point tests at production. Apply the new migration to a verified database
copy before scheduling deployment; no existing database was migrated in this change.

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

## Runtime bảo mật tối thiểu

SDMS yêu cầu .NET Runtime và ASP.NET Core Runtime **10.0.16** trở lên trong nhánh .NET 10.
`RuntimeFrameworkVersion` ngăn chạy bằng runtime cũ thiếu bản vá Identity.
Sau khi cập nhật runtime, dừng phiên debug cũ rồi chạy lại; với IIS, máy hosting cần
Hosting Bundle tương ứng trước khi triển khai. Xem [báo cáo vá Identity](docs/verification/fix-identity-security-2026-12-11.md).
