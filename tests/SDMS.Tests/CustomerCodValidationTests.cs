using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using SDMS.Controllers;
using SDMS.Models;
using Xunit;

namespace SDMS.Tests;

public class CustomerCodValidationTests
{
    [Theory]
    [InlineData("1.005")]
    [InlineData("0.001")]
    [InlineData("-1")]
    [InlineData("1000000000.01")]
    public async Task Invalid_cod_is_rejected_before_accessing_the_database(string amount)
    {
        var controller = new CustomerController(null!);
        var result = await controller.CreateOrder(new DonHang { SoTienCOD = decimal.Parse(amount, CultureInfo.InvariantCulture) }, null);
        Assert.Contains("COD", (string)Assert.IsType<BadRequestObjectResult>(result).Value!);
    }

    [Theory]
    [InlineData("SoTienCOD")]
    [InlineData("order.SoTienCOD")]
    public async Task Invalid_binding_cannot_silently_become_zero_cod(string field)
    {
        var controller = new CustomerController(null!);
        controller.ModelState.AddModelError(field, "Not a decimal amount");
        var result = await controller.CreateOrder(new DonHang { SoTienCOD = 0 }, null);
        Assert.Contains("COD", (string)Assert.IsType<BadRequestObjectResult>(result).Value!);
    }
}
