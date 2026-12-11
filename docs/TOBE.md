# SDMS – nghiệp vụ TO-BE đã phê duyệt

Cập nhật 10/12/2026. Giữ ASP.NET Core MVC, EF Core, SQL Server và mô hình đa kho hiện tại. Giai đoạn 1–3 đã hoàn thành; giai đoạn 4 bổ sung COD và đối soát thủ công. Chưa triển khai Smart Dispatch.

## Phân quyền

| Nghiệp vụ | Admin | Customer | Shipper |
|---|---|---|---|
| Quản lý hệ thống, nhân viên, kho, tuyến, ca | Có | Không | Xem phân công của mình |
| Kiểm định, nhập, xuất, hoàn kho | Có | Không | Không |
| Điều phối, tạo lệnh chuyển kho, phân công giao | Có | Không | Không |
| Nhận/vận chuyển/bàn giao liên kho | Điều phối và xác nhận kho | Không | Theo lệnh được giao |
| Nhận hàng giao khách, xuất phát, giao khách | Điều phối | Theo dõi đơn của mình | Theo đơn, kho, tuyến, ca, đợt được giao |
| Xử lý sai lệch, sự cố, đối soát COD | Có | Xem COD của mình | Xem/nộp theo nhiệm vụ |
| Tạo đơn, hồ sơ, in nhãn, yêu cầu sửa/hủy | Quản trị theo nghiệp vụ hiện có | Theo tài khoản của mình | Không |

Không còn Role WarehouseShipper, InterWarehouseShipper hoặc WarehouseStaff trong runtime. Admin không dùng màn hình Shipper để nhận nhiệm vụ thay nhân viên. Các chức năng Customer đang hoạt động được giữ nguyên; những chức năng mới trong bảng thuộc lộ trình phía dưới.

## Giai đoạn 1: bàn giao và trách nhiệm giữ hàng

| Mốc | Người chịu trách nhiệm hàng | Chứng từ và trạng thái |
|---|---|---|
| Nhập kho, phân công giao | Admin tại kho | Tồn trong kho; hành trình `Chờ Admin xuất kho` |
| Admin xuất, Shipper chưa xác nhận nhận | Admin tại kho | Phiếu xuất ghi Admin; tồn không còn khả dụng; đơn `Chờ Shipper nhận hàng` |
| Shipper nhận đủ kiện | Shipper được giao | Số kiện thực nhận và thời điểm nhận; đơn `Chờ xuất phát` |
| Xuất phát/giao khách | Shipper | Giữ luồng giao hiện tại; chỉ hoàn tất khi đủ kiện và không còn sai lệch chưa xử lý hợp lệ |
| Xuất liên kho, chưa nhận vận chuyển | Admin kho nguồn | Phiếu xuất liên kho; chờ Shipper nhận |
| Nhận vận chuyển và báo bàn giao liên kho | Shipper liên kho được giao | Kiểm đếm riêng từng mốc; Shipper vẫn chịu trách nhiệm tới khi Admin kho đích nhập thực tế |
| Admin kho đích nhận | Admin kho đích | Kiểm đếm kho đích, phiếu nhập, tồn kho đích |
| Giao thất bại, đang mang hàng về | Shipper | Chưa được tự xác nhận hoàn kho |
| Admin xác nhận hàng hoàn kho | Admin | Giữ quy trình hoàn kho và xử lý thất bại hiện có |

Luồng giao: Admin phân công → Admin xuất → Shipper nhận đủ số kiện → Shipper xuất phát → giao thành công/thất bại → Admin xử lý hoàn/sự cố và đóng đợt theo quy trình hiện tại. Đợt tối đa 20 đơn.

Xuất và nhận kiểm tra kho, tuyến, ca, đợt và người được giao. Shipper đang giữ hàng giao khách không nhận liên kho; đang giữ hàng liên kho không nhận giao khách; các lệnh liên kho đang giữ phải cùng chặng nguồn/đích. Lệnh liên kho cũ chưa gắn ca chỉ được nhận khi có ca Admin phân công đang hiệu lực, sau đó lưu liên kết ca. Hàng đã nhận vẫn được bàn giao khi hết ca để không kẹt trách nhiệm giữ hàng.

