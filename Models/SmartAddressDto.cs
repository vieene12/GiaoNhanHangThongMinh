// ============================================================================
// SmartAddressDto.cs — DTO kết quả phân tích & chuẩn hóa địa chỉ tự động từ văn bản tự do.
// ============================================================================

namespace SDMS.Models;

public sealed record SmartAddressParseDto(
    string RawInput,
    string? AddressDetail,
    string? WardName,
    string? DistrictName,
    string? ProvinceCode,
    string? ProvinceName,
    string? ExtractedPhone,
    string NormalizedAddress,
    string Confidence,
    IReadOnlyList<string> Warnings);
