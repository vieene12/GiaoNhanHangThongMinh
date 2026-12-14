# Đối chiếu Somee migration 22 với SDMS migration 26

Ngày kiểm tra: 12/12/2026. **Kết luận: cần xử lý và nghiệm thu thêm trước khi triển khai Render; chưa thể xác nhận áp dụng an toàn trên Somee.**

## Phạm vi và bằng chứng

- Đã đọc toàn bộ Up/Down của bốn migration 23–26, model tại migration 22, cấu hình model hiện tại, Program/DatabaseSchemaGuard, phần liên quan của CodLedgerService và tài liệu TOBE/verification Phase 1–4.
- Source có đúng 26 file migration (không tính Designer/snapshot). Mốc Somee có 22 migration, cuối `20261203092534_AddTransferStageDiscrepancies`, là thông tin người dùng cung cấp, **chưa xác minh trực tiếp**. Không suy ra schema thực tế chỉ từ số dòng history: có thể tồn tại schema drift.
- Không kết nối production hoặc database local; không chạy Update-Database, database update, Migrate, seed, ứng dụng web hoặc bộ integration test có ghi database. Không đọc/in connection string hay mật khẩu. Không sửa source, dependency, cấu hình; không commit/push. Build chỉ tạo lại bin/obj.
- `dotnet build SDMS.csproj --no-restore --verbosity quiet`: thành công, 0 warning, 0 error.
- Sinh script bằng EF offline, cấu hình tiến trình dùng endpoint giả `127.0.0.1:1` và database giả, không dùng cấu hình production. Tool toàn cục 10.0.8 có cảnh báo thấp hơn runtime/provider 10.0.16; không nâng tool hoặc dependency. SQL sinh ra ghi ProductVersion 10.0.16.
- Hai file SQL đi kèm **chỉ được tạo, chưa thực thi**: [migration](somee-22-to-26.preview.sql) và [preflight chỉ đọc](somee-preflight.readonly.sql). File migration cuối là script thường cho đúng mốc 22, không phải idempotent và không được chạy lại từ đầu khi đã áp dụng một phần.

## Thứ tự và phạm vi schema

| Thứ tự | Migration | Thay đổi chính |
|---|---|---|
| 23 / Phase 1 | `20261207063047_MergeShipperRolesAndSeparateDeliveryHandover` | 6 cột trên 4 bảng cũ; bảng archive 5 cột; thay index hành trình; thêm 2 index, 2 FK |
| 24 / Phase 2 | `20261207075150_AddWarehouseInspectionAndFeeApproval` | 16 cột trên 4 bảng cũ; 1 cột đổi nullable; bảng kiểm định 17 cột; thay index tồn; thêm 5 index; thay CHECK xuất kho; thêm 5 FK và tạo lại 1 FK |
| 25 / Phase 3 | `20261208074418_CompleteDeliveryShiftOperations` | 26 cột trên 5 bảng cũ; bảng bàn giao 20 cột; 11 index, 11 FK |
| 26 / Phase 4 | `20261210035421_CompleteCodFinancialLedger` | 5 cột ThanhToan; 2 bảng mới tổng 21 cột; 6 index, 5 FK |

Phải giữ thứ tự **22 → 23 → 24 → 25 → 26**. Phase 2 dùng luồng xuất/nhận và ba Role Phase 1; Phase 3 dùng kiểm định/phí Phase 2 và rowversion/nhận hàng Phase 1; Phase 4 dùng giao hàng/ca/đợt Phase 3. Một số câu DDL có thể độc lập về cú pháp, nhưng không được dùng điều đó để bỏ migration hoặc chỉ thêm cột thủ công. History và toàn bộ schema phải cùng khớp model hiện tại.

Tổng: **5 bảng mới, 53 cột thêm vào bảng cũ, 63 cột trên bảng mới, 1 cột đổi nullable; 26 lệnh CREATE INDEX (2 lệnh thay index cũ), 2 lệnh DROP INDEX; 24 lệnh tạo FK (1 tạo lại FK cũ), 1 DROP FK; 5 PK mới; 1 CHECK được thay thế**. Không DROP TABLE, DROP COLUMN, đổi tên hoặc thu hẹp kiểu cột. Các định nghĩa chính xác của từng cột/index/FK/PK nằm trong phụ lục DDL cuối báo cáo, trích từ script sinh bằng provider hiện tại.

### Những định nghĩa cũ được thay

