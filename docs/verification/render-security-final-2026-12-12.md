# Kiểm tra bảo mật và chuẩn bị Render — kết quả cuối 12/12/2026

## Kết luận và phạm vi

Nhánh local `main`, HEAD giữ nguyên `0dfb488`. Đã giữ và kiểm lại các thay đổi chưa commit của lượt trước, cập nhật fallback Docker từ 8080 sang **10000**, hoàn thiện ignore file tạm/log/backup và loại thêm mật khẩu demo ghi cứng ở ba script Python cũ. Không thay đổi nghiệp vụ, kiến trúc/provider, migration, Admin vận hành hoặc dữ liệu production. Không kết nối Somee/site4now, áp migration production, đổi mật khẩu, rewrite history, commit hoặc push.

**Source đạt kiểm thử local; chưa đủ bằng chứng nghiệm thu deploy production Render.** Docker daemon chưa chạy nên không build/run image. Người dùng đã xác nhận đổi mật khẩu Somee; credential tìm thấy trong Git history lại thuộc site4now/SmarterASP, cần xác nhận riêng việc thu hồi tài khoản/credential này. Không thử credential để kiểm chứng hiệu lực và không đưa giá trị secret vào báo cáo.

## 1. File thay đổi so với nền 0dfb488

| File | Thay đổi |
| --- | --- |
| `appsettings.json` | Base connection rỗng, không có credential hoặc mặc định SQL Express cho production |
| `SDMS.csproj` | Loại `appsettings.Production.json` khỏi Content và None để không copy vào build/publish mới |
| `Dockerfile` | Multi-stage SDK .NET 10 và runtime ASP.NET Core 10.0.16, publish `SDMS.dll`, chạy non-root, bind `0.0.0.0:${PORT:-10000}` |
| `.dockerignore` | Loại build/publish local, Git/IDE, secret/config riêng, backup/database files, proof/upload, temp/log và công cụ/test không cần cho image; giữ source và migrations |
| `Dockerfile.txt`, `.dockerignore.txt` | Thay hai file rỗng bằng file đúng tên không có `.txt` |
| `tests/phase2-browser-acceptance.cjs` | Check-in hợp lệ bằng Shipper/CSRF, assert thông báo thành công, kiểm lỗi phân công trước xuất kho |
| `tests/phase3-browser-acceptance.cjs` | Check-in và assertion phân công; giữ nguyên kiểm thiếu kiện, ca, giao lại/hoàn và COD |
| `scratch/test_all_roles.py` | Bỏ password demo ghi cứng, dùng `SDMS_TEST_PASSWORD` |
| `scratch/test_customer_flow.py` | Bỏ password demo ghi cứng, dùng `SDMS_TEST_PASSWORD` |
| `scratch/test_endpoints.py` | Bỏ password demo ghi cứng, dùng `SDMS_TEST_PASSWORD` |
| `README.md` | Hướng dẫn environment cho các script và link báo cáo/hướng dẫn deploy |
| `docs/render-deploy.md` | Cổng mặc định 10000, cấu hình Render và phạm vi credential Somee/SmarterASP |
| `docs/verification/render-security-final-2026-12-12.md` | Báo cáo này |

Hai báo cáo `main-merge-audit-2026-12-12.md` và `render-readiness-2026-12-12.md` là artifact untracked của các lượt trước, được giữ nguyên để đối chiếu. Các chỗ nhắc cổng 8080 hoặc credential chưa được xác nhận đổi ở báo cáo cũ là kết quả tại thời điểm đó; báo cáo hiện tại ghi nhận yêu cầu mới và phân biệt đúng nhà cung cấp.

File local `appsettings.Production.json` không chỉnh sửa, vẫn tồn tại và bị Git ignore. Không sửa `Program.cs`, controller/service nghiệp vụ, entity, migrations, Identity hoặc tài khoản thật.

## 2. Bảo mật đã xử lý

### Connection và publish

- `appsettings.json`, `appsettings.Development.json`, `appsettings.Production.example.json` được Git quản lý không chứa SQL password. Development tiếp tục dùng Integrated Security local, không thay đổi trải nghiệm Visual Studio.
- `appsettings.Production.json` local còn cấu hình xác thực riêng nhưng không tracked; bị loại bởi project build/publish và Docker context. Không xóa cấu hình hoặc thay mật khẩu của người dùng.
- Cấu hình không nhạy cảm hiện có, gồm `SeedDemoData=false`, logging và DeliveryOperations, được giữ trong base JSON; không cần đóng gói file Production riêng để giữ các giá trị này.
- `WebApplication.CreateBuilder` và `GetConnectionString("DefaultConnection")` giữ nguyên cơ chế cấu hình ASP.NET Core. `ConnectionStrings__DefaultConnection` runtime override JSON; không ghi credential vào source/Dockerfile/build args.
- Publish mới `obj/render-final-publish` có `SDMS.dll`, không có `appsettings.Production.json`; base connection rỗng. Quét các file JSON/config/XML/YAML trong output không tìm thấy SQL connection có password.
- Smoke test chạy từ đúng thư mục publish ở Production, loại connection environment: ứng dụng từ chối startup bằng thông báo yêu cầu `ConnectionStrings__DefaultConnection` trước khi truy cập SQL.
- Không dùng lại gói publish cũ đã chứa secret: loại content khỏi publish không tự xóa các file còn sót trong thư mục output cũ. Docker build mới không dùng `bin/obj/publish` local nhờ ignore.

