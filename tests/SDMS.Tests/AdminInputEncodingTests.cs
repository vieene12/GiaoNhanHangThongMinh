using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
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

public class AdminInputEncodingTests
{
    private sealed class TempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    [Theory]
    [InlineData("Customers")]
    [InlineData("Staff")]
    [InlineData("Categories")]
    [InlineData("Routes")]
    [InlineData("Warehouses")]
    public async Task Edit_buttons_keep_quotes_and_html_inside_json_strings(string viewName)
    {
        const string input = "O'Brien\");alert(1);// <img src=x> & \"quoted\"\nnext";
        object model = viewName switch
        {
            "Customers" => new[] { new KhachHang { MaKhachHang = "KH_TEST", HoTen = input } },
            "Staff" => new[] { new NhanVien { MaNhanVien = "NV_TEST", HoTen = input } },
            "Categories" => new[] { new NhomHang { MaNhomHang = "NH_TEST", TenNhomHang = input } },
            "Routes" => new[] { new TuyenGiao { MaTuyen = "T_TEST", TenTuyen = input } },
            "Warehouses" => new[] { new KhoHang { MaKhoHang = "K_TEST", TenKho = input } },
            _ => throw new ArgumentException(viewName)
        };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DonHang).Assembly.GetName().Name, EnvironmentName = "Production"
        });
        builder.Services.AddControllersWithViews();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "Render test"));
        var routes = new RouteData();
        routes.Values["controller"] = "Admin";
        routes.Values["action"] = viewName;
        var action = new ActionContext(http, routes, new ActionDescriptor());
        var view = scope.ServiceProvider.GetRequiredService<IRazorViewEngine>()
            .GetView(null, $"/Views/Admin/{viewName}.cshtml", false);
        Assert.True(view.Success);
        using var output = new StringWriter();
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        await view.View.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(http, new TempDataProvider()), output, new HtmlHelperOptions()));
        var handler = Regex.Match(output.ToString(), "onclick=\"openEdit\\w+Modal\\((.*?)\\)\"", RegexOptions.Singleline);
        Assert.True(handler.Success);
        using var args = JsonDocument.Parse("[" + WebUtility.HtmlDecode(handler.Groups[1].Value) + "]");
        Assert.Equal(input, args.RootElement[1].GetString());
    }
}
