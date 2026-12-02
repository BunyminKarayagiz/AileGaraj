using AileGaraj.Api.Data;
using AileGaraj.Api.Models;
using AileGaraj.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace AileGaraj.Api.Tests;

public class NotificationServiceTests
{
    [Fact]
    public async Task QueueForFamilyAsync_ExcludesActorInactiveMembersAndOptedOutUsers()
    {
        await using var context = CreateContext();
        context.FamilyMembers.AddRange(
            CreateMember(1, "actor", isActive: true),
            CreateMember(2, "recipient", isActive: true),
            CreateMember(3, "disabled", isActive: true),
            CreateMember(4, "inactive", isActive: false));
        context.UserNotificationPreferences.Add(new UserNotificationPreference
        {
            UserId = "disabled",
            NotificationType = NotificationTypes.ReservationCreated,
            InAppEnabled = false
        });
        await context.SaveChangesAsync();

        var service = new NotificationService(context);

        await service.QueueForFamilyAsync(
            familyId: 7,
            excludedUserId: "actor",
            type: NotificationTypes.ReservationCreated,
            title: "Test",
            message: "Test notification",
            relatedEntityType: "Reservation",
            relatedEntityId: 12,
            CancellationToken.None);
        await context.SaveChangesAsync();

        var notifications = await context.Notifications.ToListAsync();

        var notification = Assert.Single(notifications);
        Assert.Equal("recipient", notification.UserId);
        Assert.Equal(12, notification.RelatedEntityId);
    }

    [Fact]
    public async Task QueueUniqueForUserAsync_DoesNotQueueDuplicateReminder()
    {
        await using var context = CreateContext();
        var service = new NotificationService(context);

        var first = await service.QueueUniqueForUserAsync(
            "user-1",
            NotificationTypes.ReservationReminder,
            "Upcoming",
            "Starting soon",
            "Reservation",
            15,
            "reservation-reminder:15",
            CancellationToken.None);
        var duplicate = await service.QueueUniqueForUserAsync(
            "user-1",
            NotificationTypes.ReservationReminder,
            "Upcoming",
            "Starting soon",
            "Reservation",
            15,
            "reservation-reminder:15",
            CancellationToken.None);
        await context.SaveChangesAsync();

        Assert.True(first);
        Assert.False(duplicate);
        Assert.Single(await context.Notifications.ToListAsync());
    }

    [Fact]
    public async Task GetForUserAsync_OnlyReturnsTheRequestedUsersNotifications()
    {
        await using var context = CreateContext();
        context.Notifications.AddRange(
            new Notification
            {
                UserId = "user-1",
                Type = NotificationTypes.ExpenseCreated,
                Title = "Visible",
                Message = "Visible notification"
            },
            new Notification
            {
                UserId = "user-2",
                Type = NotificationTypes.ExpenseCreated,
                Title = "Private",
                Message = "Another user's notification"
            });
        await context.SaveChangesAsync();

        var service = new NotificationService(context);
        var notifications = await service.GetForUserAsync(
            "user-1",
            CancellationToken.None);

        var notification = Assert.Single(notifications);
        Assert.Equal("Visible", notification.Title);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static FamilyMember CreateMember(
        int id,
        string userId,
        bool isActive) =>
        new()
        {
            Id = id,
            FamilyId = 7,
            UserId = userId,
            IsActive = isActive
        };
}
