using AileGaraj.Api.DTOs.Notifications;

namespace AileGaraj.Api.Services;

public interface INotificationService
{
    Task<IReadOnlyList<NotificationResponse>> GetForUserAsync(
        string userId,
        CancellationToken cancellationToken);

    Task<int> GetUnreadCountAsync(
        string userId,
        CancellationToken cancellationToken);

    Task<bool> MarkAsReadAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken);

    Task<int> MarkAllAsReadAsync(
        string userId,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        int notificationId,
        string userId,
        CancellationToken cancellationToken);

    Task QueueForUsersAsync(
        IEnumerable<string> userIds,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        CancellationToken cancellationToken,
        string? deduplicationKey = null);

    Task QueueForFamilyAsync(
        int familyId,
        string? excludedUserId,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        CancellationToken cancellationToken);

    Task<bool> QueueUniqueForUserAsync(
        string userId,
        string type,
        string title,
        string message,
        string? relatedEntityType,
        int? relatedEntityId,
        string deduplicationKey,
        CancellationToken cancellationToken);
}