Ngoại lệ trước khi Shipper nhận: nếu số kiện không khớp, từ chối nhận; Admin kiểm đếm và xử lý. Admin được thu hồi xuất chưa bàn giao bằng phiếu nhập bù liên kết hành trình; giữ phiếu xuất cũ, trả tồn kho khả dụng rồi phân công lại. Không dùng chức năng này cho hàng Shipper đã nhận.

Hành trình cũ đã nhận/đang giao không tự được điền số kiện hay thời gian nhận giả. Admin phải đối chiếu số kiện theo phiếu xuất trước khi tiếp tục xuất phát/giao thành công. Người lập chứng từ cũ được giữ nguyên. Sai lệch liên kho tiếp tục dùng biên bản theo từng giai đoạn; thiếu kiện phải có người xử lý, thời điểm, hướng xử lý hợp lệ trước khi giao thành công.

Các thao tác mới dùng transaction, kiểm tra trạng thái, khóa nhân viên khi nhận nhiệm vụ, rowversion và ràng buộc duy nhất. Gửi lại cùng xác nhận xuất/nhận/thu hồi không tạo thêm chứng từ; xác nhận mâu thuẫn bị từ chối. Audit ghi người thao tác và nhiệm vụ liên quan.

## Giai đoạn 2: kiểm định, phí và ngoại lệ kho

Admin tra mã tại **Kho & Giao hàng → Kiểm định, phí & tạm giữ**. Danh sách tách chờ tiếp nhận, tồn kho, tạm giữ/chờ trả, phí chờ xác nhận và hàng chờ bàn giao; xem lịch sử riêng theo mã đơn.

Mỗi lần kiểm định lưu người, thời gian, số kiện, cân thực tế, bao bì, tình trạng, kết quả, phân loại, lưu ý, ghi chú và phiên bản. `KiemDinhHang` là lịch sử kiểm định, không phải bảng trách nhiệm giữ hàng mới. Một đơn có nhiều lần kiểm định; không ghi đè kết quả cũ.

| Kết quả / tình huống | Tồn kho và người giữ | Xử lý tiếp |
|---|---|---|
| Đạt, kho đã nhận | Trong kho, Admin chịu trách nhiệm | Chốt phí; đợi Customer chấp thuận nếu tăng |
| Tạm giữ hoặc hư hỏng cần xử lý | Tạm giữ, Admin kho chịu trách nhiệm | Kiểm định lại có ghi chú giải quyết ngoại lệ hoặc người gửi nhận lại tại kho |
| Từ chối ngay tại quầy, chưa giữ | Không tạo tồn kho/phiếu nhập; người gửi giữ | Kết thúc đơn từ chối tiếp nhận, không giả lập bàn giao |
| Từ chối khi kho đang giữ | Tạm giữ chờ trả; Admin chịu trách nhiệm | Người gửi nhận tại kho, lập phiếu xuất trả có ghi chú người nhận/biên nhận |
| Khách từ chối phí tăng | Tạm giữ chờ người gửi nhận lại | Không xuất vận chuyển; giữ lịch sử kiểm định và quyết định phí |
| Admin đã xuất, Shipper chưa nhận | Admin kho giữ; tồn chưa khả dụng | Giữ luồng xuất/nhận riêng của giai đoạn 1 |
| Shipper báo sai lệch/hư hỏng và từ chối nhận | Không chuyển trách nhiệm từ kho sang Shipper | Ghi lý do/số kiện kiểm đếm; khóa nhận; Admin thu hồi bằng phiếu nhập bù |
| Thu hồi khác số kiện phiếu xuất | Tạm giữ theo số thực kiểm đếm; Admin chịu trách nhiệm | Ghi chú đối chiếu bắt buộc; giữ cả phiếu xuất và phiếu nhập, kiểm định lại có giải trình trước khi giải phóng |
| Thu hồi thiếu toàn bộ | Ghi nhận 0 kiện tạm giữ như hồ sơ sự cố, không tuyên bố đang giữ hàng vật lý | Admin tiếp tục xử lý/tìm hàng; không giao thành công hoặc lập phiếu trả giả |

