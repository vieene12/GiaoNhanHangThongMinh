# Kiểm tra main sau merge 0dfb488 — 12/12/2026

## Phạm vi và kết luận

Đã fetch origin và kiểm tra commit `0dfb48846535482510de3082bba35b9a98b0ba05`, đúng HEAD của `origin/main` tại thời điểm kiểm tra. Workspace đang ở nhánh local `vy` nhưng HEAD trùng hoàn toàn `origin/main`; không chuyển sang nhánh local `main` cũ để tránh kiểm nhầm source. Trước kiểm tra working tree sạch, không còn merge đang dở hoặc file unmerged. Cây source của commit merge giống `f7caa46`.

**Build và test .NET đạt; chưa đủ điều kiện nghiệm thu deploy Render hoặc xác nhận repository không còn thông tin bí mật.** Có bốn phát hiện đã xác nhận: credential SQL trong lịch sử Git, config production có mật khẩu bị publish, Docker chưa được cấu hình và hai script Chrome E2E không còn phù hợp với quy tắc check-in.

Không sửa code, cấu hình, migration hoặc chức năng; không đổi mật khẩu, không kết nối production, không migrate database đang sử dụng, không commit/push. File này là báo cáo mới duy nhất ngoài các artifact bị ignore trong `obj`. SQL test tạo/restore/migrate các database test riêng, có backup COPY_ONLY của database local; không xóa database.

## Kết quả kiểm thử

| Kiểm tra | Kết quả |
| --- | --- |
| `dotnet build SDMS.csproj -c Release --no-restore -p:UseAppHost=false --verbosity minimal` | Đạt, 0 lỗi, 0 cảnh báo |
| `dotnet test tests/SDMS.Tests/SDMS.Tests.csproj -c Release --no-restore -p:UseAppHost=false` với `SDMS_SQL_TEST_SERVER=.\SQLEXPRESS` | 215/215 đạt, 0 lỗi, 0 bỏ qua |
| `tests/customer-report.test.cjs` | Đạt |
| `tests/frontend-safety.test.cjs` | Đạt |
| `tests/shipping-estimate.test.cjs` | Đạt |
| `tests/shipper-quick-update.test.cjs` | Đạt |
| Chrome `tests/phase1-browser-acceptance.cjs` | Đạt; đăng nhập thật, điều hướng 3 Role, trái quyền, giao khách và liên kho; không có page error |
| Chrome `tests/phase2-browser-acceptance.cjs` | Thất bại tại dòng 69: không có hành trình sau phân công; thiếu check-in |
| Chrome `tests/phase3-browser-acceptance.cjs` | Thất bại tại dòng 63, gọi từ dòng 92: không có hành trình sau phân công; thiếu check-in |
| Chrome `tests/phase4-browser-acceptance.cjs` | Đạt; thu COD, bàn giao một phần/gộp, chênh lệch, đối soát, thanh toán, chống lặp/vượt số dư, quyền sở hữu, chốt ca; không có page error |
| `dotnet publish SDMS.csproj -c Release --no-build --no-restore -p:UseAppHost=false -o obj/main-audit-publish` | Thành công nhưng chứa config production có mật khẩu — xem phát hiện 2 |
| Docker daemon | Không truy cập được `docker_engine`; chưa build/run container |
| Merge | Không có conflict marker trong text source được quét, không có unmerged path; `git diff --check` đạt |

Chạy riêng fixture test thêm 3 lần, mỗi lần 1/1 đạt, trước các bộ Chrome 2–4 để không dùng chung trạng thái nghiệp vụ. Không cộng các lần chạy fixture vào con số 215.

Playwright-core được cài trong thư mục TEMP, không thêm dependency vào project. Bản chạy tạm của các script chỉ đổi nơi ghi ảnh/kết quả sang `obj/main-audit/phaseN-ui`, giữ nguyên thao tác và assertion; không sửa script trong `tests` hoặc ghi đè ảnh/báo cáo cũ.

Database Chrome được giữ lại: phase1 `SDMS_Acceptance_496873cdce`, phase2 `SDMS_Acceptance_d851615b32`, phase3 `SDMS_Acceptance_16da8739d7`, phase4 `SDMS_Acceptance_ce46f5ffc8`. Log và ảnh trong `obj/main-audit`, Git ignore. Không đưa fixture có mật khẩu vào báo cáo.