1. `HanhTrinhDonHang.IX_HanhTrinhDonHang_MaDonHang`: unique trên MaDonHang, bộ lọc cũ gồm `Chờ shipper lấy`, `Chờ shipper lấy hàng`, `Đã nhận hàng`, `Đang giao`; thay bằng cùng bộ lọc cộng `Chờ Admin xuất kho`. Trùng giữa trạng thái mới và các trạng thái cũ có thể làm CREATE INDEX thất bại **trước khi** SQL chuyển Role chạy.
2. `TonKho.IX_TonKho_MaDonHang`: unique trên MaDonHang, lọc cũ `TrangThai = N'Trong kho'`; thay bằng `IN (N'Trong kho', N'Tạm giữ')`. Dữ liệu có hai tồn tạm giữ, hoặc một trong kho và một tạm giữ cùng đơn, sẽ chặn migration.
3. `NhatKyHeThong.MaNhanVien`: nvarchar(20) NOT NULL → NULL, không đổi độ dài/kiểu. FK `FK_NhatKyHeThong_NhanVien_MaNhanVien` cũ CASCADE được drop rồi tạo lại mặc định NO ACTION; tránh xóa dây chuyền audit. Index MaNhanVien cũ được giữ. Cột UserId/FK mới nullable, không backfill audit cũ.
4. `XuatKho.CK_XuatKho_MotLoaiHanhTrinh`: cũ yêu cầu đúng một trong MaHanhTrinh/MaLenhChuyen có giá trị. Mới cho phép thêm trường hợp cả hai NULL khi TrangThai=`Trả người gửi tại kho`. Không cho phép cả hai cùng có giá trị. Đây là nới điều kiện, không xóa dữ liệu; vẫn phải xác minh constraint cũ thực sự tồn tại và được tin cậy.
5. Default constraint mới do SQL Server tự đặt tên: `DonHang.PhienBanPhi=0`, `HanhTrinhDonHang.LoaiNhiemVu=N'GiaoKhach'`, `DonHang.MienPhiHoan=0`, `DonHang.SoLanGiaoKhach=0`, `ThanhToan.CodRevision=0`. Không thể nêu tên vật lý trước khi tạo; migration không chỉ định tên. RowVersion do SQL Server sinh, SQL không tạo DEFAULT byte rỗng dù C# scaffold có defaultValue.

Không có FK cho `KiemDinhHang.MaPhanLoaiHang`, `DotGiaoHang.MaNguoiDong` hoặc constraint số tiền không âm trong bốn migration này. Không coi tên cột giống mã tham chiếu là đã có FK. Các FK mới khai báo Restrict được provider dịch thành ON DELETE NO ACTION; FK nhật ký tạo lại bỏ mệnh đề ON DELETE, cũng mặc định NO ACTION. Không thêm đường cascade mới.

## Chuyển dữ liệu, nguy cơ và dữ liệu phải kiểm tra

### Phase 1: thay đổi phân quyền có chủ đích

- Chặn Role ngoài ADMIN/CUSTOMER/SHIPPER/WAREHOUSESHIPPER/INTERWAREHOUSESHIPPER/WAREHOUSESTAFF; chặn một user vừa thuộc nhóm Shipper vừa Admin/Customer; chặn chức vụ và membership không khớp; chặn hành trình chờ nhận cũ đã có phiếu xuất hoặc đơn chưa ở `Đã phân công`.
- Archive **tất cả** Role, membership, role claim; archive chức vụ nhân viên trong nhóm Shipper và trạng thái/ThoiGianTiepNhan của các hành trình chờ nhận cũ. JSON giữ giá trị cần đối chiếu nhưng không phải full backup, không có mã tự phục hồi.
- Tạo SHIPPER nếu thiếu; thêm membership hợp nhất có NOT EXISTS chống trùng; **DELETE** membership/claim/Role thuộc ba Role cũ; đổi ChucVu cũ sang Shipper; đổi SecurityStamp và ConcurrencyStamp của các user nhóm Shipper; đổi hai trạng thái chờ nhận cũ sang `Chờ Admin xuất kho`; tạo ADMIN/CUSTOMER nếu thiếu, không tự gán user vào Admin.
- **Nguy cơ mất ngữ nghĩa quyền:** claim Role cũ chỉ được archive, không chuyển sang claim SHIPPER. Kho/điều phối chuyển sang Admin theo Phase 1; người trước đây là WarehouseStaff sẽ thành Shipper, không còn làm kho. Phải duyệt danh sách người làm kho và Admin thực tế trước cutover; không tự nâng quyền để vượt guard.
- ID user/nhân viên, username/password hash và các bảng đơn/tồn/chứng từ/tiền cũ không bị SQL này xóa. Stamp cũ không được archive; phiên Shipper sẽ hết hiệu lực, không khôi phục phiên bằng archive.
- Guard dùng NOT IN nên **NULL không bị bắt đầy đủ**: Role chuẩn hóa NULL, ChucVu NULL; nhân viên UserId NULL được bỏ qua đối chiếu nhưng vẫn có thể đổi chức vụ. User Shipper không có hồ sơ NhanVien cũng không bị guard từ chối. Phải kiểm riêng các trường hợp này. Mã cố định `SDMS_ROLE_SHIPPER/ADMIN/CUSTOMER` có thể đụng PK nếu đã dùng cho Role khác.
- SoKienThucNhan/ThoiGianNhanHang cũ vẫn NULL; không tự giả định đủ kiện hay giờ nhận. Đơn đang vận hành phải được kiểm đếm/đối chiếu chứng từ theo luồng hiện tại trước khi tiếp tục giao.

### Phase 2: kiểm định và phí

- Chèn nếu thiếu 7 mã NhomHang: XL_THUONG, XL_DEVO, XL_LONG, XL_CONGKENH, XL_GIATRI, XL_BAOQUAN, XL_CAM. Không UPDATE nhóm đã có cùng mã, nên phải đối chiếu ý nghĩa nếu mã đã được sử dụng khác.
- Không tự điền phí chính thức/tạm tính, cân, phân loại, quyết định phí hay hồ sơ kiểm định cho đơn cũ; PhienBanPhi=0. Phí lịch sử giữ nguyên. Migration thành công không có nghĩa mọi đơn cũ đủ điều kiện xuất/giao theo runtime mới.
- Không xóa dữ liệu nghiệp vụ. Nguy cơ gián đoạn chủ yếu là unique tồn mở rộng, schema drift và dữ liệu cũ chưa đủ hồ sơ. Không tự backfill phí/kiểm định bằng giả định.

