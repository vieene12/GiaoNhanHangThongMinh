using System;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using SDMS.Controllers;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class ShipperAuthorizationTests
{
    [Theory]
    [InlineData(typeof(ShipperController), RoleNames.WarehouseShipper, true)]
    [InlineData(typeof(ShipperController), RoleNames.InterWarehouseShipper, false)]
    [InlineData(typeof(WarehouseController), RoleNames.WarehouseShipper, true)]
    [InlineData(typeof(WarehouseController), RoleNames.InterWarehouseShipper, false)]
    [InlineData(typeof(InterWarehouseController), RoleNames.InterWarehouseShipper, true)]
    [InlineData(typeof(InterWarehouseController), RoleNames.WarehouseShipper, false)]
    [InlineData(typeof(AdminController), RoleNames.WarehouseShipper, false)]
    [InlineData(typeof(AdminController), RoleNames.InterWarehouseShipper, false)]
    public void Controllers_keep_shipper_permissions_separate(Type controller, string role, bool allowed)
    {
        var authorization = controller.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().Single();
        Assert.Equal(allowed, authorization.Roles!.Split(',').Contains(role));
    }

    [Theory]
    [InlineData(typeof(ShipperController))]
    [InlineData(typeof(WarehouseController))]
    [InlineData(typeof(InterWarehouseController))]
    public void Operational_controllers_recheck_employee_status_on_every_request(Type controller)
    {
        Assert.True(Attribute.IsDefined(controller, typeof(ActiveOperationalEmployeeAttribute)));
    }
}
