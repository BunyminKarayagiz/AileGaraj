using System.Reflection;
using System.Security.Claims;
using AileGaraj.Api.Authorization;
using AileGaraj.Api.Controllers;
using AileGaraj.Api.Data;
using AileGaraj.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace AileGaraj.Api.Tests;

public class FamilyAuthorizationTests
{
    public static IEnumerable<object[]> DefaultPermissionCases =>
        PermissionDefaults.Values.Select(permission =>
            new object[] { permission.Key, permission.Value });

    public static IEnumerable<object[]> FamilyPermissionEndpointCases =>
        new[]
        {
            (typeof(VehiclesController), nameof(VehiclesController.GetVehicles), PermissionCodes.VehicleView),
            (typeof(VehiclesController), nameof(VehiclesController.CreateVehicle), PermissionCodes.VehicleEdit),
            (typeof(VehiclesController), nameof(VehiclesController.UpdateVehicle), PermissionCodes.VehicleEdit),
            (typeof(VehiclesController), nameof(VehiclesController.DeactivateVehicle), PermissionCodes.VehicleEdit),
            (typeof(ReservationsController), nameof(ReservationsController.CreateReservation), PermissionCodes.ReservationCreate),
            (typeof(ExpensesController), nameof(ExpensesController.CreateExpense), PermissionCodes.ExpenseCreate),
            (typeof(ExpenseCategoriesController), nameof(ExpenseCategoriesController.GetCategories), PermissionCodes.ExpenseCategoryView),
            (typeof(ExpenseCategoriesController), nameof(ExpenseCategoriesController.CreateCategory), PermissionCodes.ExpenseCategoryCreate),
            (typeof(ExpenseCategoriesController), nameof(ExpenseCategoriesController.UpdateCategory), PermissionCodes.ExpenseCategoryEdit),
            (typeof(ExpenseCategoriesController), nameof(ExpenseCategoriesController.DeactivateCategory), PermissionCodes.ExpenseCategoryEdit),
            (typeof(ExpenseCategoriesController), nameof(ExpenseCategoriesController.ActivateCategory), PermissionCodes.ExpenseCategoryEdit)
        }.SelectMany(endpoint => new[]
        {
            new object[] { endpoint.Item1, endpoint.Item2, endpoint.Item3, true },
            new object[] { endpoint.Item1, endpoint.Item2, endpoint.Item3, false }
        });