## Các lỗi đã xác nhận

### 1. Nghiêm trọng — Mật khẩu SQL vẫn nằm trong lịch sử main

- Quét 295 text blob thuộc các ref Git local tìm thấy connection có SQL password trong blob `f4849e35c8b0`, `appsettings.json:10`. Đã kiểm riêng blob này vẫn reachable từ `origin/main`, không chỉ từ một nhánh local chưa push.
- `git log origin/main --find-object=f4849e35c8b0 -- appsettings.json` chỉ ra các mốc `597cf67` và `3d8ff3d`. Nội dung đã được thay ở source hiện tại nhưng chưa bị loại khỏi lịch sử Git.
- Không hiển thị password, server, database hoặc username từ credential lịch sử; không thử credential để xác minh còn hiệu lực.
- Cần chủ tài khoản thu hồi/đổi credential đã lộ, sau đó lập phương án làm sạch lịch sử nếu cần. Xóa ở HEAD hoặc thêm `.gitignore` không thu hồi thông tin đã được commit. Không tự rewrite history hoặc force push trong lượt kiểm tra.

### 2. Cao — Production config bị đưa vào gói publish

- File local `appsettings.Production.json` tồn tại, có SQL password; không tracked và đang được `.gitignore` loại trừ đúng.
- Tuy nhiên, lệnh publish thực tế tạo `obj/main-audit-publish/appsettings.Production.json` có SQL password. Build/publish của Web SDK không dùng `.gitignore` để quyết định các file content.
- `SDMS.csproj` hiện loại thư mục `tests` khỏi sản phẩm nhưng không có quy tắc loại config bí mật này khỏi build/publish.
- Cần loại config bí mật khỏi gói build/publish và Docker context; cung cấp credential ở runtime qua môi trường/secrets. Đây là lỗi đã tái hiện khi publish từ máy này; không kết luận một Render build từ Git sạch đang có file local vốn không được commit.

### 3. Cao — Chưa có cấu hình Docker sử dụng được

- Root không có `Dockerfile` hoặc `.dockerignore`. Hai file được tracked là `Dockerfile.txt` và `.dockerignore.txt`, đều 0 byte.
- Cấu hình mặc định không tìm được Dockerfile; dù chỉ định custom path `Dockerfile.txt`, file rỗng vẫn không có hướng dẫn build/start image. `.dockerignore.txt` không phải tên ignore mặc định Docker đọc.
- Chưa có cấu hình SDK/runtime image phù hợp, publish, entrypoint, cổng public hoặc loại trừ file nhạy cảm khỏi build context. `.gitignore` không thay cho `.dockerignore`.
- Cần tạo cấu hình Docker thật sau khi phương án sửa được duyệt; giữ .NET 10, runtime tương thích yêu cầu tối thiểu 10.0.16 đang có. Không hạ về .NET 8 để khớp cấu hình main cũ.

### 4. Trung bình — Chrome E2E phase2/phase3 thiếu check-in

- Fixture tạo `UI_PC` ở trạng thái được phân công, chưa có `GioVaoThucTe`.
- Phase2 gọi `/Admin/AssignDelivery` sau khi xác nhận phí nhưng chưa gọi `/Shipper/CheckIn`. Phase3 cũng gọi `assign()` trước khi check-in. `DeliveryOperationsService.AssignAsync` và `DeliveryShiftService.FindActiveAssignmentAsync` yêu cầu ca đã check-in.
- Cả hai script chỉ kiểm HTTP 200/redirect chung cho POST; thông báo lỗi nghiệp vụ chưa bị kiểm ngay, dẫn đến timeout khi tìm input `maHanhTrinh` ở trang xuất kho.
- Đối chứng SQL chỉ đọc tại hai database thất bại: `UI_PC.GioVaoThucTe = NULL`, đơn ở trạng thái `Đã nhập kho`, số hành trình bằng 0. Không thấy đơn bị phân công hoặc xuất kho trái điều kiện.
- Cần bổ sung bước check-in và assertion kết quả nghiệp vụ sau POST vào các script. Không bỏ điều kiện check-in trong service. Trong lượt này giữ nguyên để báo đúng trạng thái kiểm thử; phần còn lại của hai kịch bản chưa được chạy đến.