### Phase 3: ca, bàn giao, lần giao

- Tất cả hành trình cũ nhận LoaiNhiemVu=`GiaoKhach`; DonHang.SoLanGiaoKhach ban đầu 0, MienPhiHoan=false. Không tự điền điểm danh, người thực nhận, ảnh, ca gia hạn, người đóng/chốt hoặc liên kết phiếu xuất gốc.
- SoLanGiaoKhach = COUNT(*) theo đơn với đúng hai trạng thái `Giao hàng thành công`, `Giao hàng thất bại`; LanGiao = ROW_NUMBER theo ThoiGianTiepNhan rồi MaHanhTrinh chỉ trong hai trạng thái đó. Đây là thứ tự suy ra từ thời gian tiếp nhận, không phải thời gian giao thực tế; cần duyệt trường hợp lịch sử thiếu/sai thời điểm hoặc đã bàn giao nhiều chặng.
- **Khoảng trống cần xử lý:** `AdminController` hiện vẫn công nhận kết quả lịch sử `Thành công`, và CodPhase4Tests có fixture này, nhưng SQL backfill không đếm nó. Nếu Somee có trạng thái đó, số lần giao có thể thiếu và giới hạn giao lại sai. Cần thống kê mọi trạng thái trên bản sao, duyệt quy tắc chuyển đổi hoặc migration tiến bổ sung riêng; không sửa lịch sử âm thầm. Cũng cần xác minh hành trình cũ thực sự đều là giao khách trước khi chấp nhận default GiaoKhach.

### Phase 4: tiền COD

- Chỉ thêm schema, **không** backfill CodExpected/CodCollected/CodJourneyId hoặc tạo chứng từ giả. CodRevision=0; RowVersion được sinh. Hai bảng sổ mới ban đầu rỗng; giá trị và nhãn ThanhToan cũ còn nguyên.
- Runtime CodLedgerService dùng CodCollected hoặc chứng từ VerifyLegacy để biết thực thu; CodExpected chưa có thì tham chiếu COD hiện tại của đơn đến lúc xác minh. Nhãn cũ `đã nộp/đã đối soát` không tự chứng minh đã nhận/trả Customer. Các bước tài chính và chốt ca có thể bị chặn cho đến khi Admin xác minh có chứng từ.
- Nếu đã thu/nộp/trả Customer thật trước cutover, cần lập bảng đối chiếu và quy trình ghi nhận lịch sử được duyệt để **không trả lại tiền lần hai**. Không dựa riêng tổng tiền hay nhãn cũ để tự tạo bút toán.

### Down của cả bốn migration

Mỗi Down chỉ có một câu `THROW 51000` yêu cầu restore verified backup hoặc forward migration; **không có lệnh đảo schema/dữ liệu**. Không thể rollback bằng EF downgrade. Archive không đủ để thay thế backup; phục hồi snapshot cũng mất mọi giao dịch phát sinh sau thời điểm backup nếu chưa đối chiếu/cứu dữ liệu đó.

## SQL Server/Somee và lỗi batch cần giải quyết

