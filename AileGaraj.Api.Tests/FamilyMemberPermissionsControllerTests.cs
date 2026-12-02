using System.Security.Claims;
using AileGaraj.Api.Controllers;
using AileGaraj.Api.Data;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AileGaraj.Api.Tests;

public class FamilyMemberPermissionsControllerTests
{
    [Fact]
    public async Task UpdatePermissions_AcceptsAndStoresEveryKnownPermission()
    {
        var data = await CreatePermissionManagementDataAsync();
        await using var context = data.Context;
        var controller = CreateController(context, data.AdminUser.Id);
        var requested = PermissionDefaults.Values
            .Select(permission => new MemberPermissionItem
            {
                PermissionCode = permission.Key,
                IsAllowed = !permission.Value
            })
            .ToList();

        var result = await controller.UpdatePermissions(
            data.Family.Id,
            data.TargetMember.Id,
            new UpdateMemberPermissionsRequest { Permissions = requested });

        Assert.IsType<OkObjectResult>(result);

        var savedPermissions = await context.FamilyMemberPermissions
            .Where(permission =>
                permission.FamilyMemberId == data.TargetMember.Id)
            .ToDictionaryAsync(
                permission => permission.PermissionCode,
                permission => permission.IsAllowed);

        Assert.Equal(PermissionDefaults.Values.Count, savedPermissions.Count);
        foreach (var permission in requested)
        {
            Assert.Equal(
                permission.IsAllowed,
                savedPermissions[permission.PermissionCode]);
        }

        var notification = Assert.Single(await context.Notifications.ToListAsync());
        Assert.Equal(data.TargetUser.Id, notification.UserId);
        Assert.Equal(
            NotificationTypes.FamilyMemberPermissionsChanged,
            notification.Type);
    }

    [Fact]
    public async Task UpdatePermissions_WhenEffectiveValuesDoNotChange_SendsNoNotification()
    {
        var data = await CreatePermissionManagementDataAsync();
        await using var context = data.Context;
        var controller = CreateController(context, data.AdminUser.Id);
        var requested = PermissionDefaults.Values
            .Select(permission => new MemberPermissionItem
            {
                PermissionCode = permission.Key,
                IsAllowed = permission.Value
            })
            .ToList();

        var result = await controller.UpdatePermissions(
            data.Family.Id,
            data.TargetMember.Id,
            new UpdateMemberPermissionsRequest { Permissions = requested });

        Assert.IsType<OkObjectResult>(result);
        Assert.Empty(await context.Notifications.ToListAsync());
    }

    [Fact]
    public async Task UpdatePermissions_RejectsUnknownPermissionCode()
    {
        var data = await CreatePermissionManagementDataAsync();
        await using var context = data.Context;
        var controller = CreateController(context, data.AdminUser.Id);

        var result = await controller.UpdatePermissions(
            data.Family.Id,
            data.TargetMember.Id,
            new UpdateMemberPermissionsRequest
            {
                Permissions =
                [
                    new MemberPermissionItem
                    {
                        PermissionCode = "Unknown.Permission",
                        IsAllowed = true
                    }
                ]
            });

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Empty(await context.FamilyMemberPermissions.ToListAsync());
    }

    [Fact]
    public async Task UpdatePermissions_RejectsNonAdminMember()
    {
        var data = await CreatePermissionManagementDataAsync();
        await using var context = data.Context;
        var controller = CreateController(context, data.TargetUser.Id);

        var result = await controller.UpdatePermissions(
            data.Family.Id,
            data.TargetMember.Id,
            new UpdateMemberPermissionsRequest
            {
                Permissions =
                [
                    new MemberPermissionItem
                    {
                        PermissionCode = PermissionCodes.VehicleEdit,
                        IsAllowed = true
                    }
                ]
            });

        Assert.IsType<ForbidResult>(result);
        Assert.Empty(await context.FamilyMemberPermissions.ToListAsync());
    }

    private static FamilyMemberPermissionsController CreateController(
        ApplicationDbContext context,
        string userId)
    {
        var controller = new FamilyMemberPermissionsController(
            context,
            new NotificationService(context))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(
                        new ClaimsIdentity(
                            [new Claim(ClaimTypes.NameIdentifier, userId)],
                            authenticationType: "test"))
                }
            }
        };

        return controller;
    }

    private static async Task<PermissionManagementData>
        CreatePermissionManagementDataAsync()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var context = new ApplicationDbContext(options);
        var adminUser = CreateUser("family-admin");
        var targetUser = CreateUser("family-member");
        var family = new Family
        {
            Id = 1,
            Name = "Permission family",
            CreatedByUserId = adminUser.Id,
            CreatedByUser = adminUser
        };
        var adminMember = CreateMember(
            1,
            family,
            adminUser,
            FamilyRoles.Admin);
        var targetMember = CreateMember(
            2,
            family,
            targetUser,
            FamilyRoles.Member);

        context.Users.AddRange(adminUser, targetUser);
        context.Families.Add(family);
        context.FamilyMembers.AddRange(adminMember, targetMember);
        await context.SaveChangesAsync();

        return new PermissionManagementData(
            context,
            family,
            adminUser,
            targetUser,
            targetMember);
    }

    private static ApplicationUser CreateUser(string id) =>
        new()
        {
            Id = id,
            UserName = id,
            FirstName = id,
            LastName = "Test",
            PhoneNumber = "5551234567"
        };

    private static FamilyMember CreateMember(
        int id,
        Family family,
        ApplicationUser user,
        string role) =>
        new()
        {
            Id = id,
            FamilyId = family.Id,
            Family = family,
            UserId = user.Id,
            User = user,
            Role = role,
            FirstNameSnapshot = user.FirstName,
            LastNameSnapshot = user.LastName
        };

    private sealed record PermissionManagementData(
        ApplicationDbContext Context,
        Family Family,
        ApplicationUser AdminUser,
        ApplicationUser TargetUser,
        FamilyMember TargetMember);
}