## Project, merge và database

- Một project ASP.NET Core MVC/Razor `SDMS.csproj`, một project xUnit `tests/SDMS.Tests/SDMS.Tests.csproj`; cả hai target `net10.0`. Không cần solution để build project gốc.
- Runtimeconfig Release yêu cầu cả `Microsoft.NETCore.App` và `Microsoft.AspNetCore.App` 10.0.16. Các package Identity/EF Core chính là 10.0.16. Tool EF đang là 10.0.8 cùng major, không phải nguyên nhân build lỗi trong lượt này.
- Giữ cấu trúc Controllers, Models, Services, Data/Migrations, Areas/Identity và Views. Test C# không bị compile nhầm vào project web.
- Các cấu hình .NET 8 của main cũ không còn lẫn vào cây source merge. Không phát hiện lỗi biên dịch do merge; hai lỗi E2E là không tương thích script với nghiệp vụ hiện tại, không có bằng chứng merge thay đổi service gây ra lỗi.
- Provider vẫn là EF Core SQL Server. Kiểm tra local chỉ đọc xác nhận 26 migration, cuối `20261210035421_CompleteCodFinancialLedger`; đúng Admin, Customer, Shipper.
- SQL tests kiểm migration, dữ liệu lịch sử, rollback, concurrency/idempotency, nghiệp vụ kho/giao hàng/COD theo bộ test hiện có. Không áp migration lên production.
- Startup có `DatabaseSchemaGuard`: từ chối phục vụ nếu còn migration pending, không tự migrate. Cần backup/kiểm thử và áp migration theo quy trình riêng trước khi deploy bản mới; không bỏ guard để vượt lỗi schema.

## Cấu hình môi trường và Identity

- `appsettings.json` và `appsettings.Development.json` dùng SQL Express local với Windows Integrated Security, không chứa SQL password. Đây là mặc định local; container Linux trên Render không thể dùng instance `.\SQLEXPRESS` trên máy phát triển theo cấu hình đó.
- `appsettings.Production.example.json` chỉ có connection rỗng, không chứa secret. File này là mẫu, không tự thay thế `appsettings.Production.json` khi chạy.
- Trên Render cần đặt môi trường Production và `ConnectionStrings__DefaultConnection` bằng secret tới SQL Server có thể truy cập từ dịch vụ, với chính sách TLS phù hợp. Không dùng connection local hoặc chuyển sang provider khác. Chưa kiểm chứng firewall, TLS hoặc schema của SQL Server deploy.
- `WebApplication.CreateBuilder` dùng cơ chế cấu hình chuẩn: JSON theo môi trường, User Secrets khi Development, environment và command-line override. Hai profile Visual Studio đã đặt connection local trong environment để tránh User Secrets cũ trỏ hosting. Launch profile không cấu hình container khi chạy `dotnet SDMS.dll`.
- Render cần HTTP bind `0.0.0.0` trên cổng dịch vụ. Hiện chưa có Docker/start command ánh xạ cổng của Render; phải cấu hình URL/cổng Kestrel ở runtime. Không coi `launchSettings.json` là cấu hình cổng production.
- Identity dùng EF stores và PasswordHasher, password tối thiểu 8 ký tự với số/chữ hoa/chữ thường/ký tự đặc biệt; lockout sau 5 lần thất bại trong 15 phút. Không bắt buộc xác nhận email — lựa chọn hiện tại, không tự thay đổi.
- Login hỗ trợ mã nhân viên/số điện thoại/username và fallback email, bật `lockoutOnFailure`. Cookie được kiểm security stamp và khóa tài khoản. Startup chỉ tạo đúng 3 Role, không tự seed mật khẩu demo hoặc nâng nhân viên cũ thành Admin.
- Role/ownership, thu hồi cookie, đăng nhập và luồng 3 Actor được bao phủ bởi test .NET và Chrome phase1/phase4. Không dùng mật khẩu thật của người dùng để đăng nhập.

## Các điều kiện cần xác minh trước deploy Render

