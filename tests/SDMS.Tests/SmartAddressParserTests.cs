using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public sealed class SmartAddressParserTests
{
    [Fact]
    public void Parses_abbreviated_hcm_address_accurately()
    {
        var result = SmartAddressParserService.Parse("25 Lê Lợi, P. Bến Nghé, Q1, TP.HCM");
        Assert.Equal("25 Lê Lợi", result.AddressDetail);
        Assert.Equal("Phường Bến Nghé", result.WardName);
        Assert.Equal("Quận 1", result.DistrictName);
        Assert.Equal("Thành phố Hồ Chí Minh", result.ProvinceName);
        Assert.Equal("79", result.ProvinceCode);
        Assert.Equal("Cao", result.Confidence);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Parses_unaccented_hanoi_address()
    {
        var result = SmartAddressParserService.Parse("123 nguyen trai, phuong thuong dinh, quan thanh xuan, ha noi");
        Assert.Equal("123 nguyen trai", result.AddressDetail);
        Assert.Equal("Phường thuong dinh", result.WardName);
        Assert.Equal("Quận thanh xuan", result.DistrictName);
        Assert.Equal("Thành phố Hà Nội", result.ProvinceName);
        Assert.Equal("1", result.ProvinceCode);
        Assert.Equal("Cao", result.Confidence);
    }

    [Fact]
    public void Extracts_phone_number_and_handles_saigon_alias()
    {
        var result = SmartAddressParserService.Parse("0912345678 - 10 Đường 3/2, P.12, Q.10, Sài Gòn");
        Assert.Equal("0912345678", result.ExtractedPhone);
        Assert.Equal("10 Đường 3/2", result.AddressDetail);
        Assert.Equal("Phường 12", result.WardName);
        Assert.Equal("Quận 10", result.DistrictName);
        Assert.Equal("Thành phố Hồ Chí Minh", result.ProvinceName);
        Assert.Equal("Cao", result.Confidence);
    }

    [Fact]
    public void Infers_district_without_prefix_when_province_known()
    {
        var result = SmartAddressParserService.Parse("Số 8 Trần Phú, Hải Châu, Đà Nẵng");
        Assert.Equal("Số 8 Trần Phú", result.AddressDetail);
        Assert.Equal("Hải Châu", result.DistrictName);
        Assert.Equal("Thành phố Đà Nẵng", result.ProvinceName);
        Assert.Equal("48", result.ProvinceCode);
        Assert.Equal("Cao", result.Confidence);
    }

    [Fact]
    public void Does_not_guess_province_for_empty_or_unrecognized_input()
    {
        var empty = SmartAddressParserService.Parse("   ");
        Assert.Null(empty.ProvinceName);
        Assert.Equal("Thấp", empty.Confidence);
        Assert.NotEmpty(empty.Warnings);

        var unknown = SmartAddressParserService.Parse("Nhà số 5 ngõ 12 đường ABC");
        Assert.Null(unknown.ProvinceName);
        Assert.Equal("Thấp", unknown.Confidence);
        Assert.Contains(unknown.Warnings, w => w.Contains("Tỉnh/Thành phố"));
    }
}
