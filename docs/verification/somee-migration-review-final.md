# Kiểm định migration Somee 22 → 26 — SDMS

Ngày hoàn tất kiểm tra: 13/12/2026. **PASS trên fixture SQL Express riêng; BLOCKED đối với nghiệm thu bản sao dữ liệu Somee thực. Chưa đủ căn cứ cho phép áp dụng production hoặc triển khai Render.**

Không kết nối Somee, chạy migration trên database đang dùng, tạo/reset Admin thật, sửa credential/config kết nối, commit, push hoặc merge. Chỉ database mới có tên `SDMS_*_Test_*` được dùng cho kiểm thử ghi. Source/config/file đang sửa từ trước được giữ nguyên ngoài các file có tên trong mục thay đổi bên dưới.

## 1. Phạm vi và kết quả

| Hạng mục | Phân loại | Bằng chứng |
|---|---|---|
| Đọc/đối chiếu Up, Down và Designer của migration 23–26 | PASS | Kiểm tra source, các SqlOperation và so DDL source với model Designer từng bước bằng EF |
| Designer cuối, snapshot và runtime model | PASS | `SomeeMigrationReviewTests.All_designer_models_match_their_DDL_and_latest_snapshot_matches_runtime` |
| DDL preview gốc so với EF CLI sinh lại | PASS | Generator so toàn bộ block CREATE TABLE, ALTER TABLE, CREATE/DROP INDEX; không thay đổi DDL |
| Guard quyền/unique/trạng thái/thời gian | PASS trên fixture | 7 trường hợp quyền và 5 trường hợp dữ liệu bị chặn, rollback fixture, không tự sửa dữ liệu |
| Preflight chỉ đọc | PASS tĩnh và fixture | Không có lệnh ghi/EXEC; chạy hết các result set trên schema 22 |
| Script SQLCMD, rollback/resume/rerun | PASS trên fixture | Sai đích/history/schema bị chặn; lỗi phase 25 giữ commit 23/24; resume và rerun đạt |
| Build Release | PASS | 0 warning, 0 error |
| Test được chọn | PASS | 218/218, 0 lỗi, 0 bỏ qua; test script được chạy lại sau hoàn thiện kiểm tra literal và archive |
| Restore và migration trên bản sao Somee thực | BLOCKED | Chưa có backup Somee/bản sao dữ liệu thật được cung cấp và nghiệm thu |
| Quyền kho, claim cũ, trạng thái lạ, tiền COD lịch sử | NEEDS MANUAL REVIEW | Không thể quyết định từ schema hoặc nhãn trạng thái cũ |
| Somee engine/quota/quyền/TLS và Render | BLOCKED | Không kết nối production, không deploy, không smoke test Render |

PASS ở đây chỉ áp dụng đúng bằng chứng ghi trong cột cuối, không phải chứng nhận dữ liệu production sạch. Các lần thử ban đầu có lỗi fixture/kiểm tra schema đã được sửa; không dùng kết quả đó để đánh dấu đạt. Lỗi kết nối mã hóa khi chạy trong sandbox được xử lý bằng chạy test ngoài sandbox trên SQL Express local đã xác minh; không đổi encryption/config/credential ứng dụng.

## 2. Migration và DDL

Thứ tự bắt buộc: `20261203092534_AddTransferStageDiscrepancies` → bốn migration dưới. Source có đúng 26 migration. Không thêm migration 27, không đổi Designer hoặc snapshot vì thay đổi lần này là guard/DML và cách thực thi script, không đổi schema.

| Mốc | Migration | Schema và dữ liệu |
|---|---|---|
| 23 | `20261207063047_MergeShipperRolesAndSeparateDeliveryHandover` | Archive quyền; gộp ba nhóm Shipper cũ; tách Admin xuất/Shipper nhận, rowversion và liên kết nhập bù/ca liên kho |
| 24 | `20261207075150_AddWarehouseInspectionAndFeeApproval` | Kiểm định, phân loại, phí/duyệt phí, audit có UserId; unique tồn giữ; CHECK trả tại kho |
| 25 | `20261208074418_CompleteDeliveryShiftOperations` | Ca/đợt, bàn giao, giao lại/hoàn người gửi và bộ đếm lần giao |
| 26 | `20261210035421_CompleteCodFinancialLedger` | CodExpected/CodCollected/CodJourneyId/CodRevision/rowversion và ChungTuCOD/PhanBoCOD |

