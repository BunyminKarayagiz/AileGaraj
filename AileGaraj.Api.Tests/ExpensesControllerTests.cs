using System.Security.Claims;
using AileGaraj.Api.Authorization;
using AileGaraj.Api.Controllers;
using AileGaraj.Api.Data;
using AileGaraj.Api.DTOs.Expenses;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace AileGaraj.Api.Tests;

public class ExpensesControllerTests
{
    [Fact]
    public async Task GetExpenses_ReturnsOnlyActiveExpensesFromCurrentFamily()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var authorization = CreateAuthorization(viewOwn: true, viewOthers: true);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.GetExpenses();

        var response = Assert.IsType<OkObjectResult>(result);
        var expenses = Assert.IsType<List<ExpenseResponse>>(response.Value);

        Assert.Equal(
            new[] { 101, 102 },
            expenses.Select(expense => expense.Id).OrderBy(id => id));
    }

    [Fact]
    public async Task GetExpenses_WithOwnPermissionOnly_HidesOtherMembersExpenses()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var authorization = CreateAuthorization(viewOwn: true, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.GetExpenses();

        var response = Assert.IsType<OkObjectResult>(result);
        var expenses = Assert.IsType<List<ExpenseResponse>>(response.Value);

        Assert.Equal(new[] { 101 }, expenses.Select(expense => expense.Id));
    }

    [Fact]
    public async Task GetExpenses_WithoutViewPermissions_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.GetExpenses();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task CreateExpense_WithVehicleFromAnotherFamily_ReturnsBadRequest()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.CreateExpense(CreateRequest(
            vehicleId: data.OtherFamilyVehicle.Id,
            paidByMemberId: data.CurrentMembership.Id,
            categoryId: data.CurrentFamilyCategory.Id));

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(4, await context.Expenses.CountAsync());
    }

    [Fact]
    public async Task CreateExpense_WithPayerFromAnotherFamily_ReturnsBadRequest()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.CreateExpense(CreateRequest(
            vehicleId: data.CurrentFamilyVehicle.Id,
            paidByMemberId: data.OtherFamilyMember.Id,
            categoryId: data.CurrentFamilyCategory.Id));

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(4, await context.Expenses.CountAsync());
    }

    [Fact]
    public async Task CreateExpense_WithCategoryFromAnotherFamily_ReturnsBadRequest()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.CreateExpense(CreateRequest(
            vehicleId: data.CurrentFamilyVehicle.Id,
            paidByMemberId: data.CurrentMembership.Id,
            categoryId: data.OtherFamilyCategory.Id));

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(4, await context.Expenses.CountAsync());
    }

    [Fact]
    public async Task UpdateExpense_FromAnotherFamily_ReturnsNotFound()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: true, viewOthers: true),
            data.CurrentMembership);

        var result = await controller.UpdateExpense(201, new UpdateExpenseRequest
        {
            VehicleId = data.CurrentFamilyVehicle.Id,
            PaidByFamilyMemberId = data.CurrentMembership.Id,
            ExpenseCategoryId = data.CurrentFamilyCategory.Id,
            Amount = 25,
            ExpenseDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc),
            Description = "Changed"
        });

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task UpdateExpense_OtherMemberPermissionAllowsRequestToReachValidation()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var authorization = CreateAuthorization(
            viewOwn: false,
            viewOthers: false,
            editOthers: true);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.UpdateExpense(102, new UpdateExpenseRequest
        {
            VehicleId = data.CurrentFamilyVehicle.Id,
            PaidByFamilyMemberId = data.CurrentMembership.Id,
            ExpenseCategoryId = data.CurrentFamilyCategory.Id,
            Amount = 0,
            ExpenseDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc)
        });

        Assert.IsType<BadRequestObjectResult>(result);
        authorization.Verify(
            service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ExpenseEditOthers),
            Times.Once);
    }

    [Fact]
    public async Task UpdateExpense_OwnExpenseWithoutEditPermission_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.UpdateExpense(101, new UpdateExpenseRequest
        {
            VehicleId = data.CurrentFamilyVehicle.Id,
            PaidByFamilyMemberId = data.CurrentMembership.Id,
            ExpenseCategoryId = data.CurrentFamilyCategory.Id,
            Amount = 25,
            ExpenseDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc)
        });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DeactivateExpense_FromAnotherFamily_ReturnsNotFound()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: true, viewOthers: true),
            data.CurrentMembership);

        var result = await controller.DeactivateExpense(201);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task DeactivateExpense_OwnExpenseWithoutEditPermission_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedExpensesAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.DeactivateExpense(101);

        Assert.IsType<ForbidResult>(result);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static Mock<IFamilyAuthorizationService> CreateAuthorization(
        bool viewOwn,
        bool viewOthers,
        bool editOwn = false,
        bool editOthers = false)
    {
        var authorization = new Mock<IFamilyAuthorizationService>();
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ExpenseViewOwn))
            .ReturnsAsync(viewOwn);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ExpenseViewOthers))
            .ReturnsAsync(viewOthers);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ExpenseEditOwn))
            .ReturnsAsync(editOwn);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ExpenseEditOthers))
            .ReturnsAsync(editOthers);

        return authorization;
    }

    private static ExpensesController CreateController(
        ApplicationDbContext context,
        Mock<IFamilyAuthorizationService> authorization,
        FamilyMember currentMembership)
    {
        var controller = new ExpensesController(
            context,
            authorization.Object,
            new NotificationService(context))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        controller.HttpContext.Items["CurrentMembership"] = currentMembership;

        return controller;
    }

    private static CreateExpenseRequest CreateRequest(
        int vehicleId,
        int paidByMemberId,
        int categoryId) =>
        new()
        {
            VehicleId = vehicleId,
            PaidByFamilyMemberId = paidByMemberId,
            ExpenseCategoryId = categoryId,
            Amount = 25,
            ExpenseDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc),
            Description = "Test expense"
        };

    private static async Task<ExpenseTestData> SeedExpensesAsync(
        ApplicationDbContext context)
    {
        var currentUser = CreateUser("current-user");
        var otherMemberUser = CreateUser("other-member");
        var otherFamilyUser = CreateUser("other-family-user");
        context.Users.AddRange(currentUser, otherMemberUser, otherFamilyUser);

        var currentFamily = new Family
        {
            Id = 1,
            Name = "Current family",
            CreatedByUserId = currentUser.Id,
            CreatedByUser = currentUser
        };
        var otherFamily = new Family
        {
            Id = 2,
            Name = "Other family",
            CreatedByUserId = otherFamilyUser.Id,
            CreatedByUser = otherFamilyUser
        };
        context.Families.AddRange(currentFamily, otherFamily);

        var currentMembership = CreateMember(1, currentFamily, currentUser);
        var otherMember = CreateMember(2, currentFamily, otherMemberUser);
        var otherFamilyMember = CreateMember(3, otherFamily, otherFamilyUser);
        context.FamilyMembers.AddRange(
            currentMembership,
            otherMember,
            otherFamilyMember);

        var currentVehicle = CreateVehicle(1, currentFamily, "AA-001");
        var otherFamilyVehicle = CreateVehicle(2, otherFamily, "BB-002");
        context.Vehicles.AddRange(currentVehicle, otherFamilyVehicle);

        var currentCategory = CreateCategory(1, currentFamily, currentMembership);
        var otherFamilyCategory =
            CreateCategory(2, otherFamily, otherFamilyMember);
        context.ExpenseCategories.AddRange(currentCategory, otherFamilyCategory);

        var inactiveExpense = CreateExpense(
            103,
            currentVehicle,
            otherMember,
            otherMember,
            currentCategory);
        inactiveExpense.IsActive = false;

        context.Expenses.AddRange(
            CreateExpense(
                101,
                currentVehicle,
                currentMembership,
                currentMembership,
                currentCategory),
            CreateExpense(
                102,
                currentVehicle,
                otherMember,
                otherMember,
                currentCategory),
            inactiveExpense,
            CreateExpense(
                201,
                otherFamilyVehicle,
                otherFamilyMember,
                otherFamilyMember,
                otherFamilyCategory));

        await context.SaveChangesAsync();

        return new ExpenseTestData(
            currentMembership,
            otherFamilyMember,
            currentVehicle,
            otherFamilyVehicle,
            currentCategory,
            otherFamilyCategory);
    }

    private static ApplicationUser CreateUser(string id) =>
        new()
        {
            Id = id,
            UserName = id,
            NormalizedUserName = id.ToUpperInvariant(),
            Email = $"{id}@example.com",
            NormalizedEmail = $"{id}@example.com".ToUpperInvariant(),
            FirstName = id,
            LastName = "Test",
            PhoneNumber = "5551234567"
        };

    private static FamilyMember CreateMember(
        int id,
        Family family,
        ApplicationUser user) =>
        new()
        {
            Id = id,
            FamilyId = family.Id,
            Family = family,
            UserId = user.Id,
            User = user,
            FirstNameSnapshot = user.FirstName,
            LastNameSnapshot = user.LastName
        };

    private static Vehicle CreateVehicle(
        int id,
        Family family,
        string plateNumber) =>
        new()
        {
            Id = id,
            FamilyId = family.Id,
            Family = family,
            Brand = "Test",
            Model = "Car",
            PlateNumber = plateNumber,
            ModelYear = 2024,
            FuelType = "Gasoline"
        };

    private static ExpenseCategory CreateCategory(
        int id,
        Family family,
        FamilyMember createdBy) =>
        new()
        {
            Id = id,
            FamilyId = family.Id,
            Family = family,
            CreatedByFamilyMemberId = createdBy.Id,
            CreatedByFamilyMember = createdBy,
            Name = $"Category {id}"
        };

    private static Expense CreateExpense(
        int id,
        Vehicle vehicle,
        FamilyMember createdBy,
        FamilyMember paidBy,
        ExpenseCategory category) =>
        new()
        {
            Id = id,
            VehicleId = vehicle.Id,
            Vehicle = vehicle,
            CreatedByFamilyMemberId = createdBy.Id,
            CreatedByFamilyMember = createdBy,
            PaidByFamilyMemberId = paidBy.Id,
            PaidByFamilyMember = paidBy,
            ExpenseCategoryId = category.Id,
            ExpenseCategory = category,
            Amount = 25,
            ExpenseDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc),
            Description = $"Expense {id}"
        };

    private sealed record ExpenseTestData(
        FamilyMember CurrentMembership,
        FamilyMember OtherFamilyMember,
        Vehicle CurrentFamilyVehicle,
        Vehicle OtherFamilyVehicle,
        ExpenseCategory CurrentFamilyCategory,
        ExpenseCategory OtherFamilyCategory);
}
