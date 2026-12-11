namespace SmartTrading.Storage;

/// <summary>
/// A local application event. Details must never contain API credentials,
/// request signatures, or private exchange responses.
/// </summary>
public sealed record StoredMarketEvent(
    long Id,
    string EventType,
    DateTimeOffset OccurredAt,
    string? Details);