Danh mục xử lý sử dụng `NhomHang`: thông thường, dễ vỡ, chất lỏng, cồng kềnh, giá trị cao, cần bảo quản đặc biệt, cấm vận chuyển. Hàng cấm không thể đạt kiểm định. Hàng đặc thù được vận chuyển phải có lưu ý xử lý, hiển thị cho Admin và Shipper ở giao khách/liên kho. Chưa có phụ phí phân loại.

`ShippingFeeService` chứa công thức hiện có, không đổi các mốc giá/vùng. Đơn mới giữ riêng khối lượng khai báo, thực tế, tính cước; phí tạm tính, chính thức; địa chỉ gửi/nhận, phiên bản công thức và căn cứ chốt phí. Hiện tại khối lượng tính cước bằng khối lượng cân thực tế, chưa có công thức quy đổi thể tích được duyệt. Khối lượng được lưu tới 2 số thập phân; từ chối đầu vào có độ chính xác vượt schema để tránh tính phí rồi âm thầm làm tròn khi lưu.

Phí và khối lượng tổng do server tính từ hàng khai báo; các trường phí do browser gửi không được dùng. Phí tăng so với phí tạm tính → chờ Customer xác nhận đúng phiên bản → mới được phân công/xuất kho. Phí giảm hoặc bằng → không cần xác nhận, hiển thị thông báo tại trang Customer và trang phí. Mỗi lần kiểm định lại tạo phiên bản mới, quyết định cũ không áp dụng cho báo giá mới. Đơn lịch sử không có phí tạm tính giữ nguyên phí kể cả khi kiểm định lại; ghi rõ căn cứ `Legacy-fee-unchanged`, không tính lại hàng loạt.

Quyết định phí ghi tài khoản Customer và thời gian vào audit hiện có. Khóa dòng đơn trong transaction Serializable, rowversion, phiên bản kiểm định/phí và index duy nhất bảo vệ thao tác đồng thời/lặp. Chỉ có một tồn đang giữ (trong kho hoặc tạm giữ) cho một đơn. Phiếu xuất trả tại kho được phép không gắn hành trình/lệnh liên kho với đúng loại trả tại kho; các phiếu vận chuyển vẫn bắt buộc liên kết nhiệm vụ.

Trả người gửi tại giai đoạn này là **người gửi đến nhận tại kho**, có Admin xác nhận số kiện và biên nhận. Không mở rộng nhiệm vụ Shipper hoàn người gửi, phí hoàn hoặc bồi thường mất hàng; các phần đó thuộc giai đoạn sau. Thông báo phí là thông báo trong tài khoản, chưa gửi SMS/email.

Migration mới: `20261207075150_AddWarehouseInspectionAndFeeApproval`. Không sửa migration giai đoạn 1 hoặc migration trước đó. Thêm trường nullable để dữ liệu cũ không bị tính phí/kiểm định giả; không backfill phí lịch sử. Khi rollback triển khai dùng backup đã kiểm tra hoặc migration tiến, không tự xóa lịch sử bằng Down.

## Các giai đoạn sau đã thống nhất

1. Giai đoạn 3 đã bổ sung điểm danh, kết thúc/chốt ca và xử lý hàng đã nhận chưa xuất phát, mô tả dưới đây.
2. Giai đoạn 3 đã bổ sung giao lại và nhiệm vụ hoàn người gửi, mô tả dưới đây.
3. COD phải thu/thực thu/thực nộp/chênh lệch/đối soát/thanh toán người gửi. COD không phải doanh thu, không tự trừ phí. Thanh toán thủ công có chứng từ, không tích hợp ngân hàng. Giai đoạn 1 và 2 giữ dữ liệu COD cũ, chưa thay mô hình thu chi.
4. Gợi ý kho đích/tuyến/Shipper theo rule; Nearest Neighbor khi đủ tọa độ, sắp thứ tự thủ công khi thiếu dữ liệu.

