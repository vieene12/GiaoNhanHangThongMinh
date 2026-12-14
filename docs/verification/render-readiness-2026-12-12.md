# Hoàn thiện SDMS trước deploy Render — 12/12/2026

## Kết luận

Đã hoàn thành thay đổi source trong phạm vi cấu hình bảo mật, Docker và E2E trên nhánh local `main`, nền `0dfb488`. Build Release, 215 test .NET, 4 bộ JavaScript và Chrome E2E cả 4 phase đều đạt. Gói publish mới không có `appsettings.Production.json`; Production thiếu secret runtime bị từ chối trước khi truy cập database.

**Source đã qua kiểm thử local; chưa nghiệm thu chạy production trên Render.** Docker daemon không khả dụng nên chưa build/run image. Credential cũ vẫn có thể đọc từ Git history và chưa được xác nhận đã thu hồi; network/TLS/schema đích, trusted proxy, lưu chứng từ và Data Protection keys vẫn cần kiểm chứng trước khi mở dịch vụ.

Không commit/push, không rewrite history, không đổi mật khẩu SQL, không tạo lại/xóa Admin vận hành, không sửa migration hoặc kiến trúc nghiệp vụ. Không kết nối database production. Mọi ghi dữ liệu của test SQL/Chrome chỉ diễn ra ở database test riêng; fixture có các tài khoản giả cho kiểm thử, không thay đổi tài khoản hay dữ liệu gốc. Bài test copy dùng backup COPY_ONLY/restore bản sao local; không xóa database.

## File thay đổi trong lượt này

| File | Nội dung |
| --- | --- |
| `SDMS.csproj` | Loại `appsettings.Production.json` khỏi Content/None, không đưa vào build/publish mới |
| `appsettings.json` | Đặt base connection rỗng; production phải được cấp kết nối qua cấu hình runtime |
| `Dockerfile` | Mới: multi-stage SDK .NET 10, runtime ASP.NET Core 10.0.16, publish, user app, chạy `SDMS.dll`, bind `0.0.0.0` theo `PORT` |
| `.dockerignore` | Mới: loại Git history, secret/config local, build output, dữ liệu runtime, proof/upload, test/docs và công cụ local khỏi context |
| `Dockerfile.txt`, `.dockerignore.txt` | Thay hai file rỗng sai tên bằng cấu hình đúng tên ở trên |
| `tests/phase2-browser-acceptance.cjs` | Thêm check-in, xác nhận thông báo check-in thành công và kiểm tra phân công không trả lỗi nghiệp vụ |
| `tests/phase3-browser-acceptance.cjs` | Thêm check-in và kiểm tra kết quả phân công trước khi tìm hành trình/xuất kho |
| `README.md` | Link hướng dẫn Render |
| `docs/render-deploy.md` | Mới: cách đặt môi trường, cấu hình dịch vụ, kiểm tra container và các điều kiện an toàn trước deploy |
| `docs/verification/render-readiness-2026-12-12.md` | Báo cáo này |

`docs/verification/main-merge-audit-2026-12-12.md` đã tồn tại dưới dạng untracked từ lượt kiểm tra trước; giữ nguyên, không ghi đè. `Program.cs`, controller/service nghiệp vụ, entity, migration, tài khoản và file local `appsettings.Production.json` không sửa.

## Lỗi đã sửa và cách kiểm chứng

### Production config đi vào publish

Trước sửa, publish local chứa `appsettings.Production.json` có SQL password dù Git ignore. Đã loại file khỏi project Content/None; giữ nguyên file local và mật khẩu. `.dockerignore` chặn file này từ context, cùng `.git`, `.env`, key, backup và chứng từ runtime. Docker build chỉ copy kết quả publish vào final image, có assertion `/out/appsettings.Production.json` không tồn tại.

Publish kiểm chứng vào thư mục mới `obj/render-readiness-publish`: `SDMS.dll` tồn tại, `appsettings.Production.json` không tồn tại, connection trong base JSON rỗng. Không tái sử dụng output cũ đã chứa secret: exclusion không tự dọn file có sẵn trong các thư mục publish cũ. Các output kiểm tra trong `obj` đều bị Git ignore và không nằm trong Docker context.

### Connection runtime

Base JSON không còn mặc định SQL Express. Docker loại cả config Development; runtime Production dùng secret `ConnectionStrings__DefaultConnection`. Giữ nguyên Development local và launch profiles để Visual Studio tiếp tục hoạt động như trước. Không ghi credential mẫu vào Dockerfile, tài liệu hoặc build args.