    [Theory]
    [MemberData(nameof(DefaultPermissionCases))]
    public async Task HasPermissionAsync_UsesConfiguredDefaultForEveryPermission(
        string permissionCode,
        bool expected)
    {
        var (context, user, _) = await CreateMemberContextAsync();
        await using var _ = context;
        var service = new FamilyAuthorizationService(context);

        var result = await service.HasPermissionAsync(
            CreatePrincipal(user.Id),
            permissionCode);

        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task HasPermissionAsync_ExplicitAllowAndDenyOverrideDefaults()
    {
        var (context, user, membership) = await CreateMemberContextAsync();
        await using var _ = context;
        context.FamilyMemberPermissions.AddRange(
            new FamilyMemberPermission
            {
                FamilyMemberId = membership.Id,
                PermissionCode = PermissionCodes.ReservationCreate,
                IsAllowed = false
            },
            new FamilyMemberPermission
            {
                FamilyMemberId = membership.Id,
                PermissionCode = PermissionCodes.VehicleEdit,
                IsAllowed = true
            });
        await context.SaveChangesAsync();
        var service = new FamilyAuthorizationService(context);
        var userPrincipal = CreatePrincipal(user.Id);

        var defaultAllowedButDenied = await service.HasPermissionAsync(
            userPrincipal,
            PermissionCodes.ReservationCreate);
        var defaultDeniedButAllowed = await service.HasPermissionAsync(
            userPrincipal,
            PermissionCodes.VehicleEdit);

        Assert.False(defaultAllowedButDenied);
        Assert.True(defaultDeniedButAllowed);
    }

    [Theory]
    [InlineData(FamilyRoles.Admin, true)]
    [InlineData(FamilyRoles.Member, false)]
    public async Task HasPermissionAsync_UsesExplicitDenialForFamilyRoles(
        string role,
        bool expected)
    {
        var (context, user, membership) = await CreateMemberContextAsync(role);
        await using var _ = context;
        context.FamilyMemberPermissions.Add(new FamilyMemberPermission
        {
            FamilyMemberId = membership.Id,
            PermissionCode = PermissionCodes.VehicleEdit,
            IsAllowed = false
        });
        await context.SaveChangesAsync();
        var service = new FamilyAuthorizationService(context);

        var result = await service.HasPermissionAsync(
            CreatePrincipal(user.Id),
            PermissionCodes.VehicleEdit);

        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task HasPermissionAsync_SuperAdminWithMembershipBypassesExplicitDenial()
    {
        var (context, user, membership) = await CreateMemberContextAsync();
        await using var _ = context;
        context.FamilyMemberPermissions.Add(new FamilyMemberPermission
        {
            FamilyMemberId = membership.Id,
            PermissionCode = PermissionCodes.VehicleEdit,
            IsAllowed = false
        });
        await context.SaveChangesAsync();
        var service = new FamilyAuthorizationService(context);

        var result = await service.HasPermissionAsync(
            CreatePrincipal(user.Id, "SuperAdmin"),
            PermissionCodes.VehicleEdit);

        Assert.True(result);
    }

    [Fact]
    public async Task HasPermissionAsync_WithoutActiveMembership_DeniesAccess()
    {
        await using var context = CreateContext();
        var service = new FamilyAuthorizationService(context);

        var result = await service.HasPermissionAsync(
            CreatePrincipal("user-without-membership"),
            PermissionCodes.ReservationCreate);

        Assert.False(result);
    }

    [Theory]
    [MemberData(nameof(FamilyPermissionEndpointCases))]
    public async Task FamilyPermissionPolicy_UsesControllerPermissionForAllowAndDeny(
        Type controllerType,
        string actionName,
        string permissionCode,
        bool isGranted)
    {
        var action = controllerType.GetMethod(actionName);
        Assert.NotNull(action);
        var permissionAttribute =
            action!.GetCustomAttribute<FamilyPermissionAttribute>();
        Assert.NotNull(permissionAttribute);
        var policyName = permissionAttribute!.Policy!;
        Assert.Equal(
            $"{FamilyPermissionPolicyProvider.PolicyPrefix}{permissionCode}",
            policyName);

        var authorization = new Mock<IFamilyAuthorizationService>();
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                permissionCode))
            .ReturnsAsync(isGranted);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider>(
            new FamilyPermissionPolicyProvider(
                Options.Create(new AuthorizationOptions())));
        services.AddSingleton<IAuthorizationHandler>(
            new FamilyPermissionHandler(authorization.Object));

        using var provider = services.BuildServiceProvider();
        var authorizationService =
            provider.GetRequiredService<IAuthorizationService>();
        var result = await authorizationService.AuthorizeAsync(
            CreatePrincipal("permission-test-user"),
            resource: null,
            policyName);

        Assert.Equal(isGranted, result.Succeeded);
        authorization.Verify(
            service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                permissionCode),
            Times.Once);
    }

    [Fact]
    public async Task FamilyPermissionPolicy_RejectsUnauthenticatedUser()
    {
        var permissionAttribute = typeof(VehiclesController)
            .GetMethod(nameof(VehiclesController.GetVehicles))!
            .GetCustomAttribute<FamilyPermissionAttribute>()!;
        var authorization = new Mock<IFamilyAuthorizationService>();
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.VehicleView))
            .ReturnsAsync(true);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider>(
            new FamilyPermissionPolicyProvider(
                Options.Create(new AuthorizationOptions())));
        services.AddSingleton<IAuthorizationHandler>(
            new FamilyPermissionHandler(authorization.Object));

        using var provider = services.BuildServiceProvider();
        var authorizationService =
            provider.GetRequiredService<IAuthorizationService>();
        var result = await authorizationService.AuthorizeAsync(
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null,
            permissionAttribute.Policy!);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void PermissionDefaults_ContainsEveryPermissionCode()
    {
        var permissionCodes = typeof(PermissionCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && !field.IsInitOnly)
            .Select(field => (string)field.GetRawConstantValue()!)
            .OrderBy(code => code, StringComparer.Ordinal);

        Assert.Equal(
            permissionCodes,
            PermissionDefaults.Values.Keys.OrderBy(
                code => code,
                StringComparer.Ordinal));
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task<(ApplicationDbContext Context, ApplicationUser User, FamilyMember Membership)>
        CreateMemberContextAsync(string role = FamilyRoles.Member)
    {
        var context = CreateContext();
        var user = new ApplicationUser
        {
            Id = $"user-{Guid.NewGuid():N}",
            UserName = "permission-test-user",
            FirstName = "Permission",
            LastName = "Tester",
            PhoneNumber = "5551234567"
        };
        var family = new Family
        {
            Id = 1,
            Name = "Permission test family",
            CreatedByUserId = user.Id,
            CreatedByUser = user
        };
        var membership = new FamilyMember
        {
            Id = 1,
            FamilyId = family.Id,
            Family = family,
            UserId = user.Id,
            User = user,
            Role = role,
            FirstNameSnapshot = user.FirstName,
            LastNameSnapshot = user.LastName
        };

        context.Users.Add(user);
        context.Families.Add(family);
        context.FamilyMembers.Add(membership);
        await context.SaveChangesAsync();

        return (context, user, membership);
    }

    private static ClaimsPrincipal CreatePrincipal(
        string userId,
        string? role = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId)
        };

        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role));

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, authenticationType: "test"));
    }
}