Không triển khai GPS trực tiếp, lương, kế toán tổng hợp hoặc Role nghiệp vụ thứ tư. Mỗi giai đoạn cần kiểm thử quan hệ Order–Inventory–TransferOrder–Journey–Batch–Shift–COD và báo cáo riêng.

## Migration và triển khai

Migration chuyển Role giai đoạn 1: `20261207063047_MergeShipperRolesAndSeparateDeliveryHandover`. Migration giai đoạn 2 được mô tả ở phần kiểm định phía trên. Không sửa migration cũ, không xóa database.

1. Dừng ghi nghiệp vụ, sao lưu database và kiểm tra khả năng restore; kiểm kê số đơn, tồn kho, hành trình, chứng từ và COD.
2. Thử trên bản sao database. Kiểm tra Role lạ, tài khoản đồng thời Shipper và Admin/Customer, chức vụ không khớp Role, hành trình chờ nhận đã có phiếu xuất hoặc trạng thái đơn không khớp. Migration dừng với dữ liệu mâu thuẫn; đối chiếu thủ công trước khi chạy lại, không tự nâng quyền.
3. Lưu JSON định nghĩa Role, membership, Role claim, chức vụ liên quan và trạng thái hành trình chờ nhận vào `LuuTruChuyenDoiVaiTro`. Gộp membership cũ thành Shipper không trùng; bỏ quyền kho cũ khỏi Role hoạt động, không sao chép claim đặc quyền sang Shipper. Chức vụ cũ thành Shipper. Không tạo Admin từ nhân viên cũ.
4. Đổi security stamp tài khoản liên quan để phiên cũ phải đăng nhập lại. Hành trình chờ nhận cũ chưa có xuất chuyển sang chờ Admin xuất. Giữ toàn bộ ID và quan hệ nghiệp vụ, phiếu xuất cũ, tồn kho, COD; trường nhận mới của dữ liệu cũ để null.
5. Áp dụng migration có kiểm soát cùng phiên bản ứng dụng này; kiểm kê và thử tài khoản từng Role trước mở lại. Không chạy phiên bản cũ song song.
6. Không tự động Down vì sẽ làm mất thông tin bàn giao/khôi phục quyền cũ. Khi cần rollback, dùng bản backup đã xác minh hoặc migration tiến được duyệt.

Chỉ áp dụng migration vào database kiểm thử riêng `SDMS_Phase1_Test_*`, `SDMS_Phase2_Test_*` và bản sao `SDMS_Acceptance_*`; chưa áp dụng database nguồn đang dùng hoặc production.

## Cấu hình nhạy cảm

Cập nhật theo yêu cầu sau báo cáo giai đoạn 1: đã khôi phục kết nối production và mật khẩu cũ vào `appsettings.Production.json` local từ bản build còn lưu. File vẫn bị Git ignore; không commit/push và không kết nối production để xác minh.

Theo yêu cầu khôi phục sau đó, kết nối local bị ignore được giữ nguyên; không đưa vào repository. Mẫu `appsettings.Production.example.json` không chứa bí mật. Production cần `ConnectionStrings__DefaultConnection` từ cấu hình môi trường; script kiểm thử hiện dùng `SDMS_TEST_PASSWORD` cho tài khoản kiểm thử và được giữ nguyên.

Mật khẩu production đã có trên workspace cần được chủ sở hữu hosting đổi bên ngoài repository. Không tìm thấy file `appsettings.Production.json` được track hoặc trong lịch sử Git hiện có; không kết luận đã lộ trên remote. Không viết lại lịch sử Git trong đợt này. Việc xóa khỏi cấu hình local không vô hiệu hóa mật khẩu hay các bản sao khác. Không kết nối production để kiểm thử.


## Giai đoạn 3 — vận hành giao nhận

Chỉ dùng Admin, Customer, Shipper. Admin phân ca, điều phối, xuất kho, kiểm đếm hoàn nhập, duyệt bàn giao, đóng đợt và chốt ca. Shipper check-in/out, nhận đủ kiện, xuất phát, ghi kết quả có ảnh, giao lại kho hoặc bàn giao nhiệm vụ được duyệt. Customer xem lịch sử các lần giao và hoàn người gửi.

### Ca, đợt và phân công

