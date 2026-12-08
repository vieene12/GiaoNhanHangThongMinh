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
    [InlineData(typeof(ShipperController), RoleNames.Shipper, true)]
    [InlineData(typeof(ShipperController), RoleNames.Admin, false)]
    [InlineData(typeof(ShipperController), RoleNames.Customer, false)]
    [InlineData(typeof(WarehouseController), RoleNames.Admin, true)]
    [InlineData(typeof(WarehouseController), RoleNames.Shipper, false)]
    [InlineData(typeof(WarehouseController), RoleNames.Customer, false)]
    [InlineData(typeof(InterWarehouseController), RoleNames.Shipper, true)]
    [InlineData(typeof(InterWarehouseController), RoleNames.Admin, false)]
    [InlineData(typeof(InterWarehouseController), RoleNames.Customer, false)]
    [InlineData(typeof(AdminController), RoleNames.Admin, true)]
    [InlineData(typeof(AdminController), RoleNames.Shipper, false)]
    [InlineData(typeof(AdminController), RoleNames.Customer, false)]
    public void Three_roles_keep_warehouse_confirmation_exclusive_to_admin(Type controller, string role, bool allowed)
    {
        var authorization = controller.GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>().Single();
        Assert.Equal(allowed, authorization.Roles!.Split(',').Contains(role));
    }

    [Theory]
    [InlineData(typeof(ShipperController))]
    [InlineData(typeof(WarehouseController))]
    [InlineData(typeof(InterWarehouseController))]
    [InlineData(typeof(AdminController))]
    public void Operational_controllers_recheck_employee_status_on_every_request(Type controller)
    {
        Assert.True(Attribute.IsDefined(controller, typeof(ActiveOperationalEmployeeAttribute)));
    }
}