1. **Reverse proxy/HTTPS:** `Program.cs:58–71` chỉ thêm IPv4/IPv6 loopback vào trusted proxy. Chưa có cấu hình tin cậy ingress Render nếu địa chỉ đó không thuộc phạm vi mặc định. Khi header HTTPS không được chấp nhận, URL/redirect có thể sai; chưa tái hiện vòng lặp trên Render. Cần xác định đúng ingress/trust boundary, không mặc định tin mọi proxy.
2. **Lưu chứng từ:** `Controllers/CodController.cs:104` ghi vào `ContentRoot/App_Data/cod-proofs`. Nếu container dùng filesystem tạm, chứng từ sẽ mất sau redeploy/restart trong khi database vẫn giữ tham chiếu. Source chưa mô tả mount lưu bền vững; chưa truy cập dashboard để xác nhận dịch vụ đã có disk hay chưa.
3. **Identity Data Protection:** source chưa có cấu hình lưu key bền vững hoặc chia sẻ giữa instance. Nếu key trong container bị mất, cookie/antiforgery/token cũ có thể không giải mã sau thay container. Cần kiểm tra nơi lưu key và quyền ghi khi cấu hình container.
4. **Quyền ghi và runtime:** cần quyền ghi thư mục chứng từ/upload, runtime .NET phù hợp và connection runtime. Chưa chạy container vì Docker daemon không hoạt động; không kết luận container đã deploy thành công.

## Cảnh báo và giới hạn

- Log E2E HTTP local có `Failed to determine the https port for redirect`: test cố ý chỉ mở HTTP ở 5198, không cấu hình listener HTTPS. Các test vẫn đạt nơi báo đạt; đây không phải bằng chứng chứng chỉ TLS Render bị lỗi.
- Một số truy vấn nhiều collection có EF warning 20504 về SingleQuery/hiệu năng. Chưa đo tải hoặc xác định mức ảnh hưởng dữ liệu lớn; không tự thêm split query toàn cục vì có thể thay đổi tính nhất quán đọc.
- Quét 307 tracked path hiện tại và text blob lịch sử theo mẫu password connection/private key/token; không in giá trị bí mật. Source hiện tại không tracked production config, chứng từ, private key hoặc backup theo các tên/mẫu đã kiểm. Các Python script cũ trong `scratch` có mật khẩu demo cố định; không chứng minh là credential production nhưng không nên dùng các giá trị đó cho tài khoản thật.
- Chưa kiểm tra secret bằng mọi thuật toán entropy/OCR ảnh, không xác minh credential lịch sử đã bị thu hồi. Vì có phát hiện lịch sử xác nhận, tiêu chí “không có bí mật trên GitHub” chưa đạt.
- Các script legacy trong `scratch` được đọc để kiểm rủi ro nhưng không chạy: dùng tài khoản demo/fixture và một số luồng Role cũ; có thao tác tạo đơn/ghi dữ liệu. Toàn bộ project test .NET và 8 script kiểm thử trong `tests` đã được chạy; không tự chạy script cũ lên phiên ứng dụng người dùng.
- Chưa có production/Render E2E, kiểm thử Linux/container, kiểm thử tải, hoặc kiểm chứng network/TLS production. Không sửa secret, role, schema hoặc lịch sử Git để làm đẹp kết quả kiểm tra.

## Thứ tự xử lý đề xuất

1. Thu hồi/đổi credential lịch sử; thống nhất cách xử lý lịch sử Git và bản clone cũ.
2. Chặn config bí mật trong build/publish/context; giữ secret ở runtime.
3. Hoàn thiện Dockerfile/ignore và cổng/proxy/SQL Server/persistence đúng môi trường Render.
4. Sửa setup/assertion của E2E phase2/phase3, chạy lại toàn bộ test và build/run Linux container trước nghiệm thu deploy.

Đây là đề xuất, chưa thực hiện các thay đổi trên.

## Tài liệu đối chiếu

- [Render: Docker](https://render.com/docs/docker): build từ Dockerfile và cấu hình đường dẫn Dockerfile.
- [Render: Web Services](https://render.com/docs/web-services): bind HTTP trên `0.0.0.0`, cổng và biến môi trường.
- [Render: Persistent Disks](https://render.com/docs/disks): filesystem mặc định tạm, chỉ dữ liệu dưới mount được giữ.
- [Docker: build context và dockerignore](https://docs.docker.com/build/concepts/context/): `.dockerignore` kiểm soát file gửi trong build context.