- Ca qua đêm lấy giờ kết thúc sang ngày sau nếu giờ kết thúc không lớn hơn giờ bắt đầu. Chặn trùng cả cửa sổ ca và thời gian Admin gia hạn. Không sửa lịch sử điểm danh cũ.
- Phải check-in trong ca hiệu lực để nhận nhiệm vụ mới; Admin có thể gia hạn có lý do và người duyệt. Hết ca không chặn hoàn tất, yêu cầu hoàn kho hoặc giao nhiệm vụ đang giữ. Không được bắt đầu đợt mới nếu chưa được duyệt gia hạn.
- Mỗi đợt tối đa 20 đơn, cùng kho/tuyến/ca, chỉ thêm khi còn mở. Kiểm tra quyền kho/tuyến, cân thực tế, kiểm định/phí và công việc liên kho/giao đang giữ. Admin có thể đặt giới hạn kg khi phân ca; không tự áp mức tải phương tiện chưa có dữ liệu.
- Admin xuất kho trước; Shipper kiểm đếm xác nhận riêng. Nhận thiếu không chuyển sang đã nhận. Chỉ xuất phát khi tất cả đơn hợp lệ, đủ kiện và có phiếu xuất.

### Trách nhiệm và hết ca

| Tình huống | Xử lý | Trách nhiệm giữ hàng |
|---|---|---|
| Chưa nhận, chưa xuất | Admin thu hồi phân công, giải phóng đơn; giữ hành trình đã thu hồi | Kho |
| Admin xuất nhưng chưa nhận | Dùng thu hồi phiếu xuất của giai đoạn 2, kiểm đếm và tạo hoàn nhập; giữ phiếu xuất | Admin kho cho đến xác nhận thực nhận |
| Đã nhận chưa xuất phát | Shipper yêu cầu bàn giao; Admin đếm và xác nhận phiếu hoàn nhập | Shipper cho đến khi kho nhận |
| Đang giao sau hết ca | Tiếp tục hoàn tất hoặc Admin duyệt bàn giao về kho/cho Shipper khác | Shipper nguồn đến khi người nhận xác nhận |
| Sai lệch khi về kho | Chặn nhận đủ; chỉ Admin chấp nhận ngoại lệ có biên bản, tạm giữ số kiện thực nhận | Kho chịu phần đã nhận; biên bản lưu sai lệch để xử lý |

Bàn giao giữa Shipper cần đúng kho/tuyến/ca, người nhận rảnh và đủ tải. Admin duyệt, người giao xác nhận giao, người nhận xác nhận đủ. Hành trình nguồn kết thúc ở trạng thái bàn giao; hành trình kế tiếp giữ cùng lần giao và tham chiếu phiếu xuất gốc. Không xuất kho hoặc nhập kho giả, không tăng lần giao do đổi người vận chuyển. Hủy bàn giao chỉ khi Admin xác nhận người nguồn còn giữ đủ hàng.

### Giao lại, hoàn kho, hoàn người gửi

Mỗi kết quả mới cần ảnh; thành công cần tên người thực nhận và đúng số kiện đã xuất. Giao thất bại cần lý do, giữ trách nhiệm Shipper cho đến Admin hoàn nhập. Sau hoàn nhập và đóng đợt cũ, Admin mới tạo hành trình giao lại; lịch sử cũ được giữ nguyên.

`DeliveryOperations:MaxCustomerAttempts` mặc định 3, chốt vào đơn khi phân công; đếm khi có kết quả giao khách, không đếm phân công thu hồi hoặc bàn giao người vận chuyển. Đủ giới hạn thì hoàn nhập chuyển chờ hoàn người gửi. Admin cũng có thể chủ động chuyển hoàn với lý do nếu hàng đủ điều kiện trong kho. Hoàn người gửi có địa chỉ, tên, số điện thoại lưu riêng từ hồ sơ người gửi và nhiệm vụ Shipper riêng, không phát sinh COD thu người nhận. Hoàn người gửi thất bại vẫn cần hoàn kho và phân công hoàn lại phù hợp.

