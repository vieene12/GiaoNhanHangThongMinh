using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SDMS.Models;
using Xunit;

namespace SDMS.Tests;

public class PrintLabelTests
{
    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    [Theory]
    [InlineData(500000, 30000, "COD")]
    [InlineData(0, 30000, "COD")]
    [InlineData(500000, 0, "Chuyển khoản")]
    public async Task Rendered_label_keeps_cod_and_shipping_fee_separate(int cod, int fee, string paymentMethod)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DonHang).Assembly.GetName().Name,
            EnvironmentName = "Production"
        });
        builder.Services.AddControllersWithViews();
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var engine = scope.ServiceProvider.GetRequiredService<IRazorViewEngine>();
        var result = engine.GetView(null, "/Views/Customer/PrintLabel.cshtml", true);
        Assert.True(result.Success, string.Join(", ", result.SearchedLocations ?? new string[0]));
        using var output = new StringWriter();
        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = new DonHang { MaDonHang = "DH-TEST", SoTienCOD = cod, PhiGiaoHang = fee, HinhThucThanhToan = paymentMethod }
        };
        var context = new ViewContext(action, result.View, viewData,
            new TempDataDictionary(http, new TestTempDataProvider()), output, new HtmlHelperOptions());
        await result.View.RenderAsync(context);
        var html = output.ToString();
        var codBlock = Regex.Match(html, @"TIỀN THU HỘ \(COD\)</div>\s*<strong[^>]*>(.*?)</strong>", RegexOptions.Singleline);
        var feeBlock = Regex.Match(html, @"PHÍ VẬN CHUYỂN \(RIÊNG\)</div>\s*<strong[^>]*>(.*?)</strong>", RegexOptions.Singleline);
        Assert.True(codBlock.Success);
        Assert.True(feeBlock.Success);
        Assert.Equal(cod.ToString("N0", CultureInfo.CurrentCulture) + " đ", codBlock.Groups[1].Value.Trim());
        Assert.Equal(fee.ToString("N0", CultureInfo.CurrentCulture) + " đ", feeBlock.Groups[1].Value.Trim());
    }
}