Smoke test từ đúng thư mục publish, môi trường Production, không có connection environment: trả thông báo yêu cầu cấu hình `ConnectionStrings__DefaultConnection` trước truy cập SQL. Lần thử trong sandbox timeout, lần chạy ngoài sandbox đã đạt; không coi timeout sandbox là lỗi nghiệp vụ.

### Docker

- `mcr.microsoft.com/dotnet/sdk:10.0` restore/publish Release; `mcr.microsoft.com/dotnet/aspnet:10.0.16` là final stage.
- Registry HEAD cho cả hai tag trả HTTP 200. Đây là kiểm tra tag tồn tại, không thay cho build/run image.
- `CMD` dùng `exec dotnet SDMS.dll --urls "http://0.0.0.0:${PORT:-8080}"`; dùng `PORT` Render cấp, fallback 8080 ngoài Render. Không cần launchSettings trong container.
- Final image chạy user app; thư mục `App_Data/cod-proofs` và `wwwroot/uploads` được tạo có quyền ghi tương ứng. Mount persistent storage vẫn cần cấu hình quyền riêng.
- Không chạy EF migration hoặc bootstrap Admin trong Dockerfile/startup.

### E2E phase2/phase3

Fixture ban đầu tạo ca được phân công nhưng chưa có giờ vào. Source nghiệp vụ yêu cầu check-in trước khi nhận phân công; script cũ bỏ qua bước đó nên không có hành trình và timeout ở bước xuất kho. Đã gọi endpoint check-in bằng Shipper thật và CSRF thật, kiểm tra thông báo thành công. Sau phân công, script kiểm lỗi nghiệp vụ ngay thay vì chỉ tin HTTP 200.

Không bỏ validation ca, kho/tuyến, kiểm định, tăng phí cần Customer duyệt, số kiện, hoàn kho hoặc phân quyền. E2E sau sửa chạy qua đầy đủ các luồng đã bị chặn ở script cũ.

## Kết quả trước và sau

| Kiểm tra | Trước — audit 0dfb488 | Sau sửa |
| --- | --- | --- |
| Build Release | Đạt, 0 lỗi/cảnh báo | Đạt, 0 lỗi/cảnh báo |
| Toàn bộ .NET/SQL Server | 215/215, không bỏ qua | 215/215, không bỏ qua |
| JavaScript | 4/4 bộ đạt | 4/4 bộ đạt |
| Chrome phase1 | Đạt | Đạt |
| Chrome phase2 | Timeout sau phân công, thiếu check-in | Đạt toàn bộ |
| Chrome phase3 | Timeout sau phân công, thiếu check-in | Đạt toàn bộ |
| Chrome phase4 | Đạt | Đạt |
| Production config trong publish | Có, chứa SQL password | Không có trong output mới |
| Production thiếu environment secret | Chưa kiểm chứng | Từ chối startup đúng thông báo |
| Dockerfile/ignore | Hai file `.txt` rỗng | Đúng tên, có nội dung; static/JSON/PORT checks đạt |
| Build/run Docker | Daemon không chạy | Chưa chạy — daemon vẫn không khả dụng |
| Credential lịch sử | Có | Vẫn có; không tự đổi password/rewrite Git |

Lệnh đã chạy:

```powershell
dotnet build SDMS.csproj -c Release --no-restore -p:UseAppHost=false --verbosity minimal
$env:SDMS_SQL_TEST_SERVER='.\SQLEXPRESS'
dotnet test tests/SDMS.Tests/SDMS.Tests.csproj -c Release --no-restore -p:UseAppHost=false --logger 'console;verbosity=minimal'
node --test tests/customer-report.test.cjs tests/frontend-safety.test.cjs tests/shipping-estimate.test.cjs tests/shipper-quick-update.test.cjs
dotnet publish SDMS.csproj -c Release --no-build --no-restore -p:UseAppHost=false -o obj/render-readiness-publish
```

Chrome dùng cả 4 script `tests/phaseN-browser-acceptance.cjs`, đăng nhập thật và database fixture biệt lập. Bản chạy trong `obj/render-readiness` chỉ đổi đường dẫn ghi artifacts để không ghi đè báo cáo/ảnh cũ; hành vi và assertion giữ nguyên source test hiện tại. Phase2/phase3 được kiểm lại sau khi siết assertion xác nhận check-in. Các lần chạy fixture riêng đều đạt, không cộng lặp vào tổng 215 test.