Phí hoàn mặc định `ReturnFeeRate=0.5` của phí chính thức, lưu riêng, miễn phí khi Admin xác nhận lỗi vận chuyển. Không khấu trừ COD. Khi đã có lần giao, tái kiểm định ghi cân/kiểm đếm nhưng giữ phí đã chốt để không thay phí lịch sử.

### Đóng đợt, chốt ca và dữ liệu cũ

Không đóng đợt nếu còn hàng nhận chưa xử lý, phiếu xuất thiếu, hoàn nhập thiếu hoặc bàn giao chưa hoàn tất. Check-out chỉ sau khi xử lý nhiệm vụ/đợt và trách nhiệm giữ hàng; chốt ca cần Admin cùng ghi chú, lưu giờ và COD đã thu đang giữ. Đây là snapshot phục vụ giai đoạn 4, chưa đối soát hay thanh toán. Ca cũ không có điểm danh được chốt sau hết ca có ghi chú, không tạo giờ vào/ra giả.

Migration mới `20261208074418_CompleteDeliveryShiftOperations` bổ sung trường ca/đợt/đơn/hành trình/nhập kho và bảng biên bản bàn giao. Chỉ suy ra số lần giao từ kết quả lịch sử có thật; không giả lập người nhận, ảnh hoặc giờ nhận hàng cũ. Hành trình thất bại cũ thiếu số kiện nhận được hoàn nhập bằng kiểm đếm hiện tại và phiếu xuất gốc, giữ nguyên trường lịch sử chưa biết. Không sửa migration cũ. Down bị chặn để bảo toàn lịch sử.

Các lệnh ghi dùng transaction, khóa có thứ tự theo nhân viên/đơn, rowversion và index duy nhất; thao tác lặp trả kết quả hiện có, không nhân đôi chứng từ. Bàn giao giữa Shipper lưu nguồn và hành trình mới trong cùng transaction; lỗi giữa hai lần Save rollback toàn bộ. Audit dùng nhật ký hệ thống hiện có.

Chưa triển khai COD nâng cao, Smart Dispatch, GPS trực tiếp, lương hoặc kế toán tổng hợp. Báo cáo và minh chứng: `docs/verification/phase3-report.md`.


## Giai đoạn 4 — COD và đối soát tài chính

### Trách nhiệm và dữ liệu

Admin quản lý xác nhận thực nhận, xử lý chênh lệch/điều chỉnh, đối soát và xác nhận đã trả Customer. Shipper khai báo thực thu khi giao và kê khai bàn giao tiền của mình. Customer chỉ xem khoản theo đơn và chứng từ thanh toán của mình. Không có Actor kế toán.

`ThanhToan` vẫn là khoản COD duy nhất theo đơn; giữ nguyên các cột và giá trị lịch sử. Bổ sung phải thu snapshot, thực thu khai báo nullable, hành trình nguồn, phiên bản và rowversion. Hai bảng `ChungTuCOD` và `PhanBoCOD` lưu chứng từ cùng phân bổ nhiều đơn: kê khai/nhận tiền, xác minh lịch sử, điều chỉnh thu/nhận, đối soát/duyệt và thanh toán. Không tạo một bảng sổ riêng cho mỗi loại chứng từ.

Giao khách thành công có COD phải nhập rõ thực thu (kể cả 0), tối đa 2 số thập phân; không điền sẵn từ số phải thu. Kết quả giao, khoản thu và audit cùng transaction. Xác nhận giao lặp không ghi thu lại. Đơn không COD, giao thất bại hoặc nhiệm vụ hoàn người gửi không sinh thu COD. Khoản COD lịch sử không được dùng giá trị hoặc nhãn cũ để suy ra đã thu/nộp/trả Customer.

### Công thức số dư phía server

