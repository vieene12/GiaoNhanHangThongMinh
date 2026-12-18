// ============================================================================
// DeliveryOperationsOptions.cs — Cấu hình vận hành đọc từ appsettings (số lần giao tối đa, tỷ lệ phí hoàn).
// ============================================================================

using System.ComponentModel.DataAnnotations;

namespace SDMS.Services;

public class DeliveryOperationsOptions
{
    [Range(1, 10)] public int MaxCustomerAttempts { get; set; } = 3;
    [Range(typeof(decimal), "0", "1")] public decimal ReturnFeeRate { get; set; } = 0.5m;
}
