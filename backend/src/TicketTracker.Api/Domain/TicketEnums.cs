namespace TicketTracker.Api.Domain;

public enum TicketStatus
{
    Open = 0,
    InProgress = 1,
    Closed = 2
}

public enum TicketPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

public static class TicketEnumExtensions
{
    public static string ToSnakeCaseString(this TicketStatus status) => status switch
    {
        TicketStatus.Open => "open",
        TicketStatus.InProgress => "in_progress",
        TicketStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static string ToSnakeCaseString(this TicketPriority priority) => priority switch
    {
        TicketPriority.Low => "low",
        TicketPriority.Medium => "medium",
        TicketPriority.High => "high",
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, null)
    };

    public static bool TryParseStatus(string? value, out TicketStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "open":
                status = TicketStatus.Open;
                return true;
            case "in_progress":
            case "inprogress":
                status = TicketStatus.InProgress;
                return true;
            case "closed":
                status = TicketStatus.Closed;
                return true;
            default:
                status = default;
                return false;
        }
    }

    public static bool TryParsePriority(string? value, out TicketPriority priority)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "low":
                priority = TicketPriority.Low;
                return true;
            case "medium":
                priority = TicketPriority.Medium;
                return true;
            case "high":
                priority = TicketPriority.High;
                return true;
            default:
                priority = default;
                return false;
        }
    }
}