- Phải thu: snapshot trên khoản mới; khoản lịch sử dùng COD đơn làm căn cứ và chốt snapshot khi Admin xác minh có chứng từ.
- Thực thu: khai báo ban đầu hoặc xác minh lịch sử, cộng các điều chỉnh thực thu đã xác nhận.
- Kê khai bàn giao: tổng phân bổ các phiếu chưa hủy; số này không phải tiền Admin đã nhận.
- Thực nhận: tổng phân bổ Admin đã xác nhận, cộng các điều chỉnh thực nhận. Đang giữ = max(0, thực thu − thực nhận).
- Giữ chỗ kê khai: tổng phân bổ phiếu bàn giao chờ xác nhận. Không kê khai vượt đang giữ trừ giữ chỗ. Nộp thiếu/thừa lưu riêng chênh lệch thực nhận − kê khai, không âm thầm sửa số kê khai.
- Đối soát chỉ khi thực thu đã biết và không còn kê khai chờ xác nhận; số duyệt không lớn hơn COD phải thu hoặc thực nhận, không nhỏ hơn số đã trả. Duyệt thiếu cần nguyên nhân, trách nhiệm, phương án và chứng từ; giao diện vẫn hiển thị phần phải thu chưa được duyệt, không coi đó là Customer đã nhận.
- Đã thanh toán: tổng các phiếu trả Customer đã xác nhận. Còn được thanh toán = số duyệt còn hiệu lực − đã trả. Mọi phiếu trả bị chặn nếu vượt số duyệt hoặc thực nhận còn lại; một phiếu chỉ gộp các đơn của cùng Customer. Không trừ phí vận chuyển, phí hoàn hoặc lương.

Mỗi thay đổi thu/nhận/kê khai/hủy kê khai tăng phiên bản; quyết định đối soát cũ vẫn được giữ nhưng không còn cấp quyền chi cho phiên bản mới. Lập điều chỉnh có dấu với chứng từ rồi đối soát lại; không xóa phiếu cũ. Không điều chỉnh số thực thu/thực nhận xuống âm hoặc dưới số đã trả. Phiếu đối soát/thanh toán đã xác nhận không sửa/hủy trực tiếp.

### Bảng trạng thái độc lập

| Chiều trạng thái | Điều kiện / trạng thái |
|---|---|
| Thu | Đơn chưa có khoản thu: Chưa thu; khoản lịch sử thiếu xác minh: Chưa xác minh thu; có thực thu khai báo/xác minh: Đã khai báo thu |
| Bàn giao | Thực nhận bằng 0: Chưa nộp; nhỏ hơn thực thu: Nộp một phần; bằng/lớn hơn thực thu: Đã nộp đủ (thừa vẫn hiện chênh lệch) |
| Đối soát | Chờ xác minh; có chênh lệch chưa giải quyết; đã đối soát đúng phiên bản |
| Thanh toán | Chưa đủ điều kiện; chờ thanh toán; thanh toán một phần; đã thanh toán số được duyệt |
| Chứng từ kê khai | Chờ xác nhận → Admin xác nhận thực nhận hoặc hủy có lý do; đã xác nhận chỉ điều chỉnh bằng chứng từ mới |
| Chứng từ khác | Admin xác nhận một lần cùng số phân bổ, người thao tác, thời gian và chứng từ; bất biến sau xác nhận |

Thu thiếu/thừa và chênh lệch bàn giao không cộng bù để che mất sai lệch; màn hình có cả số có dấu và tổng thiếu/thừa. Admin xử lý bằng biên bản ghi nguyên nhân, người chịu trách nhiệm, phương án và file PDF/PNG/JPEG. Chưa tích hợp ngân hàng hoặc tự chuyển tiền; phiếu thanh toán là Admin xác nhận giao dịch thủ công đã thực hiện kèm chứng từ.

### Ca, đợt và tiền

Đóng đợt chỉ xác minh trách nhiệm hàng, snapshot COD đang giữ; không xác nhận đã nộp. Check-out lưu giờ kết thúc thực tế sau xử lý hàng, không phải chốt tiền. Chốt ca Admin bị chặn nếu còn COD chưa xác minh, kê khai chờ nhận, chênh lệch chưa được đối soát hoặc tiền đang giữ chưa có phương án trách nhiệm được duyệt.

Admin có thể đối soát số thực nhận thấp hơn phải thu và duyệt phương án chốt ca với tiền còn giữ bằng checkbox, người chịu trách nhiệm, kế hoạch và chứng từ. Số giữ vẫn hiển thị; không tạo tiền nộp giả. Shipper không phải đợi Customer được thanh toán mới chốt ca. Ca đã chốt cũ không bị viết lại; các snapshot cũ giữ nguyên.

