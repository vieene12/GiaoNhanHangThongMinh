// ============================================================================
// DeliveryOperationsService.cs — Dịch vụ lõi điều phối giao nhận, ca làm việc, phân công đơn theo kho & tuyến,
// bàn giao thực địa, hoàn nhập ca và kiểm soát đồng thời (concurrency/lock).
// ============================================================================

using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class DeliveryOperationsService(ApplicationDbContext db, IOptions<DeliveryOperationsOptions> options, TimeProvider? timeProvider = null)
{
    public DeliveryOperationsOptions Policy => options.Value;
    private DateTime Now => (timeProvider ?? TimeProvider.System).GetLocalNow().DateTime;

    public Task<string?> CheckInAsync(string shiftId, string shipperId) => RunAsync([shipperId], async () =>
    {
        var shift = await ShiftAsync(shiftId);
        if (!await IsShipperAsync(shipperId) || shift?.MaNhanVien != shipperId) return "Không tìm thấy ca được phân công cho bạn.";
        if (shift.GioVaoThucTe != null) return null;
        if (shift.TrangThai != ShiftAssignmentState.Scheduled || !DeliveryShiftService.IsActive(shift, Now)) return "Ca chưa hiệu lực hoặc đã hết. Cần Admin phê duyệt gia hạn nếu nhận nhiệm vụ mới.";
        if (await db.PhanCongCas.AnyAsync(p => p.MaNhanVien == shipperId && p.MaPhanCongCa != shiftId
            && p.GioVaoThucTe != null && p.GioRaThucTe == null && p.ThoiGianChot == null)) return "Bạn còn ca đã check-in chưa bàn giao/check-out.";
        shift.GioVaoThucTe = Now;
        Audit(shipperId, "Check-in ca", shiftId);
        return null;
    });

    public Task<string?> CheckOutAsync(string shiftId, string shipperId) => RunAsync([shipperId], async () =>
    {
        var shift = await ShiftAsync(shiftId);
        if (!await IsShipperAsync(shipperId) || shift?.MaNhanVien != shipperId) return "Không có ca của bạn.";
        if (shift.GioRaThucTe != null) return null;
        if (shift.GioVaoThucTe == null || shift.ThoiGianChot != null) return "Ca chưa check-in hoặc đã chốt.";
        if (await HasUnfinishedAsync(shipperId, shiftId)) return "Còn hàng/nhiệm vụ hoặc đợt chưa đóng. Hoàn tất bàn giao và đóng đợt trước khi check-out.";
        shift.GioRaThucTe = Now; shift.TrangThai = ShiftAssignmentState.CheckedOut;
        Audit(shipperId, "Check-out ca", shiftId);
        return null;
    });

    public async Task<string?> ExtendShiftAsync(string shiftId, string adminId, DateTime until, string reason)
    {
        var employee = await db.PhanCongCas.Where(p => p.MaPhanCongCa == shiftId).Select(p => p.MaNhanVien).FirstOrDefaultAsync();
        return await RunAsync([employee ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId) || !ValidNote(reason)) return "Cần Admin và lý do gia hạn (tối đa 255 ký tự).";
            var shift = await ShiftAsync(shiftId);
            if (shift?.CaLamViec == null || shift.GioRaThucTe != null || shift.ThoiGianChot != null || shift.TrangThai != ShiftAssignmentState.Scheduled)
                return "Ca đã check-out/chốt hoặc không tồn tại.";
            if (until <= Now || until <= DeliveryShiftService.GetWindow(shift.CaLamViec, shift.NgayLam).End) return "Thời điểm gia hạn phải sau hiện tại và sau giờ kết thúc ca.";
            var others = await db.PhanCongCas.Include(p => p.CaLamViec).Where(p => p.MaNhanVien == shift.MaNhanVien && p.MaPhanCongCa != shiftId).ToListAsync();
            if (others.Any(p => p.CaLamViec != null && DeliveryShiftService.GetWindow(p.CaLamViec, p.NgayLam).Start < until
                && EffectiveEnd(p) > DeliveryShiftService.GetWindow(shift.CaLamViec, shift.NgayLam).Start))
                return "Gia hạn trùng ca đã phân công. Điều chỉnh ca trước khi duyệt.";
            if (shift.ChoPhepNhanDen == until && shift.LyDoGiaHan == reason.Trim()) return null;
            shift.ChoPhepNhanDen = until; shift.MaNguoiGiaHan = adminId; shift.LyDoGiaHan = reason.Trim();
            Audit(adminId, "Duyệt gia hạn nhận nhiệm vụ", $"{shiftId}; {until:yyyy-MM-dd HH:mm}");
            return null;
        });
    }

    public async Task<string?> CloseShiftAsync(string shiftId, string adminId, string note)
    {
        var employee = await db.PhanCongCas.Where(p => p.MaPhanCongCa == shiftId).Select(p => p.MaNhanVien).FirstOrDefaultAsync();
        return await RunAsync([employee ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId) || !ValidNote(note, 500)) return "Admin phải ghi nội dung bàn giao/đối chiếu ca.";
            var shift = await ShiftAsync(shiftId);
            if (shift == null) return "Không có ca.";
            if (shift.ThoiGianChot != null) return null;
            if (await HasUnfinishedAsync(shift.MaNhanVien, shiftId)) return "Không chốt: còn nhiệm vụ, hàng giữ, bàn giao hoặc đợt chưa đóng.";
            if (shift.GioVaoThucTe != null && shift.GioRaThucTe == null) return "Shipper cần check-out sau khi hoàn tất bàn giao.";
            if (shift.GioVaoThucTe == null && !DeliveryShiftService.HasEnded(shift, Now)) return "Ca chưa điểm danh chỉ được đối chiếu/chốt khi đã hết ca; không tạo giờ làm giả.";
            await CodLedgerService.LockAsync(db);
            var moneyBlock = await new CodLedgerService(db).ShiftBlockAsync(shift.MaNhanVien);
            if (moneyBlock != null) return moneyBlock;
            shift.CodDangGiuLucChot = await CodHeldAsync(shift.MaNhanVien);
            shift.GhiChuBanGiao = note.Trim(); shift.MaNguoiChot = adminId; shift.ThoiGianChot = Now; shift.TrangThai = ShiftAssignmentState.Closed;
            Audit(adminId, "Chốt ca và ghi nhận COD giữ", $"{shiftId}; COD:{shift.CodDangGiuLucChot}");
            return null;
        });
    }

    public Task<string?> AssignAsync(string orderId, string shipperId, string routeId, string adminId, bool senderReturn = false) => RunAsync([shipperId], async () =>
    {
        if (!await IsAdminAsync(adminId) || !await IsShipperAsync(shipperId)) return "Admin/nhân viên không hợp lệ.";
        var order = await LockOrderAsync(orderId);
        if (order == null || !WarehouseRules.CanExport(order)) return "Đơn chưa đạt kiểm định hoặc chưa được khách chấp thuận phí tăng.";
        if (order.TrangThaiDonHang != (senderReturn ? DeliveryTaskKind.AwaitingSenderReturn : OrderStateMachine.DaNhapKho)) return "Trạng thái đơn không cho phép phân công nhiệm vụ này.";
        var stock = await db.TonKhos.SingleOrDefaultAsync(t => t.MaDonHang == orderId && t.TrangThai == "Trong kho");
        var shift = await new DeliveryShiftService(db).FindActiveAssignmentAsync(shipperId, Now);
        if (stock == null || stock.SoLuongKienHang <= 0 || stock.KhoiLuongThucTe <= 0 || shift == null
            || !await HasRouteAndWarehouseAsync(shipperId, routeId, stock.MaKhoHang)) return "Kiểm tra tồn kho, khối lượng, kho, tuyến và ca đã check-in đang hiệu lực.";
        if (await db.HanhTrinhDonHangs.AnyAsync(h => h.MaDonHang == orderId && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            || await DeliveryBatchState.OrdersInUnclosedBatches(db.HanhTrinhDonHangs).AnyAsync(id => id == orderId)
            || await db.LenhChuyenKhos.AnyAsync(l => l.MaDonHang == orderId && WarehouseTransferState.ActiveStates.Contains(l.TrangThai))) return "Đơn còn nhiệm vụ/đợt cũ chưa hoàn tất và đóng.";
        if (await ShipperTaskAccess.HasTransferCustodyAsync(db, shipperId) || await ReservedForHandoverAsync(shipperId)) return "Shipper đang giữ liên kho hoặc chờ tiếp nhận bàn giao đã được duyệt.";
        if (await db.DotGiaoHangs.AnyAsync(b => b.PhanCongCa!.MaNhanVien == shipperId && b.MaPhanCongCa != shift.MaPhanCongCa && b.TrangThai != DeliveryBatchState.Completed)) return "Ca trước còn đợt chưa đóng.";
        order.GioiHanLanGiao ??= Policy.MaxCustomerAttempts;
        if (!senderReturn && order.SoLanGiaoKhach >= order.GioiHanLanGiao) return "Đã đủ số lần giao khách; cần hoàn người gửi.";
        if (senderReturn && (order.PhiHoanNguoiGui == null || string.IsNullOrWhiteSpace(order.DiaChiHoanNguoiGui))) return "Admin cần duyệt hoàn và xác nhận địa chỉ người gửi trước.";
        var batch = await db.DotGiaoHangs.Include(b => b.HanhTrinhDonHangs).SingleOrDefaultAsync(b => b.MaPhanCongCa == shift.MaPhanCongCa && DeliveryBatchState.ActiveStates.Contains(b.TrangThai));
        if (batch != null)
        {
            if (!DeliveryBatchState.CanAcceptOrder(batch.HanhTrinhDonHangs.Count, batch.TrangThai)) return "Đợt đã bắt đầu hoặc đủ 20 đơn.";
            if (batch.HanhTrinhDonHangs.Any(h => h.MaDonHang == orderId)) return "Đơn đã có trong đợt; cần đóng đợt cũ trước.";
            var activeIds = batch.HanhTrinhDonHangs.Where(h => h.TrangThai != DeliveryJourneyState.Withdrawn).Select(h => h.MaDonHang).ToList();
            if (batch.HanhTrinhDonHangs.Any(h => h.TrangThai != DeliveryJourneyState.Withdrawn && h.MaTuyen != routeId)
                || await db.TonKhos.AnyAsync(t => activeIds.Contains(t.MaDonHang) && t.MaKhoHang != stock.MaKhoHang && (t.TrangThai == "Trong kho" || t.TrangThai == "Đã xuất"))) return "Một đợt chỉ nhận hàng cùng kho nguồn và tuyến đã phân công.";
            var weight = await db.TonKhos.Where(t => activeIds.Contains(t.MaDonHang) && t.MaKhoHang == stock.MaKhoHang).SumAsync(t => t.KhoiLuongThucTe);
            if (shift.GioiHanKhoiLuong != null && weight + stock.KhoiLuongThucTe > shift.GioiHanKhoiLuong) return "Vượt giới hạn khối lượng Admin phân cho ca.";
        }
        else
        {
            if (shift.GioiHanKhoiLuong != null && stock.KhoiLuongThucTe > shift.GioiHanKhoiLuong) return "Đơn vượt giới hạn khối lượng ca.";
            batch = new DotGiaoHang { MaDotGiaoHang = Id("DGH"), MaPhanCongCa = shift.MaPhanCongCa,
                SoThuTu = 1 + (await db.DotGiaoHangs.Where(b => b.MaPhanCongCa == shift.MaPhanCongCa).MaxAsync(b => (int?)b.SoThuTu) ?? 0), ThoiGianMo = Now };
            db.DotGiaoHangs.Add(batch);
        }
        order.TrangThaiDonHang = senderReturn ? DeliveryTaskKind.AssignedReturn : OrderStateMachine.DaPhanCong;
        db.HanhTrinhDonHangs.Add(new HanhTrinhDonHang { MaHanhTrinh = Id("HT"), MaDonHang = orderId, MaNhanVien = shipperId,
            MaDotGiaoHang = batch.MaDotGiaoHang, MaTuyen = routeId, LoaiNhiemVu = senderReturn ? DeliveryTaskKind.SenderReturn : DeliveryTaskKind.Customer,
            LanGiao = senderReturn ? null : order.SoLanGiaoKhach + 1, TrangThai = DeliveryJourneyState.WaitingForExport, ThoiGianTiepNhan = Now });
        Audit(adminId, senderReturn ? "Phân công hoàn người gửi" : "Phân công giao khách", $"{orderId}; {shipperId}; {batch.MaDotGiaoHang}");
        return null;
    });

    public async Task<string?> MarkSenderReturnAsync(string orderId, string adminId, string reason, bool carrierFault)
    {
        return await RunAsync([], async () =>
        {
            if (!await IsAdminAsync(adminId) || !ValidNote(reason)) return "Admin cần ghi lý do hoàn/miễn phí hoàn.";
            var order = await LockOrderAsync(orderId);
            if (order == null) return "Không có đơn.";
            if (order.TrangThaiDonHang == DeliveryTaskKind.AwaitingSenderReturn)
            {
                if (carrierFault && !order.MienPhiHoan)
                { order.MienPhiHoan = true; order.PhiHoanNguoiGui = 0; order.LyDoHoanNguoiGui = reason.Trim(); Audit(adminId, "Miễn phí hoàn lỗi vận chuyển", orderId); }
                return null;
            }
            if (order.TrangThaiDonHang != OrderStateMachine.DaNhapKho || !WarehouseRules.CanExport(order)
                || !await db.TonKhos.AnyAsync(t => t.MaDonHang == orderId && t.TrangThai == "Trong kho" && t.SoLuongKienHang > 0)) return "Chỉ hoàn hàng đang ở kho, đủ điều kiện vận chuyển. Hàng cấm/hư hỏng chưa xử lý hoặc từ chối phí dùng trả tại quầy.";
            await db.Entry(order).Reference(o => o.KhachHang).LoadAsync();
            if (string.IsNullOrWhiteSpace(order.KhachHang?.DiaChi) || string.IsNullOrWhiteSpace(order.KhachHang.HoTen) || string.IsNullOrWhiteSpace(order.KhachHang.SoDienThoai)) return "Cần địa chỉ, tên và điện thoại người gửi để hoàn.";
            PrepareSenderReturn(order, reason.Trim(), carrierFault);
            Audit(adminId, "Duyệt hoàn người gửi", $"{orderId}; Phí:{order.PhiHoanNguoiGui}; Miễn:{carrierFault}");
            return null;
        });
    }

    public async Task<string?> RequestWarehouseReturnAsync(string journeyId, string shipperId, string reason) => await RunAsync([shipperId], async () =>
    {
        if (!await IsShipperAsync(shipperId) || !ValidNote(reason)) return "Cần lý do bàn giao kho.";
        var journey = await db.HanhTrinhDonHangs.SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId && h.MaNhanVien == shipperId);
        if (journey == null || (journey.TrangThai != DeliveryJourneyState.Received && !DeliveryTaskKind.Failed(journey))
            || journey.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.Returned) return "Chỉ yêu cầu trả hàng đã nhận chưa xuất phát hoặc hàng giao thất bại còn giữ.";
        if (await db.TaskHandovers.AnyAsync(b => b.MaHanhTrinhNguon == journeyId && TaskHandoverState.Active.Contains(b.TrangThai))) return null;
        var export = await ExportAsync(journey);
        if (export == null || export.SoLuongKienHang <= 0 || (journey.SoKienThucNhan == null && !DeliveryTaskKind.Failed(journey))) return "Cần đối chiếu kiện thực nhận và phiếu xuất trước.";
        db.TaskHandovers.Add(new TaskHandover { MaBanGiao = Id("BG"), MaHanhTrinhNguon = journeyId, MaShipperGiao = shipperId,
            SoKienDuKien = export.SoLuongKienHang, LyDo = reason.Trim(), ThoiGianTao = Now, ThoiGianGiao = Now });
        Audit(shipperId, "Yêu cầu hoàn nhập kho", journeyId);
        return null;
    });

    public async Task<string?> ApproveHandoverAsync(string journeyId, string adminId, string? receiverId, string reason)
    {
        var sender = await db.HanhTrinhDonHangs.Where(h => h.MaHanhTrinh == journeyId).Select(h => h.MaNhanVien).FirstOrDefaultAsync();
        return await RunAsync([sender ?? "", receiverId ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId) || !ValidNote(reason)) return "Admin phải ghi lý do bàn giao nhiệm vụ đang giao.";
            var journey = await db.HanhTrinhDonHangs.SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId);
            if (journey == null || journey.TrangThai != DeliveryJourneyState.Delivering || journey.SoKienThucNhan is null or <= 0) return "Chỉ duyệt bàn giao hành trình đang giao đã nhận đủ kiện.";
            var existing = await db.TaskHandovers.SingleOrDefaultAsync(b => b.MaHanhTrinhNguon == journeyId && TaskHandoverState.Active.Contains(b.TrangThai));
            if (existing != null) return existing.MaShipperNhan == receiverId ? null : "Hành trình đã có bàn giao đang xử lý.";
            var export = await ExportAsync(journey);
            if (export == null || export.SoLuongKienHang != journey.SoKienThucNhan) return "Phiếu xuất và số kiện không khớp.";
            PhanCongCa? shift = null;
            if (!string.IsNullOrWhiteSpace(receiverId))
            {
                shift = await new DeliveryShiftService(db).FindActiveAssignmentAsync(receiverId, Now);
                if (receiverId == sender || !await IsShipperAsync(receiverId) || shift == null || journey.MaTuyen == null
                    || !await HasRouteAndWarehouseAsync(receiverId, journey.MaTuyen, export.MaKhoHang)
                    || await HasAnyWorkAsync(receiverId) || await ReservedForHandoverAsync(receiverId)) return "Shipper nhận cần ca đã check-in, đúng kho/tuyến và không có nhiệm vụ/đợt đang mở.";
                var weight = await db.TonKhos.Where(t => t.MaDonHang == journey.MaDonHang && t.MaKhoHang == export.MaKhoHang).Select(t => t.KhoiLuongThucTe).SingleAsync();
                if (weight <= 0 || (shift.GioiHanKhoiLuong != null && weight > shift.GioiHanKhoiLuong)) return "Khối lượng nguồn không hợp lệ hoặc vượt ca người tiếp nhận.";
            }
            db.TaskHandovers.Add(new TaskHandover { MaBanGiao = Id("BG"), MaHanhTrinhNguon = journeyId, MaShipperGiao = sender!,
                MaShipperNhan = receiverId, MaCaNhan = shift?.MaPhanCongCa, MaNguoiDuyet = adminId, ThoiGianDuyet = Now,
                SoKienDuKien = journey.SoKienThucNhan.Value, LyDo = reason.Trim(), ThoiGianTao = Now,
                Loai = shift == null ? TaskHandoverState.Warehouse : TaskHandoverState.Field, TrangThai = TaskHandoverState.Approved });
            Audit(adminId, "Duyệt bàn giao đang giao", journeyId);
            return null;
        });
    }

    public async Task<string?> SendHandoverAsync(string handoverId, string shipperId) => await RunAsync([shipperId], async () =>
    {
        var record = await db.TaskHandovers.Include(b => b.HanhTrinhNguon).SingleOrDefaultAsync(b => b.MaBanGiao == handoverId && b.MaShipperGiao == shipperId);
        if (!await IsShipperAsync(shipperId) || record == null) return "Không có bàn giao của bạn.";
        if (record.TrangThai == TaskHandoverState.Sent || record.TrangThai == TaskHandoverState.Completed) return null;
        if (record.TrangThai != TaskHandoverState.Approved || record.HanhTrinhNguon?.TrangThai != DeliveryJourneyState.Delivering) return "Bàn giao chưa được duyệt hoặc hành trình không còn đang giao.";
        record.TrangThai = TaskHandoverState.Sent; record.ThoiGianGiao = Now;
        Audit(shipperId, "Xác nhận giao nhiệm vụ", handoverId);
        return null;
    });

    public async Task<string?> ReceiveFieldHandoverAsync(string handoverId, string shipperId, int actual)
    {
        var sender = await db.TaskHandovers.Where(b => b.MaBanGiao == handoverId).Select(b => b.MaShipperGiao).FirstOrDefaultAsync();
        return await RunAsync([sender ?? "", shipperId], async () =>
        {
            var record = await db.TaskHandovers.Include(b => b.HanhTrinhNguon).SingleOrDefaultAsync(b => b.MaBanGiao == handoverId && b.MaShipperNhan == shipperId && b.Loai == TaskHandoverState.Field);
            if (!await IsShipperAsync(shipperId) || record?.HanhTrinhNguon == null) return "Không có nhiệm vụ bàn giao được phân cho bạn.";
            if (actual <= 0 || actual != record.SoKienDuKien) return "Thiếu/thừa kiện: không xác nhận nhận đủ; báo Admin xử lý.";
            if (record.TrangThai == TaskHandoverState.Completed) return null;
            var source = record.HanhTrinhNguon;
            var shift = record.MaCaNhan == null ? null : await ShiftAsync(record.MaCaNhan);
            if (record.TrangThai != TaskHandoverState.Sent || source.TrangThai != DeliveryJourneyState.Delivering
                || shift?.MaNhanVien != shipperId || !DeliveryShiftService.CanReceiveNewTask(shift, Now) || await HasAnyWorkAsync(shipperId)) return "Chưa giao, ca nhận không hiệu lực hoặc người nhận đang có nhiệm vụ khác.";
            var order = await LockOrderAsync(source.MaDonHang);
            var export = await ExportAsync(source);
            if (order == null || export == null || source.MaTuyen == null || order.TrangThaiDonHang != DeliveryTaskKind.Transit(source)
                || !await HasRouteAndWarehouseAsync(shipperId, source.MaTuyen, export.MaKhoHang)) return "Đơn/phiếu xuất/phân công đã thay đổi.";
            var batch = new DotGiaoHang { MaDotGiaoHang = Id("DGH"), MaPhanCongCa = shift.MaPhanCongCa,
                SoThuTu = 1 + (await db.DotGiaoHangs.Where(b => b.MaPhanCongCa == shift.MaPhanCongCa).MaxAsync(b => (int?)b.SoThuTu) ?? 0),
                TrangThai = DeliveryBatchState.Delivering, ThoiGianMo = Now, ThoiGianXuatPhat = Now };
            db.DotGiaoHangs.Add(batch);
            source.TrangThai = DeliveryJourneyState.HandedOver; source.ThoiGianHoanThanh = Now;
            // Release the unique active-order slot before inserting its successor in this same transaction.
            await db.SaveChangesAsync();
            var next = new HanhTrinhDonHang { MaHanhTrinh = Id("HT"), MaDonHang = source.MaDonHang, MaNhanVien = shipperId,
                MaTuyen = source.MaTuyen, MaDotGiaoHang = batch.MaDotGiaoHang, LoaiNhiemVu = source.LoaiNhiemVu, LanGiao = source.LanGiao,
                MaXuatKhoNguon = export.MaXuatKho, SoKienThucNhan = actual, ThoiGianNhanHang = Now, ThoiGianTiepNhan = Now,
                TrangThai = DeliveryJourneyState.Delivering };
            db.HanhTrinhDonHangs.Add(next);
            record.TrangThai = TaskHandoverState.Completed; record.ThoiGianNhan = Now; record.SoKienThucNhan = actual; record.MaHanhTrinhMoi = next.MaHanhTrinh;
            Audit(shipperId, "Nhận bàn giao giữa Shipper", $"{handoverId}; {next.MaHanhTrinh}");
            return null;
        });
    }

    public async Task<string?> ReceiveWarehouseAsync(string handoverId, string adminId, int actual, string location, string note, bool acceptDifference)
    {
        var sender = await db.TaskHandovers.Where(b => b.MaBanGiao == handoverId).Select(b => b.MaShipperGiao).FirstOrDefaultAsync();
        return await RunAsync([sender ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId) || string.IsNullOrWhiteSpace(location) || location.Length > 100 || actual < 0 || !ValidNote(note, 500)) return "Cần Admin, số kiện, vị trí và biên bản kiểm đếm.";
            var record = await db.TaskHandovers.Include(b => b.HanhTrinhNguon).SingleOrDefaultAsync(b => b.MaBanGiao == handoverId && b.Loai == TaskHandoverState.Warehouse);
            if (record?.HanhTrinhNguon == null) return "Không có bàn giao kho.";
            if (record.TrangThai == TaskHandoverState.Completed || record.TrangThai == TaskHandoverState.ExceptionAccepted) return actual == record.SoKienThucNhan ? null : "Biên bản đã ghi số kiện khác.";
            if (record.TrangThai != TaskHandoverState.Requested && record.TrangThai != TaskHandoverState.Sent) return "Shipper chưa xác nhận giao lại hàng.";
            var journey = record.HanhTrinhNguon;
            if (journey.TrangThai != DeliveryJourneyState.Received && journey.TrangThai != DeliveryJourneyState.Delivering && !DeliveryTaskKind.Failed(journey)) return "Hành trình không còn giữ hàng.";
            var order = await LockOrderAsync(journey.MaDonHang); var export = await ExportAsync(journey);
            var stock = export == null ? null : await db.TonKhos.SingleOrDefaultAsync(t => t.MaDonHang == journey.MaDonHang && t.MaKhoHang == export.MaKhoHang);
            if (order == null || export == null || stock?.TrangThai != "Đã xuất" || actual > 100000) return "Tồn kho/phiếu xuất không khớp.";
            if (actual != record.SoKienDuKien && !acceptDifference) return "Số kiện không khớp; cần kiểm đếm lại hoặc Admin xác nhận biên bản sai lệch rõ ràng.";
            if (journey.TrangThai == DeliveryJourneyState.Delivering && record.MaNguoiDuyet == null) return "Hàng đang giao cần phê duyệt Admin trước khi bàn giao kho.";
            var failed = DeliveryTaskKind.Failed(journey);
            stock.TrangThai = actual == record.SoKienDuKien && actual > 0 ? "Trong kho" : WarehouseRules.HoldStock;
            stock.SoLuongKienHang = actual; stock.ViTriLuuTru = location.Trim(); stock.ThoiGianCapNhat = Now;
            if (!failed) journey.TrangThai = DeliveryJourneyState.ReturnedToWarehouse;
            journey.ThoiGianHoanThanh ??= Now; journey.TrangThaiXuLyThatBai = FailedDeliveryResolutionState.Returned;
            journey.MaKhoHoan = export.MaKhoHang; journey.MaNguoiXuLyThatBai = adminId; journey.ThoiGianXuLyThatBai = Now;
            order.TrangThaiDonHang = stock.TrangThai == WarehouseRules.HoldStock ? WarehouseRules.Held : OrderStateMachine.DaNhapKho;
            order.NgayHoanThanh = null;
            if (stock.TrangThai == "Trong kho" && (DeliveryTaskKind.IsReturn(journey) || order.SoLanGiaoKhach >= (order.GioiHanLanGiao ?? Policy.MaxCustomerAttempts)))
            {
                await db.Entry(order).Reference(o => o.KhachHang).LoadAsync();
                if (string.IsNullOrWhiteSpace(order.KhachHang?.DiaChi)) return "Cần địa chỉ người gửi để chuyển hoàn.";
                PrepareSenderReturn(order, "Hết điều kiện giao lại hoặc hoàn người gửi chưa thành công", false);
            }
            record.SoKienThucNhan = actual; record.MaNguoiNhanKho = adminId; record.MaNguoiDuyet ??= adminId; record.ThoiGianDuyet ??= Now;
            record.ThoiGianNhan = Now; record.GhiChuKiemDem = note.Trim(); record.ChapNhanSaiLech = actual != record.SoKienDuKien;
            record.TrangThai = actual == record.SoKienDuKien ? TaskHandoverState.Completed : TaskHandoverState.ExceptionAccepted;
            db.NhapKhos.Add(new NhapKho { MaNhapKho = Id("NK"), MaBanGiaoNhiemVu = handoverId, MaDonHang = order.MaDonHang,
                MaKhoHang = stock.MaKhoHang, MaNhanVien = adminId, SoLuongKienHang = actual,
                KhoiLuongThucTe = actual == record.SoKienDuKien ? stock.KhoiLuongThucTe : null, ViTriLuuTru = location.Trim(),
                TrangThaiKho = failed ? "Hoàn nhập giao thất bại" : "Hoàn nhập bàn giao ca", TinhTrangDonHang = note.Length <= 255 ? note : note[..255], ThoiGianNhap = Now });
            Audit(adminId, "Kiểm đếm nhận bàn giao kho", $"{handoverId}; {actual}/{record.SoKienDuKien}");
            return null;
        });
    }

    public async Task<string?> CancelHandoverAsync(string handoverId, string adminId, string reason, int? retainedCount)
    {
        var sender = await db.TaskHandovers.Where(b => b.MaBanGiao == handoverId).Select(b => b.MaShipperGiao).FirstOrDefaultAsync();
        return await RunAsync([sender ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId) || !ValidNote(reason)) return "Cần Admin và lý do hủy bàn giao.";
            var record = await db.TaskHandovers.SingleOrDefaultAsync(b => b.MaBanGiao == handoverId);
            if (record == null || record.TrangThai == TaskHandoverState.Completed || record.TrangThai == TaskHandoverState.ExceptionAccepted) return "Không hủy bàn giao đã nhận.";
            if (record.TrangThai == TaskHandoverState.Cancelled) return null;
            if (retainedCount != record.SoKienDuKien) return "Admin phải đối chiếu Shipper giao vẫn giữ đủ kiện trước khi hủy.";
            record.TrangThai = TaskHandoverState.Cancelled; record.GhiChuKiemDem = reason.Trim(); record.MaNguoiDuyet = adminId;
            Audit(adminId, "Hủy bàn giao giữ nguyên người giữ", handoverId);
            return null;
        });
    }

    public async Task<string?> WithdrawExpiredAsync(string batchId, string adminId)
    {
        var employee = await db.DotGiaoHangs.Where(b => b.MaDotGiaoHang == batchId).Select(b => b.PhanCongCa!.MaNhanVien).FirstOrDefaultAsync();
        return await RunAsync([employee ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId)) return "Chỉ Admin được thu hồi phân công.";
            var batch = await db.DotGiaoHangs.Include(b => b.PhanCongCa).ThenInclude(p => p!.CaLamViec)
                .Include(b => b.HanhTrinhDonHangs).ThenInclude(h => h.DonHang).ThenInclude(o => o!.TonKhos)
                .SingleOrDefaultAsync(b => b.MaDotGiaoHang == batchId);
            if (batch?.PhanCongCa == null) return "Không có đợt.";
            if (batch.TrangThai == DeliveryBatchState.Completed && batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Withdrawn)) return null;
            if (batch.TrangThai != DeliveryBatchState.Open || !DeliveryShiftService.HasEnded(batch.PhanCongCa, Now)) return "Chỉ thu hồi phân công chưa xuất khi ca đã hết.";
            var waiting = batch.HanhTrinhDonHangs.Where(h => h.TrangThai == DeliveryJourneyState.WaitingForExport).ToList();
            if (waiting.Count == 0) return "Không có đơn chưa xuất. Hàng đã nhận phải bàn giao kho; hàng đã xuất chưa nhận cần Admin thu hồi phiếu xuất.";
            foreach (var h in waiting)
            {
                if (!DeliveryBatchState.CanWithdrawUnpicked(h, await db.XuatKhos.AnyAsync(x => x.MaHanhTrinh == h.MaHanhTrinh))) return "Đơn/tồn kho không khớp; chưa thay đổi dữ liệu.";
                h.TrangThai = DeliveryJourneyState.Withdrawn; h.ThoiGianHoanThanh = Now;
                h.DonHang!.TrangThaiDonHang = DeliveryTaskKind.IsReturn(h) ? DeliveryTaskKind.AwaitingSenderReturn : OrderStateMachine.DaNhapKho;
            }
            if (batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Withdrawn))
            { batch.TrangThai = DeliveryBatchState.Completed; batch.ThoiGianDong = Now; batch.MaNguoiDong = adminId; batch.CodDangGiuKhiDong = 0; }
            Audit(adminId, "Thu hồi chưa nhận hết ca", $"{batchId}; {waiting.Count} đơn");
            return null;
        });
    }

    public async Task<string?> CloseBatchAsync(string batchId, string adminId)
    {
        var employee = await db.DotGiaoHangs.Where(b => b.MaDotGiaoHang == batchId).Select(b => b.PhanCongCa!.MaNhanVien).FirstOrDefaultAsync();
        return await RunAsync([employee ?? ""], async () =>
        {
            if (!await IsAdminAsync(adminId)) return "Chỉ Admin được đóng đợt.";
            var batch = await db.DotGiaoHangs.Include(b => b.HanhTrinhDonHangs).ThenInclude(h => h.DonHang).ThenInclude(o => o!.TonKhos)
                .SingleOrDefaultAsync(b => b.MaDotGiaoHang == batchId);
            if (batch == null) return "Không có đợt.";
            if (batch.TrangThai == DeliveryBatchState.Completed) return null;
            if (batch.HanhTrinhDonHangs.Count == 0) return "Đợt chưa có nhiệm vụ để đối chiếu.";
            foreach (var h in batch.HanhTrinhDonHangs)
            {
                var export = await ExportAsync(h);
                if (h.TrangThai == DeliveryJourneyState.HandedOver)
                {
                    if (!await db.TaskHandovers.AnyAsync(b => b.MaHanhTrinhNguon == h.MaHanhTrinh && b.TrangThai == TaskHandoverState.Completed && b.MaHanhTrinhMoi != null && b.SoKienThucNhan == h.SoKienThucNhan)) return "Bàn giao giữa Shipper chưa xác nhận đủ.";
                }
                else if (!DeliveryBatchState.IsJourneyReadyToClose(h)) return "Còn hàng/nhiệm vụ chưa hoàn tất, hoàn kho hoặc xác định người giữ.";
                if (h.TrangThai == DeliveryJourneyState.Withdrawn)
                { if (export != null && !await db.NhapKhos.AnyAsync(n => n.MaHanhTrinhThuHoi == h.MaHanhTrinh)) return "Thiếu phiếu nhập thu hồi."; }
                else if (export == null) return "Thiếu chứng từ xuất nguồn.";
                if (h.TrangThai == DeliveryJourneyState.ReturnedToWarehouse
                    && !await db.TaskHandovers.AnyAsync(b => b.MaHanhTrinhNguon == h.MaHanhTrinh && (b.TrangThai == TaskHandoverState.Completed || b.TrangThai == TaskHandoverState.ExceptionAccepted)
                        && db.NhapKhos.Any(n => n.MaBanGiaoNhiemVu == b.MaBanGiao))) return "Thiếu biên bản/phiếu hoàn nhập.";
            }
            var ids = batch.HanhTrinhDonHangs.Select(h => h.MaHanhTrinh).ToList();
            if (await db.TaskHandovers.AnyAsync(b => ids.Contains(b.MaHanhTrinhNguon) && TaskHandoverState.Active.Contains(b.TrangThai))) return "Còn biên bản bàn giao chưa hoàn tất/hủy.";
            batch.TrangThai = DeliveryBatchState.Completed; batch.ThoiGianDong = Now; batch.MaNguoiDong = adminId;
            batch.CodDangGiuKhiDong = await new CodLedgerService(db).HeldAsync(employee!, batchId);
            Audit(adminId, "Đóng đợt đối chiếu hàng/COD", $"{batchId}; COD:{batch.CodDangGiuKhiDong}");
            return null;
        });
    }

    private async Task<bool> HasUnfinishedAsync(string employee, string shift) =>
        await HasAnyCustodyAsync(employee) || await db.DotGiaoHangs.AnyAsync(b => b.MaPhanCongCa == shift && b.TrangThai != DeliveryBatchState.Completed)
        || await db.LenhChuyenKhos.AnyAsync(l => l.MaPhanCongCa == shift && WarehouseTransferState.ActiveStates.Contains(l.TrangThai))
        || await db.TaskHandovers.AnyAsync(b => (b.MaShipperGiao == employee || b.MaShipperNhan == employee) && TaskHandoverState.Active.Contains(b.TrangThai));
    private async Task<bool> HasAnyCustodyAsync(string employee) => await ShipperTaskAccess.HasDeliveryCustodyAsync(db, employee) || await ShipperTaskAccess.HasTransferCustodyAsync(db, employee);
    private async Task<bool> HasAnyWorkAsync(string employee) => await HasAnyCustodyAsync(employee) || await db.DotGiaoHangs.AnyAsync(b => b.PhanCongCa!.MaNhanVien == employee && b.TrangThai != DeliveryBatchState.Completed)
        || await db.LenhChuyenKhos.AnyAsync(l => l.MaShipperLienKho == employee && WarehouseTransferState.ActiveStates.Contains(l.TrangThai));
    private Task<bool> ReservedForHandoverAsync(string employee) => db.TaskHandovers.AnyAsync(b => b.MaShipperNhan == employee && TaskHandoverState.Active.Contains(b.TrangThai));
    private Task<PhanCongCa?> ShiftAsync(string id) => db.PhanCongCas.Include(p => p.CaLamViec).SingleOrDefaultAsync(p => p.MaPhanCongCa == id);
    private Task<DonHang?> LockOrderAsync(string id) => db.DonHangs.FromSqlInterpolated($"SELECT * FROM [DonHang] WITH (UPDLOCK,HOLDLOCK) WHERE [MaDonHang]={id}").SingleOrDefaultAsync();
    private Task<XuatKho?> ExportAsync(HanhTrinhDonHang h) => db.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == h.MaHanhTrinh || x.MaXuatKho == h.MaXuatKhoNguon);
    private Task<bool> HasRouteAndWarehouseAsync(string employee, string route, string warehouse) => db.PhanCongTuyens.AnyAsync(p => p.MaNhanVien == employee && p.MaTuyen == route && p.NgayBatDau <= Now && (p.NgayKetThuc == null || p.NgayKetThuc >= Now)
        && (p.TuyenGiao!.MaKhoHang == null || p.TuyenGiao.MaKhoHang == warehouse)
        && db.PhanCongKhos.Any(k => k.MaNhanVien == employee && k.MaKhoHang == warehouse && k.TrangThai == "Hoạt động" && k.NgayBatDau <= Now && (k.NgayKetThuc == null || k.NgayKetThuc >= Now)));
    private Task<bool> IsAdminAsync(string id) => db.NhanViens.AnyAsync(n => n.MaNhanVien == id && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc");
    private Task<bool> IsShipperAsync(string id) => db.NhanViens.AnyAsync(n => n.MaNhanVien == id && n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc");
    private Task<decimal> CodHeldAsync(string employee) => new CodLedgerService(db).HeldAsync(employee);
    private static DateTime EffectiveEnd(PhanCongCa p) => p.ChoPhepNhanDen > DeliveryShiftService.GetWindow(p.CaLamViec!, p.NgayLam).End && p.MaNguoiGiaHan != null ? p.ChoPhepNhanDen.Value : DeliveryShiftService.GetWindow(p.CaLamViec!, p.NgayLam).End;
    private void PrepareSenderReturn(DonHang order, string reason, bool carrierFault)
    {
        order.TrangThaiDonHang = DeliveryTaskKind.AwaitingSenderReturn; order.LyDoHoanNguoiGui = reason; order.MienPhiHoan |= carrierFault;
        order.PhiHoanNguoiGui ??= order.MienPhiHoan ? 0 : decimal.Round((order.PhiChinhThuc ?? order.PhiGiaoHang) * Policy.ReturnFeeRate, 0, MidpointRounding.AwayFromZero);
        order.DiaChiHoanNguoiGui ??= order.KhachHang!.DiaChi; order.TenNguoiNhanHoan ??= order.KhachHang!.HoTen; order.SoDienThoaiNhanHoan ??= order.KhachHang!.SoDienThoai;
    }
    private static bool ValidNote(string? note, int max = 255) => !string.IsNullOrWhiteSpace(note) && note.Length <= max;
    private static string Id(string prefix) => prefix + Guid.NewGuid().ToString("N")[..(20 - prefix.Length)].ToUpperInvariant();
    private void Audit(string actor, string action, string data) => db.NhatKyHeThongs.Add(new NhatKyHeThong { MaNhatKy = Id("LOG"), MaNhanVien = actor, HanhDong = action, DuLieuTacDong = data.Length <= 100 ? data : data[..100], ThoiGian = Now });
    private async Task<string?> RunAsync(string[] employees, Func<Task<string?>> action)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            foreach (var employee in employees.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().OrderBy(e => e, StringComparer.Ordinal)) await ShipperTaskAccess.LockAsync(db, employee);
            var error = await action(); if (error != null) return error;
            await db.SaveChangesAsync(); await tx.CommitAsync(); return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        { return "Dữ liệu vừa thay đổi; tải lại và kiểm tra kết quả trước khi gửi lại."; }
    }
}
