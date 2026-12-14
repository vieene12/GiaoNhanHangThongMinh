# Nghiệm thu bản sao Somee và cutover SDMS 22 → 26

Trạng thái hiện tại: **BLOCKED với dữ liệu Somee thực**. Kiểm thử fixture local không thay thế các bước bên dưới. Người vận hành ghi người duyệt, thời điểm, tên bản sao và mã backup trong hồ sơ riêng; không ghi secret vào Git.

## Trước migration trên bản sao

- [ ] Backup full Somee được tải ra nơi an toàn, có checksum/SHA-256 và restore thử thành công. VERIFYONLY không thay thế restore thử/CHECKDB.
- [ ] Backup đồng bộ ảnh, file upload, `App_Data/cod-proofs` và khóa Data Protection cần bảo toàn.
- [ ] Bản sao tách biệt production, đúng SQL Server/version, collation, compatibility ≥150, đủ dung lượng data/log/tempdb; quyền SQLCMD và DDL đã xác minh.
- [ ] History có đúng 22 MigrationId đầu trong repository; không migration thiếu, lạ hoặc mới hơn mốc đã khai báo.
- [ ] Chạy `somee-preflight.reviewed.readonly.sql`, lưu mọi summary/detail vào nơi hạn chế truy cập. Mọi lỗi và cảnh báo đã được duyệt; không xóa bản ghi trùng, gán tài khoản hoặc sửa nghiệp vụ để vượt kiểm tra.
- [ ] Duyệt quyền kho sau hợp nhất, claim cũ sẽ chỉ lưu archive, nhân viên thiếu tài khoản/hồ sơ, trạng thái lịch sử lạ, thứ tự lần giao có thời điểm trùng và phân loại XL_* đã dùng.
- [ ] Đối chiếu COD đã thu/đang giữ/đã nộp/đã trả Customer với bằng chứng; ngăn thanh toán lại tiền đã trả trước cutover.
- [ ] Lưu số dòng, mã định danh, số kiện/cân/tồn, tiền và chứng từ trước migration; kiểm so sánh credential kín trong môi trường được duyệt, không xuất chúng ra báo cáo.

## Sau migration trên bản sao

- [ ] History đủ đúng 26, cuối `20261210035421_CompleteCodFinancialLedger`; log có COMMITTED từng phase; chạy lại với ExpectedAppliedCount=26 không tạo DDL/archive/chứng từ trùng.
- [ ] Schema khớp Designer cuối và snapshot; FK/CHECK enabled/trusted; DBCC CHECKCONSTRAINTS không trả vi phạm; không lỗi foreign key/unique index.
- [ ] Chỉ còn Role Admin, Customer, Shipper theo thiết kế; membership hợp nhất đúng; không tài khoản nào được tự nâng Admin.
- [ ] Admin gốc đăng nhập được trên ứng dụng bản sao; Shipper đăng nhập lại sau thay stamp; kiểm URL/POST trái quyền. Không tạo hoặc reset Admin thật để làm bước này đạt.
- [ ] ID, liên kết user và hồ sơ nhân viên được bảo toàn; chỉ chức vụ thuộc nhóm cũ được đổi theo danh sách được duyệt.
- [ ] Role/Membership/RoleClaim/Employee/JourneyState cần lưu đều truy xuất được trong archive trước chuyển đổi; claim cũ không bị lẫn với quyền runtime mới.
- [ ] Đơn, hành trình, nhập/xuất, tồn và các chứng từ cũ không mất; người lập phiếu không đổi; các trạng thái chuyển đổi đúng phạm vi Phase 1.
- [ ] Không có hai hành trình đang hoạt động hoặc hai tồn Trong kho/Tạm giữ cùng đơn; số kiện, khối lượng và trách nhiệm giữ hàng khớp trước/sau.
- [ ] Lần giao tính đúng cho hai kết quả chuẩn và `Thành công`; trường hợp thời điểm bằng nhau được duyệt theo thứ tự kỹ thuật thời gian + mã; không tạo giờ/người nhận/ảnh giả.
- [ ] ThanhToan cũ giữ nguyên tiền/nhãn/người/thời điểm; CodCollected/CodExpected/CodJourneyId chưa có bằng chứng vẫn NULL, CodRevision=0; không tự tạo chứng từ COD.
- [ ] Kho/kiểm định/phí: Admin nhập/xuất/thu hồi; Customer duyệt phí của mình; Shipper chỉ nhận đúng nhiệm vụ và số kiện; hồ sơ cũ chưa biết được đối chiếu đúng quy trình.
- [ ] Liên kho, bàn giao kho/Shipper, điểm danh/gia hạn/chốt ca, giao thành công/thất bại/giao lại/hoàn người gửi hoạt động; kiểm cả đơn đang chạy trước cutover.
- [ ] COD kê khai → thực nhận → đối soát → thanh toán hoạt động, có chứng từ và kiểm quyền; không coi nhãn cũ là bằng chứng tiền thực nhận/đã trả.
- [ ] Diễn tập lỗi giữa phase và resume từ history thực; diễn tập restore backup, đối chiếu giao dịch sau snapshot; không dùng Down của bốn migration.

## Trước và sau cutover production do người được ủy quyền thực hiện

- [ ] Chủ dữ liệu ký duyệt kết quả bản sao; lưu fingerprint source/script đã nghiệm thu và cửa sổ bảo trì.
- [ ] Dừng toàn bộ writer/ứng dụng cũ; tạo backup mới, xác minh phương án phục hồi và không có giao dịch chưa đối chiếu sau snapshot.
- [ ] Người vận hành xác minh đích qua ExpectedServer/ExpectedDatabase và ExpectedAppliedCount; dùng SQLCMD mode với `-b -V 11 -f 65001`; không đặt migration trong startup Render.
- [ ] Nếu lỗi, dừng ngay, kiểm history/log COMMITTED; chỉ resume với mốc đã xác minh hoặc restore có kiểm soát. Không tự đánh dấu history, sửa dữ liệu để vượt guard hoặc tiếp tục ứng dụng cũ.
- [ ] Chỉ bật Render khi schema đủ, network/TLS, secret runtime và storage chứng từ bền vững đã được nghiệm thu.
- [ ] Smoke test đăng nhập, quyền, kho, giao nhận, COD, upload/tải chứng từ và restart; theo dõi tồn/tiền/log trước mở lại ghi.

Chưa mục nào ở đây được đánh dấu đạt cho dữ liệu Somee production trong phiên làm việc này.
