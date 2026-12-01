using System.Security.Claims;
using AileGaraj.Api.Authorization;
using AileGaraj.Api.Controllers;
using AileGaraj.Api.Data;
using AileGaraj.Api.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace AileGaraj.Api.Tests;

public class ReportsControllerTests
{
    [Fact]
    public async Task GetOverview_WithoutAnyViewPermission_ReturnsForbid()
    {
        await using var context = CreateContext();
        var authorization = CreateAuthorization(grantedPermission: null);
        var controller = CreateController(context, authorization);

        var result = await controller.GetOverview(
            startDate: null,
            endDate: null,
            vehicleId: null,
            familyMemberId: null,
            categoryId: null);

        Assert.IsType<ForbidResult>(result);
    }

    [Theory]
    [InlineData(PermissionCodes.ExpenseViewOwn)]
    [InlineData(PermissionCodes.ExpenseViewOthers)]
    [InlineData(PermissionCodes.ReservationViewOwn)]
    [InlineData(PermissionCodes.ReservationViewOthers)]
    public async Task GetOverview_AnyViewPermissionAllowsReport(
        string grantedPermission)
    {
        await using var context = CreateContext();
        var authorization = CreateAuthorization(grantedPermission);
        var controller = CreateController(context, authorization);

        var result = await controller.GetOverview(
            startDate: null,
            endDate: null,
            vehicleId: null,
            familyMemberId: null,
            categoryId: null);

        Assert.IsType<OkObjectResult>(result);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static Mock<IFamilyAuthorizationService> CreateAuthorization(
        string? grantedPermission)
    {
        var authorization = new Mock<IFamilyAuthorizationService>();
        var permissionCodes = new[]
        {
            PermissionCodes.ExpenseViewOwn,
            PermissionCodes.ExpenseViewOthers,
            PermissionCodes.ReservationViewOwn,
            PermissionCodes.ReservationViewOthers
        };

        foreach (var permissionCode in permissionCodes)
        {
            authorization
                .Setup(service => service.HasPermissionAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    permissionCode))
                .ReturnsAsync(permissionCode == grantedPermission);
        }

        return authorization;
    }

    private static ReportsController CreateController(
        ApplicationDbContext context,
        Mock<IFamilyAuthorizationService> authorization)
    {
        var controller = new ReportsController(context, authorization.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        controller.HttpContext.Items["CurrentMembership"] = new FamilyMember
        {
            Id = 1,
            FamilyId = 1,
            UserId = "report-user"
        };

        return controller;
    }
}