### Bảo mật, migration và vận hành

Mọi số dư được tính server bằng decimal. Transaction Serializable, khóa ứng dụng SQL dùng chung cho ghi sổ và chốt ca, unique requestId cùng fingerprint nội dung, rowversion và audit ngăn xác nhận lặp/vượt số dư. Khóa chung là lựa chọn cho quy mô đồ án; chưa tối ưu tải lớn. Các thay đổi COD không cấp thêm quyền kho cho Shipper.

Chứng từ lưu ngoài wwwroot tại `App_Data/cod-proofs`, không đưa vào Git; tải qua action kiểm quyền. Customer chỉ tải chứng từ trả tiền của mình; phiếu bàn giao tiền không công khai. Cần sao lưu cả thư mục này và database.

Migration `20261210035421_CompleteCodFinancialLedger`: chỉ thêm schema/index/FK, không backfill số thu/nộp/trả. Cột mới nullable phân biệt chưa xác minh với thực thu 0. Giữ nguyên tiền, trạng thái, người và thời gian cũ. Down bị chặn để bảo toàn lịch sử; rollback triển khai bằng backup đã kiểm tra hoặc migration tiến được duyệt. Chỉ chạy migration trên database test/bản sao cục bộ, không dùng kết nối production.

Demo, kiểm thử và giới hạn: `docs/verification/phase4-report.md`. Không triển khai giai đoạn 5, AI, Smart Dispatch hoặc tối ưu tuyến trong giai đoạn này.


## Bổ sung sau rà soát lỗi 3–5 (11/12/2026)

Admin được duyệt bổ sung trách nhiệm tiền sau khi khoản đã đối soát đúng phiên bản nhưng chưa cho phép chốt ca với tiền còn giữ. Chứng từ `CashPlan` dùng bảng COD hiện có, bắt buộc người chịu trách nhiệm, phương án và chứng từ; dòng phân bổ bằng 0 vì không thay đổi tiền. Chỉ Admin được lập. Không sửa quyết định đối soát cũ, số duyệt, thực thu, thực nhận hoặc đã trả; không tăng phiên bản tiền. Phê duyệt chỉ có hiệu lực cùng phiên bản đối soát và mất hiệu lực khi có thay đổi tiền/kê khai làm đối soát cũ hết hiệu lực. Giữ kiểm tra hàng và các khoản tiền khác trước khi chốt ca.

KPI dashboard Admin là tỷ lệ **lần giao khách có kết quả thành công / các lần giao khách có kết quả thành công hoặc thất bại**. Không đếm chặng bàn giao, hoàn nhập, thu hồi phân công, nhiệm vụ đang chạy hoặc hoàn người gửi; kết quả lịch sử `Thành công` của nhiệm vụ giao khách vẫn được tính. Hai số đếm được tính cùng một truy vấn để nhất quán khi có thao tác đồng thời. Không đổi lịch sử/hành trình để sửa KPI.

Popup giao hàng xóa và vô hiệu hóa thực thu khi chọn thất bại hoặc đơn không COD/hoàn; khi chọn thành công đơn có COD phải nhập rõ thực thu, không điền từ số phải thu. Mở lại popup đồng bộ lựa chọn thành công mặc định, tên người nhận và ghi chú bắt buộc theo kết quả. Validation server tiếp tục áp dụng.


## Bổ sung sau sửa lỗi 6 (11/12/2026)

Khi tạo đơn, COD áp dụng cùng quy tắc tiền của sổ: từ 0 đến 1 tỷ, tối đa 2 chữ số thập phân về giá trị. Số có phần lẻ không biểu diễn được trong decimal(18,2) bị từ chối trước khi lưu, không tự làm tròn. Lỗi parse/model binding của COD cũng bị từ chối, không biến thành 0. COD 0, số có 2 chữ số lẻ và mức trần hợp lệ vẫn được lưu nguyên giá trị. Không cập nhật lại số tiền của đơn lịch sử.
