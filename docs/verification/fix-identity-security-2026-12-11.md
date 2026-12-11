# Sửa lỗi 2 — bản vá bảo mật Identity (11/12/2026)

## Căn cứ và phạm vi

Advisory [GHSA-47j5-f64q-w7xc / CVE-2026-136581](https://github.com/advisories/GHSA-47j5-f64q-w7xc) của Microsoft mô tả nguy cơ cạn tài nguyên trong xử lý passkey ASP.NET Core Identity. Dải .NET 10 trước 10.0.16 bị ảnh hưởng; bản vá công bố 08/12/2026 là 10.0.16. Đã kiểm lại advisory và metadata Microsoft/NuGet trước cập nhật; không giả định mọi chức năng SDMS đều khai thác được lỗ hổng.

Trước sửa: package Identity/EF Core 10.0.8, ASP.NET Core/.NET runtime đang cài 10.0.13. Cập nhật package riêng là chưa đủ vì runtime cũng thuộc dải ảnh hưởng. Giữ .NET 10, không đổi kiến trúc/công thức/phân quyền hoặc dữ liệu.

Giữ nguyên thay đổi lỗi 1 chưa commit: schema guard, test preservation và các báo cáo. Không sửa lỗi nghiệp vụ 3–6 trong lượt này; không commit/push, không truy cập production, không đổi mật khẩu hoặc migrate database nguồn.

## Đã thay đổi

- `SDMS.csproj`: nâng Identity.EntityFrameworkCore, Identity.UI, Razor.RuntimeCompilation và 3 package EF Core Design/SqlServer/Tools từ 10.0.8 lên **10.0.16**.
- Đồng bộ System.Security.Cryptography.Pkcs từ 9.0.21 lên **10.0.16** vì EF Core.SqlServer mới yêu cầu ít nhất 10.0.13; tránh NU1605 downgrade. Không suppress warning hoặc bỏ kiểm tra bảo mật.
- Đặt `RuntimeFrameworkVersion=10.0.16`. Runtime config đã sinh xác nhận cả `Microsoft.NETCore.App` và `Microsoft.AspNetCore.App` tối thiểu **10.0.16**; không tự chạy bằng runtime 10.0.13.
- Cài side-by-side .NET Runtime và ASP.NET Core Runtime **10.0.16 win-x64** trên máy local. Bộ cài từ metadata Microsoft, đối chiếu SHA-512 và chữ ký Authenticode Microsoft hợp lệ trước chạy quiet/norestart; cả hai installer exit 0. Không gỡ runtime cũ mà dự án khác có thể đang dùng.
- Xác minh DLL `Microsoft.Extensions.Identity.Core` trong shared runtime mới có ProductVersion **10.0.16**. SDK vẫn 10.0.402, không nâng major hoặc cài lại toàn bộ SDK.
- README bổ sung yêu cầu runtime và hướng dẫn khởi động lại/hosting. Các file ảnh/kết quả phase1-ui được cập nhật vì chạy hồi quy Chrome.

Metadata bộ cài: https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json (release 10.0.16, 08/12/2026). Không lưu bộ cài hoặc bí mật vào repository.

## Kiểm thử

- `dotnet restore tests/SDMS.Tests/SDMS.Tests.csproj`: thành công, không còn NU1902/NU1605.
- `dotnet list SDMS.csproj package --vulnerable --include-transitive --no-restore`: **không có vulnerable packages theo nguồn NuGet hiện tại**, bao gồm dependency gián tiếp.
- Build với `UseAppHost=false` để không ghi đè exe người dùng đang debug; thành công.
- **209/209 test .NET đạt, 0 bỏ qua**, gồm SQL Server, khóa tài khoản/security stamp, HTTP trái Role, migration/data preservation, concurrency/rollback và các nghiệp vụ trước.
- **3/3 bộ JavaScript hiện có đạt**.
- Chrome E2E giai đoạn 1: đăng nhập 3 Role, điều hướng/URL trái quyền, Customer tạo/tra cứu đơn, xuất/nhận/giao khách và liên kho trên bản sao; kết quả được ghi ở `phase1-ui/result.json`.
- Runtime config và package assets kiểm riêng: Identity, EF Core.SqlServer, PKCS đều 10.0.16; hai shared framework đều yêu cầu 10.0.16.
- Không cần migration mới; không chỉnh sửa migration cũ hay model nghiệp vụ.

## Sự cố môi trường đã xử lý

Ổ C hết dung lượng trong lúc tải/restore. Đã dọn cache HTTP NuGet, output AuditProbe/Release và profile Chrome kiểm thử trong obj, giữ nguyên source, ảnh báo cáo, package đã cài, database và backup. Bộ cài tải dở không được chạy; tải lại và kiểm checksum/chữ ký đầy đủ rồi mới cài.

Lần chạy đầu 208/209 test đạt; SQL error log xác nhận test còn lại gặp **Operating system error 112 (not enough space)** tại database test `SDMS_Phase1_Test_f6d0aff8d54a`. Sau dọn file build/profile có thể tạo lại, chạy lại toàn bộ và đạt 209/209; không sửa service nghiệp vụ để che lỗi môi trường. Các database test vẫn được giữ, không xóa.

## Yêu cầu khi chạy/triển khai

Dừng phiên debug/ứng dụng cũ rồi chạy lại để nạp runtime mới; tiến trình đã chạy trước cập nhật vẫn dùng runtime cũ. Không cần tự khởi động lại máy; installer trả exit 0.

Máy hosting chạy framework-dependent phải có .NET/ASP.NET Core runtime 10.0.16 hoặc bản vá mới hơn trong nhánh .NET 10; IIS cần Hosting Bundle tương ứng. Chưa thay đổi hosting/production hoặc xác nhận provider đã có runtime này. Không đưa bản build mới lên hosting chỉ có runtime thấp hơn.

Ổ C vẫn còn ít dung lượng; cần tiếp tục giải phóng/tăng dung lượng trước các đợt build/publish/test lớn. Không tự xóa database hoặc backup để lấy chỗ.

Chưa thử exploit passkey, tải lớn hay production; kiểm thử tập trung bản vá được công bố, dependency đã resolve và luồng đăng nhập/phân quyền hiện dùng. Các lỗi 3–6 trong audit vẫn chưa sửa.

## File trong lượt sửa lỗi 2

- SDMS.csproj
- README.md
- docs/verification/fix-identity-security-2026-12-11.md
- docs/verification/system-audit-2026-12-11.md (chỉ bổ sung trạng thái xử lý)
- docs/verification/phase1-ui/admin-handover.png, customer.png, shipper.png, result.json nếu ảnh thay đổi trong lần chạy lại

Các thay đổi Program/DatabaseSchemaGuard và test của lỗi 1 được giữ nguyên, không phải phần nghiệp vụ mới của lỗi 2.
