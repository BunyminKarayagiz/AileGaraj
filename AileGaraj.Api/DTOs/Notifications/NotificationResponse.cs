namespace AileGaraj.Api.DTOs.Notifications;

/// <summary>Represents a notification visible to the authenticated user.</summary>
public sealed record NotificationResponse(
    int Id,
    string Type,
    string Title,
    string Message,
    string? RelatedEntityType,
    int? RelatedEntityId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);
