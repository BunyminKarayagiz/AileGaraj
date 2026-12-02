using System.Security.Claims;
using AileGaraj.Api.Authorization;
using AileGaraj.Api.Controllers;
using AileGaraj.Api.Data;
using AileGaraj.Api.DTOs.Reservations;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace AileGaraj.Api.Tests;

public class ReservationsControllerTests
{
    [Fact]
    public async Task GetReservations_ReturnsOnlyReservationsFromCurrentFamily()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: true, viewOthers: true);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.GetReservations();

        var response = Assert.IsType<OkObjectResult>(result);
        var reservations = Assert.IsType<List<ReservationResponse>>(response.Value);

        Assert.Equal(
            new[] { 101, 102, 103 },
            reservations.Select(reservation => reservation.Id).OrderBy(id => id));
    }

    [Fact]
    public async Task GetReservations_WithOwnPermissionOnly_HidesOtherMembersReservations()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: true, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.GetReservations();

        var response = Assert.IsType<OkObjectResult>(result);
        var reservations = Assert.IsType<List<ReservationResponse>>(response.Value);

        Assert.Equal(new[] { 101 }, reservations.Select(reservation => reservation.Id));
    }

    [Fact]
    public async Task GetReservations_WithoutViewPermissions_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.GetReservations();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task ReservationOverlapQuery_FindsOverlappingReservationsForSameVehicle()
    {
        await using var context = CreateContext();
        await SeedReservationsAsync(context);

        var overlappingIds = await context.Reservations
            .Overlapping(
                vehicleId: 1,
                startDate: new DateTime(2030, 1, 5, 9, 30, 0, DateTimeKind.Utc),
                endDate: new DateTime(2030, 1, 5, 10, 30, 0, DateTimeKind.Utc))
            .Select(reservation => reservation.Id)
            .ToListAsync();

        Assert.Equal(new[] { 101, 102 }, overlappingIds.OrderBy(id => id));
    }

    [Fact]
    public async Task ReservationOverlapQuery_DoesNotTreatAdjacentReservationsAsConflicts()
    {
        await using var context = CreateContext();
        await SeedReservationsAsync(context);

        var hasConflict = await context.Reservations
            .Overlapping(
                vehicleId: 1,
                startDate: new DateTime(2030, 1, 5, 10, 0, 0, DateTimeKind.Utc),
                endDate: new DateTime(2030, 1, 5, 11, 0, 0, DateTimeKind.Utc))
            .AnyAsync();

        Assert.False(hasConflict);
    }

    [Fact]
    public async Task ReservationOverlapQuery_CanExcludeReservationBeingUpdated()
    {
        await using var context = CreateContext();
        await SeedReservationsAsync(context);

        var conflictingIds = await context.Reservations
            .Overlapping(
                vehicleId: 1,
                startDate: new DateTime(2030, 1, 5, 9, 30, 0, DateTimeKind.Utc),
                endDate: new DateTime(2030, 1, 5, 10, 30, 0, DateTimeKind.Utc),
                excludingReservationId: 101)
            .Select(reservation => reservation.Id)
            .ToListAsync();

        Assert.Equal(new[] { 102 }, conflictingIds);
    }

    [Fact]
    public async Task CreateReservation_WithVehicleFromAnotherFamily_ReturnsNotFound()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: false, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.CreateReservation(new CreateReservationRequest
        {
            VehicleId = data.OtherFamilyVehicle.Id,
            StartDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2030, 1, 5, 10, 0, 0, DateTimeKind.Utc),
            Destination = "Test"
        });

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public async Task CreateReservation_WhenEndIsNotAfterStart_ReturnsBadRequest(
        int endHourOffset)
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: false, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);
        var startDate = new DateTime(2030, 1, 5, 10, 0, 0, DateTimeKind.Utc);

        var result = await controller.CreateReservation(new CreateReservationRequest
        {
            VehicleId = data.CurrentFamilyVehicle.Id,
            StartDate = startDate,
            EndDate = startDate.AddHours(endHourOffset),
            Destination = "Test"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task UpdateReservation_FromAnotherFamily_ReturnsNotFound()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: false, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.UpdateReservation(201, new UpdateReservationRequest
        {
            StartDate = new DateTime(2030, 1, 6, 9, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2030, 1, 6, 10, 0, 0, DateTimeKind.Utc),
            Destination = "Changed"
        });

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task UpdateReservation_WithEditOthersPermission_ReachesDateValidation()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(
            viewOwn: false,
            viewOthers: false,
            editOthers: true);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);
        var startDate = new DateTime(2030, 1, 6, 9, 0, 0, DateTimeKind.Utc);

        var result = await controller.UpdateReservation(102, new UpdateReservationRequest
        {
            StartDate = startDate,
            EndDate = startDate,
            Destination = "Changed"
        });

        Assert.IsType<BadRequestObjectResult>(result);
        authorization.Verify(
            service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationEditOthers),
            Times.Once);
    }

    [Fact]
    public async Task UpdateReservation_OwnReservationWithoutEditPermission_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.UpdateReservation(101, new UpdateReservationRequest
        {
            StartDate = new DateTime(2030, 1, 6, 9, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2030, 1, 6, 10, 0, 0, DateTimeKind.Utc),
            Destination = "Changed"
        });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task CancelReservation_FromAnotherFamily_ReturnsNotFound()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var authorization = CreateAuthorization(viewOwn: false, viewOthers: false);
        var controller = CreateController(
            context,
            authorization,
            data.CurrentMembership);

        var result = await controller.CancelReservation(201);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task CancelReservation_OwnReservationWithoutPermission_ReturnsForbid()
    {
        await using var context = CreateContext();
        var data = await SeedReservationsAsync(context);
        var controller = CreateController(
            context,
            CreateAuthorization(viewOwn: false, viewOthers: false),
            data.CurrentMembership);

        var result = await controller.CancelReservation(101);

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
        bool editOthers = false,
        bool cancelOwn = false)
    {
        var authorization = new Mock<IFamilyAuthorizationService>();
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationViewOwn))
            .ReturnsAsync(viewOwn);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationViewOthers))
            .ReturnsAsync(viewOthers);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationEditOwn))
            .ReturnsAsync(editOwn);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationEditOthers))
            .ReturnsAsync(editOthers);
        authorization
            .Setup(service => service.HasPermissionAsync(
                It.IsAny<ClaimsPrincipal>(),
                PermissionCodes.ReservationCancelOwn))
            .ReturnsAsync(cancelOwn);

        return authorization;
    }

    private static ReservationsController CreateController(
        ApplicationDbContext context,
        Mock<IFamilyAuthorizationService> authorization,
        FamilyMember currentMembership)
    {
        var controller = new ReservationsController(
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

    private static async Task<ReservationTestData> SeedReservationsAsync(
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

        var currentMembership = CreateMember(
            1,
            currentFamily,
            currentUser);
        var otherMember = CreateMember(
            2,
            currentFamily,
            otherMemberUser);
        var otherFamilyMember = CreateMember(
            3,
            otherFamily,
            otherFamilyUser);
        context.FamilyMembers.AddRange(
            currentMembership,
            otherMember,
            otherFamilyMember);

        var currentFamilyVehicle = CreateVehicle(1, currentFamily, "AA-001");
        var otherFamilyVehicle = CreateVehicle(2, otherFamily, "BB-002");
        context.Vehicles.AddRange(currentFamilyVehicle, otherFamilyVehicle);

        var cancelledReservation =
            CreateReservation(103, currentFamilyVehicle, otherMember);
        cancelledReservation.Status = ReservationStatus.Cancelled;

        context.Reservations.AddRange(
            CreateReservation(101, currentFamilyVehicle, currentMembership),
            CreateReservation(102, currentFamilyVehicle, otherMember),
            cancelledReservation,
            CreateReservation(201, otherFamilyVehicle, otherFamilyMember));

        await context.SaveChangesAsync();

        return new ReservationTestData(currentMembership, currentFamilyVehicle, otherFamilyVehicle);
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

    private static Reservation CreateReservation(
        int id,
        Vehicle vehicle,
        FamilyMember member) =>
        new()
        {
            Id = id,
            VehicleId = vehicle.Id,
            Vehicle = vehicle,
            FamilyMemberId = member.Id,
            FamilyMember = member,
            StartDate = new DateTime(2030, 1, 5, 9, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2030, 1, 5, 10, 0, 0, DateTimeKind.Utc),
            Destination = "Test",
            Status = ReservationStatus.Reserved
        };

    private sealed record ReservationTestData(
        FamilyMember CurrentMembership,
        Vehicle CurrentFamilyVehicle,
        Vehicle OtherFamilyVehicle);
}
