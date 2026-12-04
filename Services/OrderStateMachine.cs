namespace SDMS.Services;

public static class OrderStateMachine
{
    public const string MoiTao = "Mới tạo";
    public const string DaNhapKho = "Đã nhập kho";
    public const string ChoChuyenKho = "Chờ chuyển kho";
    public const string DangChuyenKho = "Đang chuyển kho";
    public const string SuCoChuyenKho = "Sự cố chuyển kho";
    public const string DaPhanCong = "Đã phân công";
    public const string ChoXuatPhat = "Chờ xuất phát giao khách";
    public const string DangGiaoHang = "Đang giao hàng";
    public const string GiaoThanhCong = "Giao hàng thành công";
    public const string GiaoThatBai = "Giao hàng thất bại";

    private static readonly IReadOnlyDictionary<string, HashSet<string>> AllowedTransitions =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            [MoiTao] = new(StringComparer.Ordinal) { DaNhapKho },
            [DaNhapKho] = new(StringComparer.Ordinal) { DaPhanCong, ChoChuyenKho },
            [ChoChuyenKho] = new(StringComparer.Ordinal) { DangChuyenKho },
            [DangChuyenKho] = new(StringComparer.Ordinal) { DaNhapKho, SuCoChuyenKho },
            [DaPhanCong] = new(StringComparer.Ordinal) { ChoXuatPhat, DaNhapKho },
            [ChoXuatPhat] = new(StringComparer.Ordinal) { DangGiaoHang },
            [DangGiaoHang] = new(StringComparer.Ordinal) { GiaoThanhCong, GiaoThatBai },
            [GiaoThatBai] = new(StringComparer.Ordinal) { DaNhapKho }
        };

    public static bool CanTransition(string currentState, string nextState) =>
        AllowedTransitions.TryGetValue(currentState, out var allowed) && allowed.Contains(nextState);

    public static void EnsureTransition(string currentState, string nextState)
    {
        if (!CanTransition(currentState, nextState))
        {
            throw new InvalidOperationException(
                $"Không được chuyển trạng thái đơn hàng từ '{currentState}' sang '{nextState}'.");
        }
    }
}