### Source, script và log

- Quét text được Git quản lý và file mới không bị ignore: không thấy mẫu SQL password connection, private key, GitHub token hoặc AWS access key đã kiểm.
- Ba Python script legacy còn password demo cố định đã chuyển sang `os.environ["SDMS_TEST_PASSWORD"]`, theo cách helper liên kho hiện có dùng. Không chuyển credential đó vào giá trị mặc định khác.
- Self-check cả ba script: thiếu environment phải dừng trước HTTP; có environment thì load giá trị vào cấu hình đúng, không chạy luồng HTTP. Không ghi giá trị vào output.
- Rà soát source không thấy log in connection string/password hoặc bật `EnableSensitiveDataLogging`. Dòng log đăng ký tài khoản chỉ mô tả việc tạo user, không chứa giá trị password.
- Log app của E2E mới không khớp mẫu password hoặc connection string đầy đủ đã kiểm. Không tuyên bố regex là kiểm toán mọi loại secret/ảnh/entropy hoặc log của dịch vụ bên ngoài.

### Phạm vi lịch sử bị lộ

- Credential SQL được xác định ở `appsettings.json:10`, blob `f4849e35c8b0`, thuộc **site4now/SmarterASP**, không phải Somee theo phân loại endpoint trong dữ liệu lịch sử. Không ghi endpoint, username, password hoặc connection thật vào đây.
- Quét lịch sử main trước đó kiểm 295 text blob; bảy snapshot chứa blob này: `597cf67e`, `9f4c4ee2`, `99e76679`, `ce8fcbfe`, `bc26db29`, `ddaa1610`, `4acb9e18`. Source được làm sạch tại `3d8ff3d` nhưng lịch sử vẫn giữ.
- Lịch sử này reachable từ `origin/main`, `origin/vy`, `origin/Trần-Như-Bình` theo các ref đã fetch. Không thể xóa thông tin khỏi clone/fork/cache chỉ bằng thay HEAD.
- Đã ghi nhận người dùng thông báo đổi mật khẩu SQL trên **Somee**. Không đánh đồng điều đó với xác nhận thu hồi credential **site4now/SmarterASP**; đã hỏi làm rõ, chưa có trả lời tại thời điểm lập báo cáo.
- Không đăng nhập bằng credential cũ/mới, đổi password hoặc rewrite Git. Nếu tài khoản site4now/SmarterASP đã ngừng hoạt động/credential đã thu hồi thì chủ tài khoản cần xác nhận; nếu còn dùng thì chủ tài khoản xử lý ở nhà cung cấp.

## 3. Connection String trên Render

Render Web Service: branch `main`, runtime Docker, Dockerfile Path `./Dockerfile`, context root, giữ Docker Command mặc định.

Trong Environment của dịch vụ:

| Key | Cách cấp giá trị |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production`; image đã có mặc định này, không đặt environment Development |
| `ConnectionStrings__DefaultConnection` | Nhập trực tiếp connection SQL Server Somee với mật khẩu mới do chủ tài khoản cung cấp qua giao diện secret của Render; không commit hoặc gửi qua báo cáo |
| `PORT` | Dùng giá trị Render cấp; nếu không có, container dùng 10000 |

Không dùng Windows Integrated Security/instance SQL Express trên máy phát triển cho container Linux. Provider vẫn là SQL Server, không chuyển PostgreSQL. Cần kiểm tra network/IP/firewall, quyền SQL và TLS với Somee ngoài source trước khi nghiệm thu. Không tắt kiểm tra chứng chỉ để vượt lỗi chưa phân tích.

Không tự chạy migration hoặc bootstrap Admin trong Dockerfile. Database đích phải được kiểm chứng schema qua quy trình riêng được phê duyệt; `DatabaseSchemaGuard` vẫn chặn pending migrations. Không tạo lại tài khoản Admin đang có.

## 4. Kết quả kiểm thử lần mới nhất

| Kiểm tra | Kết quả |
| --- | --- |
| Build Release | Đạt, 0 lỗi, 0 cảnh báo |
| Toàn bộ .NET/SQL Server | **215/215 đạt, 0 bỏ qua** |
| JavaScript | **4/4 bộ đạt** |
| Chrome phase1 | Đạt, `pageErrors=[]` |
| Chrome phase2 | Đạt, `pageErrors=[]`; trước sửa thiếu check-in gây timeout |
| Chrome phase3 | Đạt, `pageErrors=[]`; trước sửa thiếu check-in gây timeout |
| Chrome phase4 | Đạt, `pageErrors=[]` |
| Publish privacy/config scan | Đạt: không có Production file riêng hoặc SQL password connection trong config đóng gói mới |
| Startup Production thiếu runtime connection | Đạt: từ chối trước truy cập SQL |
| Ba script Python legacy | Self-check environment-only đạt; không chạy HTTP legacy lên dữ liệu thật |
| Docker static checks | Đạt: CMD JSON hợp lệ, `SDMS.dll`, PORT/default 10000, multi-stage, các exclusion cần thiết, không loại source/migration |
| Docker build/run image | **Chưa thực hiện được**: CLI có nhưng daemon báo không có pipe `docker_engine` |
| `git diff --check` | Đạt |

Build: `dotnet build SDMS.csproj -c Release --no-restore -p:UseAppHost=false --verbosity minimal`.

Tests: `dotnet test tests/SDMS.Tests/SDMS.Tests.csproj -c Release --no-restore -p:UseAppHost=false`, với `SDMS_SQL_TEST_SERVER=.\SQLEXPRESS`. Cả bốn file `tests/*.test.cjs` được chạy bằng Node test runner. Các lần fixture SQL riêng thêm trước phase2–4 đều đạt, không cộng lặp vào 215 test.

Publish: `dotnet publish SDMS.csproj -c Release --no-build --no-restore -p:UseAppHost=false -o obj/render-final-publish`.

Chrome chạy cả bốn script `tests/phaseN-browser-acceptance.cjs` với tài khoản/CSRF/upload thật trong database test riêng. Bản chạy tạm chỉ đổi thư mục artifact sang `obj/render-final` để không ghi đè minh chứng cũ; không bỏ assertion hoặc validation.

| Phase | Database test |
| --- | --- |
| 1 | `SDMS_Acceptance_a7e775866a` |
| 2 | `SDMS_Acceptance_6202ca20b5` |
| 3 | `SDMS_Acceptance_2aa0718e46` |
| 4 | `SDMS_Acceptance_90ec56d9e1` |

Các test chỉ ghi vào bản sao/database giả lập; source local dùng backup COPY_ONLY và restore để kiểm bảo toàn, không sửa dữ liệu vận hành. Mật khẩu fixture, ảnh/chứng từ runtime và logs kiểm thử nằm trong thư mục bị ignore.

## 5. Docker image và giới hạn còn lại

- Image **chưa được build thành công để nghiệm thu**: daemon không hoạt động, không được ghi kết quả này thành “đạt”. Không tự cài/start Docker Desktop. Hai tag SDK/runtime đã được kiểm tra tồn tại ở lượt chuẩn bị trước, nhưng kiểm tra tag và static không thay thế build/run Linux image.
- Chưa có Render/Somee E2E, kiểm network/TLS/schema production hoặc kiểm thử deploy/restart. Không thay production data để vượt kiểm tra.
- Source giữ trust policy proxy cũ chỉ cấu hình loopback; cần xác định ingress Render và kiểm redirect/cookie/HTTPS trước khi mở public. Không nới tin cậy mọi forwarded header.
- Chứng từ COD/upload và Data Protection keys cần lưu bền vững, backup và quyền mount tương ứng. Chưa xác nhận storage trên Render; không thay kiến trúc lưu trữ trong nhiệm vụ này.
- Warning HTTP local về thiếu HTTPS port và warning EF nhiều collection từ trước chưa được coi là đã xử lý; không làm các kiểm thử trên thất bại, chưa đo tải.
- Credential lịch sử SmarterASP cần xác nhận tình trạng thu hồi riêng với Somee; không dùng lại thông tin cũ.

## 6. Đánh giá readiness

**Hoàn thành sửa source theo phạm vi yêu cầu và đạt kiểm thử local. Chưa nghiệm thu đủ điều kiện production Render** trước khi build/run Docker image, kiểm chứng cấu hình SQL Server Somee/HTTPS/proxy/storage thực tế và xác nhận phạm vi credential cũ đã thu hồi. Không còn lỗi E2E phase2/phase3 được tái hiện trong lần chạy sau sửa.

Chưa commit hoặc push. Dừng để người dùng xem báo cáo và quyết định bước tiếp theo.

Tài liệu: [Render Docker](https://render.com/docs/docker), [Render Web Services](https://render.com/docs/web-services), [hướng dẫn triển khai](../render-deploy.md).