| Phase | Database kết quả cuối | Kết quả |
| --- | --- | --- |
| 1 | `SDMS_Acceptance_c87fbd09eb` | Đăng nhập/điều hướng 3 Role, URL trái quyền, tạo đơn, Admin nhập/xuất, Shipper nhận/giao, liên kho; đạt |
| 2 | `SDMS_Acceptance_8013a90998` | Kiểm định, cân/phí server, duyệt/từ chối phí, tạm giữ, từ chối nhận, thu hồi xuất, trả tại quầy, giảm phí, phân loại và mobile; đạt |
| 3 | `SDMS_Acceptance_54a7c9c5e0` | Thiếu kiện/chặn xuất phát, nhận chưa đi rồi hoàn nhập, 3 lần giao thất bại/giao lại, hoàn người gửi, đóng đợt/chốt ca và mobile; đạt |
| 4 | `SDMS_Acceptance_a64c1f2fb0` | COD thực thu, thiếu/thừa, kê khai gộp/một phần, thực nhận, đối soát, trả Customer, chống lặp/vượt số dư và quyền sở hữu; đạt |

Cả 4 kết quả có `passed: true`, `pageErrors: []`; log/ảnh/result lưu trong `obj/render-readiness`. Không commit fixture có mật khẩu hoặc chứng từ runtime.

## Phạm vi credential trong Git history

- Quét lại 295 text blob reachable từ `origin/main`; tìm thấy SQL credential ở `appsettings.json:10`, blob `f4849e35c8b0`. Không đưa giá trị password, server, username hoặc connection bí mật vào báo cáo.
- Introduce/change mốc `597cf67`; file được làm sạch ở `3d8ff3d`.
- Bảy snapshot commit còn chứa đúng blob đó: `597cf67e`, `9f4c4ee2`, `99e76679`, `ce8fcbfe`, `bc26db29`, `ddaa1610`, `4acb9e18`.
- Remote refs đã fetch chứa commit nguồn trong lịch sử: `origin/main`, `origin/vy`, `origin/Trần-Như-Bình`; `origin/HEAD` trỏ main. Xóa credential ở HEAD chưa xóa được lịch sử, clone hoặc bản sao đã tải.
- Quét connection có password trong tracked source hiện tại: không tìm thấy. File production local vẫn tồn tại và bị Git ignore. Đây là quét theo mẫu text, không phải chứng nhận loại trừ mọi loại secret/ảnh/entropy.
- Chưa biết credential lịch sử đã bị thu hồi hay còn hiệu lực; không thử đăng nhập SQL bằng credential đó. Chủ tài khoản phải xác minh/thu hồi/đổi ở nhà cung cấp trước deploy. Không tự sửa secret hoặc force push lịch sử.

## Vấn đề còn tồn tại và readiness

1. **Bảo mật cần xử lý ngoài source:** credential đã lộ chưa được xác nhận thu hồi. Không thể đánh dấu tiêu chí “không còn bí mật trong Git history” là đạt.
2. **Container chưa kiểm chứng thực thi:** Docker CLI có nhưng daemon báo không có `docker_engine`; cần `docker build`/`docker run` trên máy có daemon/Linux rồi smoke test image. Kiểm tra tag/JSON/static không thay thế bước này.
3. **Database đích:** chưa kiểm tra network, firewall, TLS, quyền SQL hoặc schema trên Render/production. Không tự migrate. Source vẫn yêu cầu SQL Server, không đổi kiến trúc/provider.
4. **Proxy và HTTPS:** giữ trust policy hiện tại, chỉ cấu hình loopback. Cần xác định ingress thực tế của Render và kiểm thử redirect/cookie/HTTPS; không tự tin mọi forwarded header.
5. **Dữ liệu file và cookie:** cần persistent storage/backup cho chứng từ/upload và nơi lưu Data Protection keys bền vững. Chưa thay cơ chế file hoặc key của ứng dụng ở lượt này; chưa xác minh mount dịch vụ Render.
6. **Cảnh báo cũ:** HTTP local có warning không tìm được HTTPS redirect port; một số truy vấn EF nhiều collection có warning hiệu năng. Không có page error trong E2E; chưa kiểm thử tải hoặc giải quyết cảnh báo ngoài phạm vi.

**Đánh giá:** hoàn thành các sửa source được yêu cầu và kiểm thử local; có thể đưa thay đổi ra review. Chưa nên nghiệm thu production trước khi xử lý credential và hoàn tất kiểm chứng container/hạ tầng nêu trên. Không triển khai lên Render, không commit/push khi chưa có xác nhận của người dùng.

Tham khảo: [Render Docker](https://render.com/docs/docker), [Render Web Services](https://render.com/docs/web-services), [hướng dẫn triển khai của dự án](../render-deploy.md).
