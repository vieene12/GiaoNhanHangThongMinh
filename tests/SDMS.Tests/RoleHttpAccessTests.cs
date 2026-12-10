#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SDMS.Controllers;
using Xunit;

namespace SDMS.Tests;

public class RoleHttpAccessTests
{
    private sealed class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();
            if (role.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "test"),
                new Claim(ClaimTypes.Role, role) }, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    [Theory]
    [InlineData("Customer", "/Cod/Declare")]
    [InlineData("Admin", "/Cod/Declare")]
    [InlineData("Shipper", "/Cod/Record")]
    [InlineData("Customer", "/Cod/Record")]
    [InlineData("Shipper", "/Cod/Confirm")]
    [InlineData("Customer", "/Cod/Confirm")]
    [InlineData("Customer", "/Cod/Cancel")]
    [InlineData("WarehouseShipper", "/Cod/Declare")]
    [InlineData(null, "/Cod/Declare")]
    [InlineData("Shipper", "/Warehouse/ConfirmReceipt")]
    [InlineData("Shipper", "/Warehouse/ReceiveTaskReturn")]
    [InlineData("Customer", "/Warehouse/ReceiveTaskReturn")]
    [InlineData("Customer", "/Admin/CloseShift")]
    [InlineData("Shipper", "/Admin/ExtendShift")]
    [InlineData("Shipper", "/Admin/ApproveTaskHandover")]
    [InlineData("Admin", "/Shipper/CheckIn")]
    [InlineData("Admin", "/Shipper/CheckOut")]
    [InlineData("Customer", "/Shipper/ReceiveTaskHandover")]
    [InlineData("Customer", "/Admin/AssignSenderReturn")]
    [InlineData("Shipper", "/Warehouse/ConfirmInspection")]
    [InlineData("Shipper", "/Warehouse/ReturnAtCounter")]
    [InlineData("Admin", "/Customer/ConfirmFee")]
    [InlineData("Shipper", "/Customer/ConfirmFee")]
    [InlineData("Customer", "/Warehouse/ConfirmInspection")]
    [InlineData("Customer", "/Warehouse/ReturnAtCounter")]
    [InlineData("Shipper", "/Warehouse/ConfirmDeliveryExport")]
    [InlineData("Shipper", "/Warehouse/ConfirmTransferExport")]
    [InlineData("Shipper", "/Warehouse/ConfirmTransferReceipt")]
    [InlineData("Shipper", "/Warehouse/ConfirmFailedDeliveryReturn")]
    [InlineData("Shipper", "/Warehouse/RecallDeliveryExport")]
    [InlineData("Customer", "/Warehouse/ConfirmDeliveryExport")]
    [InlineData("Customer", "/Admin/AssignDelivery")]
    [InlineData("Customer", "/Shipper/ScanToPickUp")]
    [InlineData("Customer", "/InterWarehouse/AcceptTransfer")]
    [InlineData("Admin", "/Shipper/ScanToPickUp")]
    [InlineData("Admin", "/InterWarehouse/AcceptTransfer")]
    [InlineData("WarehouseShipper", "/Warehouse/ConfirmReceipt")]
    [InlineData("InterWarehouseShipper", "/InterWarehouse/AcceptTransfer")]
    [InlineData(null, "/Warehouse/ConfirmReceipt")]
    public async Task Unauthorized_http_commands_are_rejected_before_any_database_access(string? role, string path)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(AdminController).Assembly);
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("Test", _ => { });
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllerRoute("default", "{controller}/{action}/{id?}");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new System.Uri(app.Urls.Single()) };
        if (role != null) client.DefaultRequestHeaders.Add("X-Test-Role", role);
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(role == null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, response.StatusCode);
    }
}