Từ 22 đến 26: **5 bảng mới, 53 cột thêm trên bảng cũ, 63 cột trên bảng mới, 1 cột đổi nullable; 26 CREATE INDEX, 2 DROP INDEX; 24 lần tạo FK gồm 1 tạo lại, 1 DROP FK; 5 PK mới; 1 CHECK được thay.** Không DROP TABLE/COLUMN, thu hẹp kiểu hoặc xóa chứng từ nghiệp vụ.

Danh mục từng bảng/cột/kiểu/NULL/default/index/filter/FK/CHECK nằm trong [phụ lục DDL báo cáo ban đầu](somee-migration-audit-2026-12-12.md#phụ-lục-ddl-chính-xác-của-bốn-migration), [preview gốc](somee-22-to-26.preview.sql) và [output EF CLI mới](somee-22-to-26.regenerated.sql). **Nhận định về lỗi/DML trong báo cáo ban đầu được thay thế bởi báo cáo này; phụ lục DDL vẫn khớp vì DDL không đổi.** Generator xác nhận các block DDL gốc/mới bằng nhau, không chỉ đối chiếu tên migration.

Default vật lý mới gồm PhienBanPhi=0, LoaiNhiemVu=GiaoKhach, MienPhiHoan=0, SoLanGiaoKhach=0, CodRevision=0; SQL Server tự đặt tên default constraint. Rowversion không có DEFAULT byte rỗng trong SQL. Nhật ký MaNhanVien chuyển nullable, FK từ CASCADE sang NO ACTION. Unique hành trình thêm trạng thái Chờ Admin xuất kho; unique tồn mở rộng từ Trong kho sang Trong kho/Tạm giữ. CHECK xuất cho phép thêm trả tại kho với cả hai mã hành trình/lệnh NULL.

Schema cuối đối chiếu cả entity/model cho Role archive, đơn/nhân viên/kho/tồn/nhập/xuất/hành trình/ca/đợt/kiểm định/bàn giao/ThanhToan/COD. Đã rà soát các service RoleNames, ShipperTaskAccess, WarehouseRules, DeliveryJourneyState/DeliveryTaskKind, DeliveryShiftService, DeliveryHandoverService, WarehouseInspectionService, DeliveryOperationsService, CodLedgerService cùng luồng liên quan và test. Khóa chưa được thiết kế trong model không tự được thêm: ví dụ KiemDinhHang.MaPhanLoaiHang và DotGiaoHang.MaNguoiDong không có FK mới trong chuỗi này.

## 3. Lỗi tìm thấy và source đã sửa

| File source | Sửa gì và vì sao |
|---|---|
| `Data/Migrations/20261207063047_MergeShipperRolesAndSeparateDeliveryHandover.cs` | Guard trùng hành trình trước index; bắt Role chuẩn hóa NULL/trùng, collision ID cố định, nhân viên nhóm kho/Shipper không UserId, Shipper không nhân viên, chức vụ NULL/không thuộc thiết kế hoặc Admin không có membership Admin; giữ guard quyền hỗn hợp và đơn/phiếu xuất cũ |
| `Data/Migrations/20261207075150_AddWarehouseInspectionAndFeeApproval.cs` | Guard trùng tồn Trong kho/Tạm giữ trước thay index; không xóa tồn trùng |
| `Data/Migrations/20261208074418_CompleteDeliveryShiftOperations.cs` | Chặn trạng thái lịch sử không nhận diện/thời gian tiếp nhận NULL của kết quả; bổ sung Thành công vào bộ đếm; dùng EXEC cho SQL tham chiếu cột vừa thêm |
| `tests/SDMS.Tests/Phase1SqlServerTests.cs` | Chọn SqlOperation chuyển quyền cuối thay vì giả định chỉ có một SqlOperation sau khi thêm guard đầu migration |

Mỗi Down vẫn chỉ THROW 51000, không downgrade/xóa lịch sử. Runtime service, entity, Designer, snapshot, dependency và cấu hình kết nối không bị sửa trong nhiệm vụ này.

**Chú ý migration đã áp dụng ở môi trường khác:** EF không chạy lại Up khi MigrationId đã có trong history. Sửa source 23–25 chỉ có hiệu lực khi các migration đó còn pending. Với database đã áp dụng bản cũ, không xóa history hoặc replay Up; cần duyệt archive/số lần giao và phương án forward migration riêng nếu có sai lệch. Resume trong script không chứng minh DML của bản cũ đã chạy theo guard mới.

## 4. DML và bảo toàn lịch sử

### Quyền

Trước chuyển đổi, lưu Role, Membership, RoleClaim, Employee nhóm bị ảnh hưởng và JourneyState chờ nhận. Sau đó mới tạo membership Shipper, xóa membership/claim/Role thuộc nhóm cũ, đổi chức vụ, stamp và hai trạng thái chờ nhận. Không thêm user vào Admin; tạo Role Admin nếu thiếu không đồng nghĩa tạo tài khoản Admin. ID, password/hash và hồ sơ nhân viên không bị migration viết lại ngoài chức vụ thuộc nhóm được duyệt; stamp của Shipper thay có chủ đích để yêu cầu đăng nhập lại.

Claim Role cũ được lưu archive, không tự chuyển vào Shipper; đây là chính sách ba Role Phase 1, không được dùng để ngầm nâng quyền kho. Nhân viên WarehouseStaff cũ thành Shipper, việc ai tiếp tục vận hành kho bằng Admin phải do quản trị duyệt. Guard không tự gán user cho nhân viên thiếu UserId, không sửa role hoặc chức vụ để vượt lỗi. Admin không có UserId được liệt kê trong preflight để duyệt; guard bắt buộc thiếu UserId áp dụng nhóm kho/Shipper bị chuyển đổi.

### Kiểm định/phí

Giữ nguyên tiền phí cũ; trường cân/phân loại/phí/duyệt mới chưa biết vẫn NULL, PhienBanPhi=0. Chỉ thêm 7 mã XL_* nếu thiếu, không ghi đè nhóm đã tồn tại. Preflight mới báo riêng mã phân loại đã có nhưng tên/ý nghĩa không khớp; cần duyệt trước chạy, không tự sửa nhóm để hợp thức hóa.

### Lần giao

Chỉ tính ba trạng thái có căn cứ: Giao hàng thành công, Giao hàng thất bại và Thành công. Căn cứ cho Thành công là `AdminController.GetDeliverySuccessRate` và fixture KPI trong CodPhase4Tests, không dựa vào tên tương tự. Không đổi nhãn hành trình cũ; các nhãn khác như Thất bại không được tự ánh xạ, sẽ THROW để quản trị duyệt.

SoLanGiaoKhach đếm kết quả theo đơn; LanGiao dùng ROW_NUMBER theo ThoiGianTiepNhan, sau đó MaHanhTrinh. Thời gian NULL bị chặn; hai thời gian bằng nhau có thứ tự kỹ thuật ổn định theo mã, **không chứng minh trình tự giao ngoài thực tế**. Preflight liệt kê các dòng trùng thời điểm để duyệt. Không tạo giờ nhận, ảnh, người nhận hoặc bằng chứng giả. Default GiaoKhach chỉ phù hợp thiết kế trước Phase 3; dữ liệu từng dùng hành trình cho nhiệm vụ ngoài thiết kế cần duyệt riêng.

### COD

Không backfill CodExpected/CodCollected/CodJourneyId; CodRevision=0; không tạo ChungTuCOD/PhanBoCOD từ nhãn cũ. Số tiền, trạng thái, người và thời gian ThanhToan cũ giữ nguyên. Runtime phân biệt thực thu, đang giữ, thực nhận và đã trả bằng chứng từ/phiên bản; nhãn đã thu/đã nộp/đã đối soát cũ không đủ bằng chứng.

Các khoản đã trả Customer trước cutover phải được đối chiếu chứng từ và ghi nhận theo quy trình được duyệt để tránh trả hai lần. Bản migration không quyết định thay quản trị các số thực thu/nộp/trả chưa biết. Dữ liệu thiếu chứng cứ sẽ chặn một số luồng tài chính/chốt ca cho đến khi xác minh hợp lệ.

## 5. SQL preview, SQL reviewed và batch

Hai file SQL gốc được giữ **nguyên byte**, xác nhận SHA-256:

- `somee-22-to-26.preview.sql`: `640a7d8b646b6c6f84d3fe5510df4d02fe4045f9f6fd49d91dfb97dba0891e61`.
- `somee-preflight.readonly.sql`: `68813b45e870436dbc8cd7abe12bd2a5cd1ee2a750899b626ccac1bd2efa6e9a`.

EF CLI đã sinh lại SQL từ đúng mốc 22 đến 26, Release/no-build, output `somee-22-to-26.regenerated.sql`. Quá trình design-time dùng endpoint giả trong tiến trình để tránh đọc/dùng kết nối production; không sửa file cấu hình/credential. Tool global 10.0.8 cảnh báo cũ hơn provider/runtime 10.0.16; không nâng tool/dependency. SQL sinh ra dùng ProductVersion 10.0.16, Designer cũ 10.0.8 không làm khác DDL.

**Preview và file regenerated là chứng cứ so sánh, không dùng làm script production.** Đã tái hiện lỗi 207 của phase 3 trên fixture schema 24: cột được thêm rồi bị bind trong cùng batch. Ngoài UPDATE ở Phase 3, filtered index trên cột vừa thêm ở Phase 1 cũng có thể lỗi bind nếu gộp nguyên phase thành một EXEC. Do đó chỉ thêm một GO trước UPDATE là chưa đủ cho cả bộ script.

Script reviewed được dựng từ output EF CLI và **ranh giới từng MigrationCommand do chính provider EF tạo**, không viết lại DDL/DML nghiệp vụ. Generator assert ghép các command cùng câu INSERT history bằng đúng nội dung CLI (bỏ khác biệt định dạng/tên biến default-constraint tự sinh). Mỗi command có EXEC riêng trong transaction phase, giữ nguyên biến của SqlOperation chuyển quyền trong cùng command. Không có GO hoặc biến T-SQL đi qua batch; không mất scope @Legacy/@Shippers. EXEC trong source Phase 3 vẫn cần cho các dạng script EF khác.

Các lớp bảo vệ của reviewed:

- SQLCMD `:ON ERROR EXIT`, tham số đích bắt buộc, chặn system database/session có transaction mở, compatibility dưới 150 và history không đúng prefix.
- ExpectedServer đối chiếu SERVERPROPERTY(ServerName), ExpectedDatabase đối chiếu DB_NAME; ExpectedAppliedCount=22 ở lần đầu. Resume 23–26 chỉ khi người vận hành đã xác minh commit và duyệt dữ liệu.
- Session application lock ngăn hai phiên script chạy đồng thời; **không thay thế maintenance/dừng writer của ứng dụng**.
- Schema được kiểm ở đầu và sau mỗi phase trước COMMIT: bảng, cột/kiểu/nullable/identity, PK/UQ, index/unique/filter/key, FK/xóa/độ tin cậy và CHECK; default trong Designer và default mới của source; default không mong đợi trên cột mới bị chặn. Cột/bảng/khóa thừa cũng bị báo.
- Chuẩn hóa cách SQL Server lưu CHECK IN thành OR tương đương; so định nghĩa bằng binary collation, giữ nguyên case/khoảng trắng trong literal, không làm lẫn Đang giao với Đanggiao. Test thực đã chặn khác biệt literal của filtered index.
- Bốn transaction rõ ràng; history ghi trong transaction tương ứng, log COMMITTED chỉ sau COMMIT. Một CATCH ngoài rollback transaction đang mở, nhả lock, xuất history rồi THROW; không nuốt lỗi và không chạy phase tiếp theo.
- Migration đã có history không chạy lại DDL/DML; entry schema của mốc khai báo vẫn phải đúng. Rerun ở 26 không tăng archive hay sinh chứng từ.

Giới hạn kiểm tra schema: không chứng nhận quyền SQL/login, trigger, full-text, cấu hình instance, mọi default lịch sử không được giữ trong Designer, collation nghiệp vụ hoặc các đối tượng ngoài model. Những khác biệt chưa có quy tắc tương đương được chặn để duyệt thay vì tự sửa. Kiểm tra metadata không thay thế kiểm kê dữ liệu/DBCC/restore thử. Không bật DATABASE compatibility hoặc sửa index tự động để vượt gate.

## 6. Preflight hoàn thiện

Để tuân thủ yêu cầu giữ file gốc, phần bổ sung nằm trong **`somee-preflight.reviewed.readonly.sql`**. File này chỉ SELECT/CTE/VALUES, không DECLARE, INSERT/UPDATE/DELETE/ALTER/DROP/CREATE/EXEC, SELECT INTO hoặc thao tác sửa dữ liệu.

Mỗi Finding có summary `Affected` và result set chi tiết theo khóa để duyệt: history chính xác 1–22; role NULL/lạ/trùng/collision; quyền hỗn hợp; nhân viên thiếu user/chức vụ không khớp; Shipper thiếu nhân viên; claim cũ; trùng hành trình/tồn; trạng thái lạ; thời gian NULL/trùng; phiếu xuất tham chiếu sai; hành trình đã nhận thiếu xuất; nhóm trùng hoặc ý nghĩa seed XL_* khác; COD trùng/cần bằng chứng; FK/CHECK không trusted và unique index disabled. Ngoài ra có thống kê trạng thái hành trình/COD và catalog unique index.

`Affected` đếm số dòng chi tiết, không phải chỉ số nhóm trùng. Dòng COD cần bằng chứng, claim cũ, thiếu user và trùng thời điểm có thể là NEEDS MANUAL REVIEW; không đặt quy tắc mọi thống kê phải bằng 0. History không đúng, role mâu thuẫn, trùng unique, trạng thái không nhận diện, tham chiếu sai hoặc constraint không trusted phải dừng và duyệt. Kết quả chỉ đọc không thể tự chứng nhận dữ liệu đã sạch.

Không truy xuất trường đăng nhập, token hoặc credential. Chi tiết quyền chỉ chứa ID/chức vụ/role/ClaimType, không xuất ClaimValue. Báo cáo/SQL mới được kiểm tra secret theo dạng giá trị credential, không coi tên cột Identity là một secret.

## 7. Build và kiểm thử

Build: `dotnet build SDMS.csproj -c Release --no-restore -p:UseAppHost=false --verbosity quiet` → **PASS, 0 warning, 0 error**.

Test tổng được chạy với server test cố định `.\SQLEXPRESS`, Windows Integrated Security, database GUID mới; không dùng cấu hình ứng dụng. SQL Express service đã được kiểm tra trước khi kết nối. Không drop database; fixture và database lỗi thử được giữ để kiểm tra.

Lệnh test tổng: `dotnet test tests/SDMS.Tests/SDMS.Tests.csproj -c Release --no-restore -p:UseAppHost=false --filter 'FullyQualifiedName!~Phase1CopyAcceptanceTests'`. Kết quả **218/218 PASS, 0 fail, 0 skipped**. Một test bị loại bằng filter nên không nằm trong 218 và không được coi là skipped/pass.

| Nhóm | Test/class | PASS |
|---|---|---:|
| Role/session/quyền | RoleHttpAccessTests 39, RoleInitializationTests 2, ShipperAuthorizationTests 16, AccountSessionTests 7 | 64 |
| Kho/bàn giao/liên kho | WarehousePhase2Tests 12, WarehouseTransferWorkflowTests 24, Phase1SqlServerTests 1 | 37 |
| Hành trình/ca/đợt | DeliveryBatchRulesTests 25, DeliveryConsistencyTests 6, DeliveryPhase3Tests 2, ExpiredBatchWithdrawalTests 13, OrderTrackingTests 9, PickupBatchValidationTests 10, RedispatchBatchClosureTests 7, ShiftOverlapTests 9 | 81 |
| COD | CodPhase4Tests 8, CustomerCodValidationTests 6, LegacyCodTests 10 | 24 |
| Migration mới | SomeeMigrationReviewTests 3, SomeeReviewedScriptTests 1 | 4 |
| Hồi quy khác | AdminInputEncodingTests 5, PrintLabelTests 3 | 8 |

Test mới kiểm: model diff đầy đủ; 7 guard quyền; 5 guard trùng/chức vụ NULL/trạng thái lạ/thời gian NULL; preflight chạy mọi result set; SQLCMD sai đích/history/type/filter; lỗi giữa phase, commit 23/24 và rollback 25; lỗi 207 original; resume/rerun; Thành công và thời điểm bằng nhau; đủ năm loại archive, không mất đơn/hành trình/tồn; tiền cũ không đổi và sổ mới rỗng. Các fixture giả lập schema hỏng chỉ thay đổi database test riêng rồi rollback, không thay điều kiện source để làm test đạt.

Sau khi hoàn thiện kiểm tra literal và thêm kiểm kê archive/tồn, đã chạy lại riêng test script cuối; bằng chứng tại `obj/SomeeReview/TestResults/somee-script-final.trx`. Lỗi fixture được chèn sau ALTER thêm ChoPhepNhanDen của phase 25; kiểm COL_LENGTH xác nhận cột bị rollback, history vẫn 24, rồi resume đạt 26. Test tổng tại `obj/SomeeReview/TestResults/somee-review-final.trx`; các TRX cũ là lịch sử chẩn đoán, không phải kết quả cuối.

Fingerprint artifact đã kiểm thử: reviewed SHA-256 `6d0f0936dfac1ff883e5e6194a1ff970e467a592a0be910cd64917b6078087ab`; preflight reviewed SHA-256 `1ed46561e83fac2d9a68f42074b202dd15f72c00c1006ba71e911ccc33d6d636`. Generator chạy lại tạo đúng cùng byte.

**BLOCKED/không chạy:** Phase1CopyAcceptanceTests vì nó backup/restore từ SDMS_Local_Development đang tồn tại và thêm tài khoản UI; không phù hợp yêu cầu chỉ dùng fixture độc lập. Không chạy browser E2E, tải lớn, Render hoặc bản sao dữ liệu Somee thật. Test HTTP/quyền hiện có không phải nghiệm thu đăng nhập Admin production.

## 8. Sinh lại artifacts và thử trên bản sao

Để tái tạo, tạo thư mục obj/SomeeReview, chạy test offline All_designer với biến tiến trình `SDMS_MIGRATION_REVIEW_METADATA` trỏ tới `obj/SomeeReview/schema.json`; sinh `somee-22-to-26.regenerated.sql` bằng EF CLI đúng hai mốc/Release/no-build trong môi trường design-time offline được kiểm soát; chạy `python scratch/build_somee_review.py`. Không dùng EF database update. Generator không kết nối SQL, kiểm SHA file gốc, DDL gốc/mới, command boundaries, transaction và readonly rồi mới ghi artifacts mới.

Quy trình người vận hành thử với backup Somee, **chưa được thực hiện ở đây**:

1. Tải full .bak từ panel Somee ra nơi an toàn; ghi thời điểm/SHA-256. Dùng CHECKSUM/COPY_ONLY nếu quyền/gói cho phép; không giả định có quyền ghi filesystem máy chủ. Backup đồng bộ file chứng từ/upload và khóa cần giữ. [Hướng dẫn backup Somee](https://www.somee.com/Doka/Help/Article/74/How_to_Backup_Your_MS_SQL_Database).
2. VERIFYONLY và restore thật vào database tách biệt, cùng hoặc mới hơn phiên bản nguồn, rồi CHECKDB. Không restore ngược bản backup engine mới xuống engine cũ; không restore đè production. [Hướng dẫn restore Somee](https://somee.com/DOKA/Help/Article/75/Restore_database).
3. Xác minh server/database/schema/history 22, dung lượng, compatibility, quyền và preflight. Duyệt mọi finding, kế hoạch quyền kho và số dư COD; giữ bản backup nguyên trạng.
4. Dùng SSMS SQLCMD mode hoặc sqlcmd đã xác minh, một connection suốt script. Ví dụ **chỉ cho bản sao local do bạn đã xác nhận**, thay tên placeholder bằng đúng đích bản sao:

```powershell
sqlcmd -S '.\SQLEXPRESS' -E -d 'SDMS_Somee_Restore_Copy' -b -V 11 -f 65001 -i 'docs/verification/somee-22-to-26.reviewed.sql' -v ExpectedServer='TENMAY\SQLEXPRESS' ExpectedDatabase='SDMS_Somee_Restore_Copy' ExpectedAppliedCount='22'
```

Không cung cấp credential qua command line hoặc đưa vào Git. ExpectedServer lấy từ preflight trên bản sao, không suy ra từ alias kết nối. Không dùng panel Somee Run scripts nếu chưa xác minh SQLCMD/directive, độ dài batch và cơ chế dừng lỗi.

5. Nếu lỗi, dừng, kiểm history và log COMMITTED; không chạy lại từ mốc 22 khi đã commit một phần. Chỉ resume với ExpectedAppliedCount bằng mốc thực đã xác minh sau điều tra, hoặc restore snapshot có kiểm soát. Không Down, không xóa/ghi history thủ công.
6. Đối chiếu dữ liệu và smoke test theo [checklist nghiệm thu](somee-post-migration-checklist.md). Thử restore và xử lý giao dịch sau snapshot trước khi duyệt cutover. Lưu kết quả vào nơi hạn chế truy cập.

## 9. Điều kiện trước production/Render

**NEEDS MANUAL REVIEW:** ai vận hành kho sau gộp Role; claim cũ; nhân viên chưa liên kết; trạng thái ngoài danh sách; thời điểm kết quả trùng; nhóm XL_* đã dùng; các khoản COD thu/nộp/trả trước cutover. Không tự đổi các dữ liệu này trong nhiệm vụ.

**BLOCKED:** backup/restore Somee thực, metadata/quyền/quota/TLS của tài khoản Somee, dữ liệu thật và nghiệm thu Admin gốc; hiệu năng/khóa/log trên tải thật; Render Linux/storage/network/restart. Compatibility runtime hiện dùng mặc định 150, không suy từ việc DDL có FOR JSON rằng cả ứng dụng chạy được trên SQL Server cũ hơn.

Chỉ sau khi checklist bản sao được ký duyệt mới mở maintenance, dừng writer/ứng dụng cũ, tạo backup mới, áp dụng artifact đã nghiệm thu bởi người được ủy quyền, rồi kiểm tra schema và smoke test trước mở ghi trên Render. Bốn phase không atomic toàn bộ: restore snapshot có thể làm mất giao dịch sau backup; phải đối chiếu trước khôi phục. Archive không thay thế backup hoặc quy trình ghi nhận tiền lịch sử.

## 10. File của nhiệm vụ và Git

Tạo mới:

- `docs/verification/somee-22-to-26.regenerated.sql` — output CLI để đối chiếu, không chạy trực tiếp.
- `docs/verification/somee-22-to-26.reviewed.sql` — script SQLCMD kiểm định trên fixture.
- `docs/verification/somee-preflight.reviewed.readonly.sql` — preflight mở rộng chỉ đọc.
- `docs/verification/somee-migration-review-final.md` — báo cáo này.
- `docs/verification/somee-post-migration-checklist.md` — checklist bản sao/cutover.
- `scratch/build_somee_review.py` — generator offline có self-check, không thêm dependency.
- `tests/SDMS.Tests/SomeeMigrationReviewTests.cs` và `SomeeReviewedScriptTests.cs` — kiểm thử model/guard/script.

Sửa: ba migration 23/24/25 và `tests/SDMS.Tests/Phase1SqlServerTests.cs`, đúng phạm vi mục 3. Giữ nguyên hai SQL gốc, báo cáo audit cũ, migration 26, toàn bộ Designer/snapshot, cấu hình/credential và các thay đổi người dùng đã có trong working tree.

`git diff --check` đạt; file mới kiểm readonly/secret/whitespace và generator có thể tái tạo cùng byte. Các thay đổi nhiệm vụ vẫn trong working tree, chưa commit/push/merge. Không thao tác với nhánh hoặc dữ liệu production.

Kết luận: bộ source/script đã có kiểm thử có ý nghĩa trên SQL Server độc lập; **chưa chứng nhận an toàn cho Somee production** cho đến khi hoàn thành backup/restore và nghiệm thu bản sao dữ liệu thật.