- DDL dùng SQL Server: nvarchar Unicode, datetime2, decimal, uniqueidentifier, identity, rowversion, filtered unique index, THROW và FOR JSON PATH. Cần SQL Server 2016+ cho FOR JSON; kiểm phiên bản thật, compatibility level và cùng cấu hình khi restore thử. Không có cú pháp MySQL/PostgreSQL hay yêu cầu Enterprise/ONLINE index trong script.
- Riêng **runtime EF Core 10**, UseSqlServer hiện không cấu hình UseCompatibilityLevel, nên mặc định phát SQL theo compatibility **150 (SQL Server 2019)**. Không lấy mốc 2016 của FOR JSON làm bằng chứng toàn ứng dụng chạy được trên engine/compatibility thấp hơn. Cần đối chiếu Somee với mức 150 và chạy truy vấn nghiệp vụ trên bản sao; chưa thay cấu hình provider hay compatibility database. [Microsoft: EF Core 10 UseCompatibilityLevel, mặc định 150](https://learn.microsoft.com/en-us/dotnet/api/microsoft.entityframeworkcore.infrastructure.sqlserverdbcontextoptionsbuilder.usecompatibilitylevel?view=efcore-10.0).
- **Lỗi tiềm tàng rõ từ file sinh:** script EF thường và preview idempotent Phase 3 hiện có đều thêm SoLanGiaoKhach/LanGiao rồi tham chiếu chúng trong UPDATE cùng batch, không có GO/EXEC ngăn cách. SQL Server có thể báo `Invalid column name` ở thời điểm biên dịch trước khi ALTER có hiệu lực. Bản idempotent còn có IF nhưng IF không xử lý lỗi parser này. Chưa chạy SQL nên không coi đây là lỗi đã tái hiện trên Somee. Trước khi dùng, cần chuẩn bị bản triển khai được rà soát với GO **ngay trước** khối `UPDATE d SET SoLanGiaoKhach...` (giữ cùng connection và transaction), hoặc EXEC cho khối SQL đó; chạy thử đầy đủ trên bản sao. File preview được giữ nguyên output EF để chỉ ra vấn đề, **không phải script đã nghiệm thu để chạy production**. Không sửa migration/source trong lần kiểm tra này. [Microsoft: custom migration SQL và lỗi parser idempotent](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/operations).
- Filtered index yêu cầu ANSI_NULLS, ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, CONCAT_NULL_YIELDS_NULL, QUOTED_IDENTIFIER ON; NUMERIC_ROUNDABORT OFF. Cần thiết lập trên session áp dụng đã duyệt, không mặc định tin panel Somee. [Microsoft: required SET options](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-index-transact-sql#required-set-options-for-filtered-indexes).
- GO là batch separator của client, không phải T-SQL; phải dùng client hiểu GO và giữ cùng connection xuyên batch (SSMS/sqlcmd hoặc công cụ đã chứng minh tương đương). Chưa xác minh panel Run scripts Somee đáp ứng điều này, quyền DDL/DML, timeout, hạn mức database/log/tempdb hay engine cụ thể của tài khoản.
- Script có **4 transaction riêng**, mỗi migration ghi history rồi COMMIT; không atomic toàn bộ 4 bước. Lỗi bước sau có thể để lại bước trước đã commit. Preview không tự dừng toàn client/rollback mọi trường hợp lỗi. Khi chuẩn bị chạy thật phải có fail-fast, XACT_ABORT ON, xử lý transaction mở và kiểm history sau lỗi; không tiếp tục các batch sau lỗi hoặc chạy lại toàn file thường.
- ALTER thêm rowversion/default và xây index có thể khóa bảng, tăng log, cần thời gian và dung lượng. Role archive chứa membership/claim/nhân viên: phải hạn chế quyền đọc archive và bảo vệ backup. Không có cơ chế khử định danh trong migration.
- Render Linux kết nối SQL Server bằng secret runtime, phải kiểm đường mạng/TLS và storage chứng từ. DatabaseSchemaGuard chỉ kiểm history pending, không xác minh mọi cột/constraint thực tế, và không tự migrate.

## Đối chiếu tài liệu nghiệp vụ và verification

| Tài liệu | Kết quả đối chiếu |
|---|---|
| TOBE, phase1-report, phase1-acceptance | Khớp ba Role, Admin xuất/Shipper nhận, archive quyền, thu hồi bằng nhập bù, giữ chứng từ/người xuất, không nâng Shipper thành Admin; backup/restore và không Down |
| phase1-migration.preview.sql | Cùng DDL và chuyển dữ liệu với source; ProductVersion preview cũ 10.0.8, file sinh mới 10.0.16 do runtime hiện tại |
| phase2-report/preview | Khớp kiểm định, phí nullable không backfill, 7 nhóm và unique tồn Trong kho/Tạm giữ |
| phase3-report/preview | Khớp ca/bàn giao, không giả ảnh/người/giờ; tuyên bố suy ra kết quả lịch sử cần bổ sung giới hạn trạng thái `Thành công` và rủi ro batch script |
| phase4-report/preview | Khớp giữ nguyên COD lịch sử, không tự suy ra đã thu/nộp/trả, chứng từ và phân bổ riêng, Down chặn |
| fix-schema-2026-12-11, render-deploy | Khớp guard chặn schema cũ trước seed; schema cần sẵn sàng trước chạy Render; không migrate trong startup/container |

Tài liệu Phase 1 ghi SQL fixture, restore thử local và E2E đạt (báo cáo đầu 159 test, nghiệm thu sau 160); Phase 2 ghi 179, Phase 3 ghi 192, fix-schema ghi 209. Đây là **bằng chứng lịch sử**, chưa chạy lại hôm nay và không chứng minh dữ liệu Somee sạch. Nghiệm thu Phase 1 nói rõ bản nguồn local lúc đó không có dữ liệu nghiệp vụ; fixture không thay thế bản sao Somee có dữ liệu thật. Preview không đồng nghĩa script đã được chạy theo đúng cách trên Somee.

## Quy trình backup và triển khai đề xuất (chưa thực hiện)

1. Chủ database xác nhận đích, đủ chính xác 22 MigrationId theo source, không chỉ COUNT=22; kiểm schema thực tế so với Designer migration 22, đặc biệt ba index, CHECK xuất và FK nhật ký. Chạy preflight trên bản sao trước; đọc và duyệt mọi kết quả khác 0. Không sửa/xóa dữ liệu để chỉ vượt guard.
2. Từ Somee Control Panel → MS SQL → Backup, tạo full .bak, tải bản sao ra nơi an toàn và lưu thời điểm/SHA-256. Somee có hướng dẫn backup/download chính thức; tính năng và quyền cụ thể vẫn phải xác nhận với gói đang dùng. Nếu có quyền SQL phù hợp, dùng COPY_ONLY/CHECKSUM; không giả định shared hosting cho phép ghi đường dẫn filesystem tùy ý. [Somee backup](https://www.somee.com/Doka/Help/Article/74/How_to_Backup_Your_MS_SQL_Database).
3. RESTORE VERIFYONLY (với CHECKSUM nếu backup có checksum) và **restore thử** sang database tách biệt cùng phiên bản hoặc mới hơn; chạy CHECKDB trên bản sao. VERIFYONLY không thay thế restore thật và kiểm toàn vẹn. Một .bak không được restore xuống SQL Server cũ hơn; Somee còn giới hạn cấu trúc file restore, cần theo hướng dẫn của nhà cung cấp. [Somee restore](https://somee.com/DOKA/Help/Article/75/Restore_database).
4. Backup đồng bộ file upload/ảnh bằng chứng và `App_Data/cod-proofs`, cùng ASP.NET Data Protection keys nếu cần giữ phiên. Chuẩn bị storage bền vững trên Render và cách khôi phục. Backup SQL không chứa những file này; không đưa backup/secret vào Git.
5. Trên bản sao, giải quyết rủi ro batch nêu trên trong artifact triển khai, kiểm SET options/client GO/fail-fast, chạy preflight, áp dụng đủ bốn migration theo thứ tự và đo thời gian/dung lượng. Xác nhận history đúng 26, constraint enabled/trusted, DBCC CHECKCONSTRAINTS; so số dòng và dữ liệu đơn/tồn/hành trình/xuất/nhập/COD, ID và password hash giữ nguyên (so sánh kín, không xuất hash). Các thay đổi quyền/stamp/nhóm/lần giao phải đúng danh sách được duyệt.
6. Nghiệm thu runtime mới trên bản sao: Admin/Customer/Shipper đăng nhập và quyền URL/POST; Admin kho xuất → Shipper nhận; thu hồi/hoàn nhập; liên kho; kiểm định và Customer duyệt phí; giao lại/bàn giao/ca; COD VerifyLegacy, nộp, đối soát và trả Customer có chứng từ. Đặc biệt ca/đơn đang chạy và tiền đã thanh toán trước đây. Không chạy bộ test ghi dữ liệu vào Somee production.
7. Chỉ sau nghiệm thu, người vận hành được ủy quyền mở maintenance, dừng toàn bộ writer/ứng dụng cũ, backup mới và xác minh không phát sinh dữ liệu sau snapshot; áp dụng artifact đã duyệt bằng một phiên kiểm soát. Không chạy source cũ song song sau đổi Role. Nếu lỗi: dừng ngay, kiểm transaction/history; chọn tiếp tục từ mốc đã commit bằng script đúng phạm vi hoặc restore có kiểm soát. Không dùng Down, không tự đánh dấu migration đã áp dụng.
8. Chỉ khởi động Render sau khi DB đủ schema, secret/TLS/network và file storage được nghiệm thu. Smoke test và theo dõi log, hàng tồn/tiền; chỉ mở lại ghi khi đạt. Nếu restore cần dừng ghi và đối chiếu giao dịch sau backup để tránh mất dữ liệu.

## Điều kiện chấp nhận cuối

**Chưa đủ điều kiện áp dụng trực tiếp rồi triển khai Render.** Cần: backup restore thử thành công; preflight dữ liệu Somee trên bản sao đạt; kiểm schema/engine/quyền/quota/client; giải quyết batch SQL Phase 3; duyệt quyền kho sau hợp nhất, kết quả giao cũ và quy trình xác minh COD/tiền đã trả. Nếu các bước này đạt, không thấy DDL DROP bảng/cột bắt buộc mất dữ liệu, nhưng chuyển quyền/claim và nghiệp vụ cũ vẫn là thay đổi cần cutover có kiểm soát.

Không kiểm tra dữ liệu, kết nối hoặc hành vi production; không chạy SQL/test database hôm nay. Rủi ro còn lại: dữ liệu thực, lỗi batch chưa chạy thử, schema drift và phục hồi làm mất giao dịch sau snapshot.

## Phụ lục: DDL chính xác của bốn migration

Các block dưới giữ nguyên định nghĩa SQL từ provider, gồm đầy đủ cột, nullable/default, index/filter, PK, FK và CHECK. Đây là danh mục để rà soát, không phải bản SQL triển khai độc lập.

### 20261207063047_MergeShipperRolesAndSeparateDeliveryHandover

```sql
DROP INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang];

ALTER TABLE [NhapKho] ADD [MaHanhTrinhThuHoi] nvarchar(20) NULL;

ALTER TABLE [LenhChuyenKho] ADD [MaPhanCongCa] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [RowVersion] rowversion NOT NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [SoKienThucNhan] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianNhanHang] datetime2 NULL;

ALTER TABLE [DotGiaoHang] ADD [RowVersion] rowversion NOT NULL;

CREATE TABLE [LuuTruChuyenDoiVaiTro] (
    [Id] bigint NOT NULL IDENTITY,
    [LoaiDuLieu] nvarchar(30) NOT NULL,
    [KhoaDuLieu] nvarchar(1000) NOT NULL,
    [DuLieuJson] nvarchar(max) NOT NULL,
    [ThoiGian] datetime2 NOT NULL,
    CONSTRAINT [PK_LuuTruChuyenDoiVaiTro] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_NhapKho_MaHanhTrinhThuHoi] ON [NhapKho] ([MaHanhTrinhThuHoi]) WHERE [MaHanhTrinhThuHoi] IS NOT NULL;

CREATE INDEX [IX_LenhChuyenKho_MaPhanCongCa] ON [LenhChuyenKho] ([MaPhanCongCa]);

CREATE UNIQUE INDEX [IX_HanhTrinhDonHang_MaDonHang] ON [HanhTrinhDonHang] ([MaDonHang]) WHERE [TrangThai] IN (N'Chờ Admin xuất kho', N'Chờ shipper lấy', N'Chờ shipper lấy hàng', N'Đã nhận hàng', N'Đang giao');

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [FK_LenhChuyenKho_PhanCongCa_MaPhanCongCa] FOREIGN KEY ([MaPhanCongCa]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION;

ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_HanhTrinhDonHang_MaHanhTrinhThuHoi] FOREIGN KEY ([MaHanhTrinhThuHoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
```

### 20261207075150_AddWarehouseInspectionAndFeeApproval

```sql
ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien];

ALTER TABLE [XuatKho] DROP CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh];

DROP INDEX [IX_TonKho_MaDonHang] ON [TonKho];

ALTER TABLE [XuatKho] ADD [GhiChu] nvarchar(500) NULL;

DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[NhatKyHeThong]') AND [c].[name] = N'MaNhanVien');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [NhatKyHeThong] DROP CONSTRAINT ' + @var + ';');

ALTER TABLE [NhatKyHeThong] ALTER COLUMN [MaNhanVien] nvarchar(20) NULL;

ALTER TABLE [NhatKyHeThong] ADD [UserId] nvarchar(450) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LyDoTuChoiNhan] nvarchar(255) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [SoKienTuChoiNhan] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [ThoiGianTuChoiNhan] datetime2 NULL;

ALTER TABLE [DonHang] ADD [CanCuTinhPhi] nvarchar(2000) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongKhaiBao] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongThucTe] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [KhoiLuongTinhCuoc] decimal(10,2) NULL;

ALTER TABLE [DonHang] ADD [LuuYXuLy] nvarchar(500) NULL;

ALTER TABLE [DonHang] ADD [MaPhanLoaiHang] nvarchar(20) NULL;

ALTER TABLE [DonHang] ADD [PhiChinhThuc] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [PhiTamTinh] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [PhienBanPhi] int NOT NULL DEFAULT 0;

ALTER TABLE [DonHang] ADD [ThoiGianXacNhanPhi] datetime2 NULL;

ALTER TABLE [DonHang] ADD [TrangThaiXacNhanPhi] nvarchar(30) NULL;

CREATE TABLE [KiemDinhHang] (
    [MaKiemDinh] nvarchar(20) NOT NULL,
    [MaDonHang] nvarchar(20) NOT NULL,
    [MaNhanVien] nvarchar(20) NOT NULL,
    [MaKhoHang] nvarchar(20) NOT NULL,
    [MaPhanLoaiHang] nvarchar(20) NOT NULL,
    [SoKien] int NOT NULL,
    [KhoiLuong] decimal(10,2) NOT NULL,
    [KetQua] nvarchar(30) NOT NULL,
    [BaoBi] nvarchar(100) NOT NULL,
    [TinhTrang] nvarchar(100) NOT NULL,
    [GhiChu] nvarchar(500) NOT NULL,
    [LuuYXuLy] nvarchar(500) NOT NULL,
    [DaGiuHang] bit NOT NULL,
    [PhienBan] int NOT NULL,
    [ThoiGian] datetime2 NOT NULL,
    [PhiChinhThuc] decimal(18,2) NULL,
    [CanCuTinhPhi] nvarchar(2000) NULL,
    CONSTRAINT [PK_KiemDinhHang] PRIMARY KEY ([MaKiemDinh]),
    CONSTRAINT [FK_KiemDinhHang_DonHang_MaDonHang] FOREIGN KEY ([MaDonHang]) REFERENCES [DonHang] ([MaDonHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_KiemDinhHang_KhoHang_MaKhoHang] FOREIGN KEY ([MaKhoHang]) REFERENCES [KhoHang] ([MaKhoHang]) ON DELETE NO ACTION,
    CONSTRAINT [FK_KiemDinhHang_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);

ALTER TABLE [XuatKho] ADD CONSTRAINT [CK_XuatKho_MotLoaiHanhTrinh] CHECK (([MaHanhTrinh] IS NOT NULL AND [MaLenhChuyen] IS NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NOT NULL) OR ([MaHanhTrinh] IS NULL AND [MaLenhChuyen] IS NULL AND [TrangThai] = N'Trả người gửi tại kho'));

CREATE UNIQUE INDEX [IX_TonKho_MaDonHang] ON [TonKho] ([MaDonHang]) WHERE [TrangThai] IN (N'Trong kho', N'Tạm giữ');

CREATE INDEX [IX_NhatKyHeThong_UserId] ON [NhatKyHeThong] ([UserId]);

CREATE INDEX [IX_DonHang_MaPhanLoaiHang] ON [DonHang] ([MaPhanLoaiHang]);

CREATE UNIQUE INDEX [IX_KiemDinhHang_MaDonHang_PhienBan] ON [KiemDinhHang] ([MaDonHang], [PhienBan]);

CREATE INDEX [IX_KiemDinhHang_MaKhoHang] ON [KiemDinhHang] ([MaKhoHang]);

CREATE INDEX [IX_KiemDinhHang_MaNhanVien] ON [KiemDinhHang] ([MaNhanVien]);

ALTER TABLE [DonHang] ADD CONSTRAINT [FK_DonHang_NhomHang_MaPhanLoaiHang] FOREIGN KEY ([MaPhanLoaiHang]) REFERENCES [NhomHang] ([MaNhomHang]) ON DELETE NO ACTION;

ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NguoiDung_UserId] FOREIGN KEY ([UserId]) REFERENCES [NguoiDung] ([MaNguoiDung]) ON DELETE NO ACTION;

ALTER TABLE [NhatKyHeThong] ADD CONSTRAINT [FK_NhatKyHeThong_NhanVien_MaNhanVien] FOREIGN KEY ([MaNhanVien]) REFERENCES [NhanVien] ([MaNhanVien]);
```

### 20261208074418_CompleteDeliveryShiftOperations

```sql
ALTER TABLE [PhanCongCa] ADD [ChoPhepNhanDen] datetime2 NULL;

ALTER TABLE [PhanCongCa] ADD [CodDangGiuLucChot] decimal(18,2) NULL;

ALTER TABLE [PhanCongCa] ADD [GhiChuBanGiao] nvarchar(500) NULL;

ALTER TABLE [PhanCongCa] ADD [GioRaThucTe] datetime2 NULL;

ALTER TABLE [PhanCongCa] ADD [GioiHanKhoiLuong] decimal(10,2) NULL;

ALTER TABLE [PhanCongCa] ADD [LyDoGiaHan] nvarchar(255) NULL;

ALTER TABLE [PhanCongCa] ADD [MaNguoiChot] nvarchar(20) NULL;

ALTER TABLE [PhanCongCa] ADD [MaNguoiGiaHan] nvarchar(20) NULL;

ALTER TABLE [PhanCongCa] ADD [RowVersion] rowversion NOT NULL;

ALTER TABLE [PhanCongCa] ADD [ThoiGianChot] datetime2 NULL;

ALTER TABLE [NhapKho] ADD [MaBanGiaoNhiemVu] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LanGiao] int NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [LoaiNhiemVu] nvarchar(20) NOT NULL DEFAULT N'GiaoKhach';

ALTER TABLE [HanhTrinhDonHang] ADD [MaXuatKhoNguon] nvarchar(20) NULL;

ALTER TABLE [HanhTrinhDonHang] ADD [NguoiNhanThucTe] nvarchar(100) NULL;

ALTER TABLE [DotGiaoHang] ADD [CodDangGiuKhiDong] decimal(18,2) NULL;

ALTER TABLE [DotGiaoHang] ADD [MaNguoiDong] nvarchar(20) NULL;

ALTER TABLE [DotGiaoHang] ADD [ThoiGianXuatPhat] datetime2 NULL;

ALTER TABLE [DonHang] ADD [DiaChiHoanNguoiGui] nvarchar(255) NULL;

ALTER TABLE [DonHang] ADD [GioiHanLanGiao] int NULL;

ALTER TABLE [DonHang] ADD [LyDoHoanNguoiGui] nvarchar(255) NULL;

ALTER TABLE [DonHang] ADD [MienPhiHoan] bit NOT NULL DEFAULT CAST(0 AS bit);

ALTER TABLE [DonHang] ADD [PhiHoanNguoiGui] decimal(18,2) NULL;

ALTER TABLE [DonHang] ADD [SoDienThoaiNhanHoan] nvarchar(15) NULL;

ALTER TABLE [DonHang] ADD [SoLanGiaoKhach] int NOT NULL DEFAULT 0;

ALTER TABLE [DonHang] ADD [TenNguoiNhanHoan] nvarchar(100) NULL;

CREATE TABLE [BanGiaoNhiemVu] (
    [MaBanGiao] nvarchar(20) NOT NULL,
    [Loai] nvarchar(20) NOT NULL,
    [TrangThai] nvarchar(30) NOT NULL,
    [MaHanhTrinhNguon] nvarchar(20) NOT NULL,
    [MaShipperGiao] nvarchar(20) NOT NULL,
    [MaShipperNhan] nvarchar(20) NULL,
    [MaCaNhan] nvarchar(20) NULL,
    [MaNguoiDuyet] nvarchar(20) NULL,
    [MaNguoiNhanKho] nvarchar(20) NULL,
    [MaHanhTrinhMoi] nvarchar(20) NULL,
    [SoKienDuKien] int NOT NULL,
    [SoKienThucNhan] int NULL,
    [LyDo] nvarchar(500) NOT NULL,
    [GhiChuKiemDem] nvarchar(500) NULL,
    [ChapNhanSaiLech] bit NOT NULL,
    [ThoiGianTao] datetime2 NOT NULL,
    [ThoiGianDuyet] datetime2 NULL,
    [ThoiGianGiao] datetime2 NULL,
    [ThoiGianNhan] datetime2 NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_BanGiaoNhiemVu] PRIMARY KEY ([MaBanGiao]),
    CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhMoi] FOREIGN KEY ([MaHanhTrinhMoi]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_HanhTrinhDonHang_MaHanhTrinhNguon] FOREIGN KEY ([MaHanhTrinhNguon]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiDuyet] FOREIGN KEY ([MaNguoiDuyet]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaNguoiNhanKho] FOREIGN KEY ([MaNguoiNhanKho]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperGiao] FOREIGN KEY ([MaShipperGiao]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_NhanVien_MaShipperNhan] FOREIGN KEY ([MaShipperNhan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BanGiaoNhiemVu_PhanCongCa_MaCaNhan] FOREIGN KEY ([MaCaNhan]) REFERENCES [PhanCongCa] ([MaPhanCongCa]) ON DELETE NO ACTION
);

CREATE INDEX [IX_PhanCongCa_MaNguoiChot] ON [PhanCongCa] ([MaNguoiChot]);

CREATE INDEX [IX_PhanCongCa_MaNguoiGiaHan] ON [PhanCongCa] ([MaNguoiGiaHan]);

CREATE UNIQUE INDEX [IX_NhapKho_MaBanGiaoNhiemVu] ON [NhapKho] ([MaBanGiaoNhiemVu]) WHERE [MaBanGiaoNhiemVu] IS NOT NULL;

CREATE INDEX [IX_HanhTrinhDonHang_MaXuatKhoNguon] ON [HanhTrinhDonHang] ([MaXuatKhoNguon]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaCaNhan] ON [BanGiaoNhiemVu] ([MaCaNhan]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhMoi] ON [BanGiaoNhiemVu] ([MaHanhTrinhMoi]);

CREATE UNIQUE INDEX [IX_BanGiaoNhiemVu_MaHanhTrinhNguon] ON [BanGiaoNhiemVu] ([MaHanhTrinhNguon]) WHERE [TrangThai] IN (N'Chờ bàn giao kho', N'Đã duyệt', N'Chờ nhận');

CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiDuyet] ON [BanGiaoNhiemVu] ([MaNguoiDuyet]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaNguoiNhanKho] ON [BanGiaoNhiemVu] ([MaNguoiNhanKho]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperGiao] ON [BanGiaoNhiemVu] ([MaShipperGiao]);

CREATE INDEX [IX_BanGiaoNhiemVu_MaShipperNhan] ON [BanGiaoNhiemVu] ([MaShipperNhan]);

ALTER TABLE [HanhTrinhDonHang] ADD CONSTRAINT [FK_HanhTrinhDonHang_XuatKho_MaXuatKhoNguon] FOREIGN KEY ([MaXuatKhoNguon]) REFERENCES [XuatKho] ([MaXuatKho]) ON DELETE NO ACTION;

ALTER TABLE [NhapKho] ADD CONSTRAINT [FK_NhapKho_BanGiaoNhiemVu_MaBanGiaoNhiemVu] FOREIGN KEY ([MaBanGiaoNhiemVu]) REFERENCES [BanGiaoNhiemVu] ([MaBanGiao]) ON DELETE NO ACTION;

ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiChot] FOREIGN KEY ([MaNguoiChot]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;

ALTER TABLE [PhanCongCa] ADD CONSTRAINT [FK_PhanCongCa_NhanVien_MaNguoiGiaHan] FOREIGN KEY ([MaNguoiGiaHan]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION;
```

### 20261210035421_CompleteCodFinancialLedger

```sql
ALTER TABLE [ThanhToan] ADD [CodCollected] decimal(18,2) NULL;

ALTER TABLE [ThanhToan] ADD [CodExpected] decimal(18,2) NULL;

ALTER TABLE [ThanhToan] ADD [CodJourneyId] nvarchar(20) NULL;

ALTER TABLE [ThanhToan] ADD [CodRevision] int NOT NULL DEFAULT 0;

ALTER TABLE [ThanhToan] ADD [RowVersion] rowversion NOT NULL;

CREATE TABLE [ChungTuCOD] (
    [Id] nvarchar(20) NOT NULL,
    [RequestId] uniqueidentifier NOT NULL,
    [Fingerprint] nvarchar(64) NOT NULL,
    [Kind] nvarchar(20) NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [CreatedBy] nvarchar(20) NOT NULL,
    [ConfirmedBy] nvarchar(20) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [ConfirmedAt] datetime2 NULL,
    [Note] nvarchar(500) NOT NULL,
    [Responsible] nvarchar(255) NULL,
    [Plan] nvarchar(500) NULL,
    [Proof] nvarchar(255) NULL,
    [AllowShiftClose] bit NOT NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_ChungTuCOD] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_ChungTuCOD_NhanVien_ConfirmedBy] FOREIGN KEY ([ConfirmedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ChungTuCOD_NhanVien_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
);

CREATE TABLE [PhanBoCOD] (
    [Id] int NOT NULL IDENTITY,
    [DocumentId] nvarchar(20) NOT NULL,
    [PaymentId] nvarchar(20) NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [Actual] decimal(18,2) NULL,
    [Revision] int NOT NULL,
    CONSTRAINT [PK_PhanBoCOD] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_PhanBoCOD_ChungTuCOD_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [ChungTuCOD] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PhanBoCOD_ThanhToan_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [ThanhToan] ([MaThanhToan]) ON DELETE NO ACTION
);

CREATE INDEX [IX_ThanhToan_CodJourneyId] ON [ThanhToan] ([CodJourneyId]);

CREATE INDEX [IX_ChungTuCOD_ConfirmedBy] ON [ChungTuCOD] ([ConfirmedBy]);

CREATE INDEX [IX_ChungTuCOD_CreatedBy] ON [ChungTuCOD] ([CreatedBy]);

CREATE UNIQUE INDEX [IX_ChungTuCOD_RequestId] ON [ChungTuCOD] ([RequestId]);

CREATE UNIQUE INDEX [IX_PhanBoCOD_DocumentId_PaymentId] ON [PhanBoCOD] ([DocumentId], [PaymentId]);

CREATE INDEX [IX_PhanBoCOD_PaymentId] ON [PhanBoCOD] ([PaymentId]);

ALTER TABLE [ThanhToan] ADD CONSTRAINT [FK_ThanhToan_HanhTrinhDonHang_CodJourneyId] FOREIGN KEY ([CodJourneyId]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
```
