# Visual Studio dùng nhầm database qua User Secrets — 11/12/2026

## Nguyên nhân xác nhận

Database Development local đã có đủ 26 migration, cuối `20261210035421_CompleteCodFinancialLedger`. Source hiện tại cũng có 26 migration. Vì vậy không được migrate lại local hoặc bỏ guard để chữa thông báo ở phiên Visual Studio.

File User Secrets của project tồn tại và chứa override `ConnectionStrings:DefaultConnection` trỏ database hosting. Trong Development, User Secrets có ưu tiên cao hơn appsettings.Development.json, nên Visual Studio dùng hosting thay vì local. Chỉ đọc metadata tên server/database để xác định override; không in mật khẩu và không mở kết nối hosting.

## Thay đổi

- Properties/launchSettings.json: cả profile http và https đặt `ConnectionStrings__DefaultConnection` thành connection Integrated Security của `.\SQLEXPRESS / SDMS_Local_Development`. Environment của launch profile ưu tiên hơn User Secrets.
- Services/DatabaseSchemaGuard.cs: khi còn migration pending, thông báo thêm tên server/database, không có user/password hoặc connection string đầy đủ. Vẫn chặn schema chưa sẵn sàng, không tự migrate.
- Giữ nguyên User Secrets/production config và mật khẩu. Không thay code nghiệp vụ, migration hoặc truy cập database hosting. Giữ toàn bộ thay đổi lỗi 1–6 chưa commit.

## Kiểm tra

- Database local kiểm chỉ đọc: 26 migration đã áp dụng, các cột COD/schema mới tồn tại.
- 215/215 test .NET đạt, 0 bỏ qua, gồm test guard và SQL Server biệt lập.
- Chạy đúng profile http bằng dotnet run trên cổng kiểm thử riêng 5197: ứng dụng khởi động Development, guard cho qua, root và trang đăng nhập trả HTTP 200.
- Không dừng phiên Visual Studio của người dùng. Tiến trình test của agent được dừng sau khi kiểm tra. Không commit/push.

## Thao tác trong Visual Studio

1. Nhấn Shift+F5 để dừng phiên debug cũ.
2. Chọn profile **http** hoặc **https** của project SDMS ở nút chạy.
3. Chạy lại F5. Hai profile này dùng database local đã migrate, không dùng tài khoản/dữ liệu hosting.

Database local hiện có tài khoản Admin trước đó, mật khẩu giữ nguyên; không tự sao chép hoặc seed tài khoản hosting sang local. Nếu dùng profile tự tạo khác, phải kiểm tra connection override riêng; không áp migration vào hosting chỉ để bỏ thông báo guard.
