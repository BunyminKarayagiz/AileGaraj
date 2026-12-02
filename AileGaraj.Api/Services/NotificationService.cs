using AileGaraj.Api.Data;
using AileGaraj.Api.DTOs.Notifications;
using AileGaraj.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace AileGaraj.Api.Services;

public sealed class NotificationService(
    ApplicationDbContext context) : INotificationService
{
    public async Task<IReadOnlyList<NotificationResponse>> GetForUserAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var notifications = await context.Notifications
            .AsNoTracking()
            .Where(x => x.UserId == userId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        return notifications
            .Select(x => new NotificationResponse(
                x.Id,
                x.Type,
                x.Title,
                x.Message,
                x.RelatedEntityType,
                x.RelatedEntityId,
                new DateTimeOffset(DateTime.SpecifyKind(
                    x.CreatedAt,
                    DateTimeKind.Utc)),
                x.ReadAt.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(
                        x.ReadAt.Value,
                        DateTimeKind.Utc))
                    : null))
            .ToList();
    }

    public Task<int> GetUnreadCountAsync(
        string userId,
        CancellationToken cancellationToken) =>
        context.Notifications.CountAsync(
            x => x.UserId == userId &&
                 !x.IsDeleted &&
                 x.ReadAt == null,
            cancellationToken);

    public async Task<bool> MarkAsReadAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken)
    {
        var notification = await context.Notifications
            .FirstOrDefaultAsync(
                x => x.Id == notificationId &&
                     x.UserId == userId &&
                     !x.IsDeleted,
                cancellationToken);

        if (notification is null)
            return false;

        if (notification.ReadAt is null)
        {
            notification.ReadAt = DateTime.UtcNow;
            await context.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public Task<int> MarkAllAsReadAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        return context.Notifications
            .Where(x => x.UserId == userId &&
                        !x.IsDeleted &&
                        x.ReadAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.ReadAt, now),
                cancellationToken);
    }

    public async Task<bool> DeleteAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken)
    {
        var affectedRows = await context.Notifications
            .Where(x => x.Id == notificationId &&
                        x.UserId == userId &&
                        !x.IsDeleted)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.IsDeleted, true),
                cancellationToken);

        return affectedRows > 0;
    }

    public async Task QueueForUsersAsync(
        IEnumerable<string> userIds,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        CancellationToken cancellationToken,
        string? deduplicationKey = null)
    {
        var distinctUserIds = userIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctUserIds.Length == 0)
            return;

        var disabledUserIds = await context.UserNotificationPreferences
            .Where(x =>
                distinctUserIds.Contains(x.UserId) &&
                x.NotificationType == type &&
                !x.InAppEnabled)
            .Select(x => x.UserId)
            .ToListAsync(cancellationToken);

        var disabledUsers = disabledUserIds.ToHashSet(StringComparer.Ordinal);
        var enabledUserIds = distinctUserIds
            .Where(x => !disabledUsers.Contains(x))
            .ToArray();

        var keys = enabledUserIds
            .Where(_ => deduplicationKey is not null)
            .Select(userId => $"{deduplicationKey}:{userId}")
            .ToArray();

        var existingKeys = keys.Length == 0
            ? []
            : await context.Notifications
                .Where(x => x.DeduplicationKey != null &&
                            keys.Contains(x.DeduplicationKey))
                .Select(x => x.DeduplicationKey!)
                .ToListAsync(cancellationToken);

        var existingKeySet = existingKeys
            .Concat(context.Notifications.Local
                .Where(x => x.DeduplicationKey is not null)
                .Select(x => x.DeduplicationKey!))
            .ToHashSet(StringComparer.Ordinal);
        var createdAt = DateTime.UtcNow;

        foreach (var userId in enabledUserIds)
        {
            var userDeduplicationKey = deduplicationKey is null
                ? null
                : $"{deduplicationKey}:{userId}";

            if (userDeduplicationKey is not null &&
                existingKeySet.Contains(userDeduplicationKey))
            {
                continue;
            }

            context.Notifications.Add(new Notification
            {
                UserId = userId,
                Type = type,
                Title = title,
                Message = message,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId,
                DeduplicationKey = userDeduplicationKey,
                CreatedAt = createdAt
            });
        }
    }

    public async Task QueueForFamilyAsync(
        int familyId,
        string? excludedUserId,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        CancellationToken cancellationToken)
    {
        var userIds = await context.FamilyMembers
            .Where(x =>
                x.FamilyId == familyId &&
                x.IsActive &&
                (excludedUserId == null || x.UserId != excludedUserId))
            .Select(x => x.UserId)
            .ToListAsync(cancellationToken);

        await QueueForUsersAsync(
            userIds,
            type,
            title,
            message,
            relatedEntityType,
            relatedEntityId,
            cancellationToken);
    }

    public async Task<bool> QueueUniqueForUserAsync(
        string userId,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        var userDeduplicationKey = $"{deduplicationKey}:{userId}";

        if (context.Notifications.Local.Any(
                x => x.DeduplicationKey == userDeduplicationKey) ||
            await context.Notifications.AnyAsync(
                x => x.DeduplicationKey == userDeduplicationKey,
                cancellationToken))
        {
            return false;
        }

        await QueueForUsersAsync(
            [userId],
            type,
            title,
            message,
            relatedEntityType,
            relatedEntityId,
            cancellationToken,
            deduplicationKey);

        return context.Notifications.Local.Any(
            x => x.DeduplicationKey == userDeduplicationKey);
    }
}
