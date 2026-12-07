using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.DTOs;

public sealed record TicketDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("status")] TicketStatus Status,
    [property: JsonPropertyName("priority")] TicketPriority Priority,
    [property: JsonPropertyName("assigned_to_user_id")] string? AssignedToUserId,
    [property: JsonPropertyName("assigned_to_name")] string? AssignedToName,
    [property: JsonPropertyName("created_by_user_id")] string? CreatedByUserId,
    [property: JsonPropertyName("updated_by_user_id")] string? UpdatedByUserId,
    [property: JsonPropertyName("created_at")] DateTime CreatedAt,
    [property: JsonPropertyName("updated_at")] DateTime UpdatedAt);

public sealed record AssigneeOptionDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles);

public sealed class CreateTicketRequest : IValidatableObject
{
    [Required(ErrorMessage = "Title is required.")]
    [StringLength(Ticket.TitleMaxLength, ErrorMessage = "Title must not exceed 120 characters.")]
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [StringLength(Ticket.DescriptionMaxLength, ErrorMessage = "Description must not exceed 2000 characters.")]
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("status")]
    public TicketStatus? Status { get; init; }

    [JsonPropertyName("priority")]
    public TicketPriority? Priority { get; init; }

    [StringLength(450)]
    [JsonPropertyName("assigned_to_user_id")]
    public string? AssignedToUserId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(Title) && string.IsNullOrWhiteSpace(Title))
        {
            yield return new ValidationResult(
                "Title cannot be whitespace only.",
                [nameof(Title)]);
        }
        else if (Title.Trim().Length > Ticket.TitleMaxLength)
        {
            yield return new ValidationResult(
                $"Title must not exceed {Ticket.TitleMaxLength} characters.",
                [nameof(Title)]);
        }
    }
}

public sealed class UpdateTicketRequest : IValidatableObject
{
    [Required(ErrorMessage = "Title is required.")]
    [StringLength(Ticket.TitleMaxLength, ErrorMessage = "Title must not exceed 120 characters.")]
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [StringLength(Ticket.DescriptionMaxLength, ErrorMessage = "Description must not exceed 2000 characters.")]
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [Required(ErrorMessage = "Status is required.")]
    [JsonPropertyName("status")]
    public TicketStatus? Status { get; init; }

    [Required(ErrorMessage = "Priority is required.")]
    [JsonPropertyName("priority")]
    public TicketPriority? Priority { get; init; }

    [StringLength(450)]
    [JsonPropertyName("assigned_to_user_id")]
    public string? AssignedToUserId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(Title) && string.IsNullOrWhiteSpace(Title))
        {
            yield return new ValidationResult(
                "Title cannot be whitespace only.",
                [nameof(Title)]);
        }
    }
}

public sealed class UpdateTicketStatusRequest
{
    [Required(ErrorMessage = "Status is required.")]
    [JsonPropertyName("status")]
    public TicketStatus? Status { get; init; }
}

public sealed class AssignTicketRequest
{
    [StringLength(450)]
    [JsonPropertyName("assigned_to_user_id")]
    public string? AssignedToUserId { get; init; }
}

public sealed class TicketQueryParameters
{
    public TicketStatus? Status { get; init; }

    public TicketPriority? Priority { get; init; }

    [StringLength(450)]
    public string? AssignedToUserId { get; init; }

    [StringLength(Ticket.TitleMaxLength, ErrorMessage = "Search query must not exceed 120 characters.")]
    public string? Search { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be at least 1.")]
    public int Page { get; init; } = 1;

    [Range(1, 50, ErrorMessage = "PageSize must be between 1 and 50.")]
    public int PageSize { get; init; } = 10;
}

public sealed record PagedResult<T>(
    [property: JsonPropertyName("items")] IReadOnlyList<T> Items,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("total_pages")] int TotalPages);

public sealed record TicketStatusCountsDto(
    [property: JsonPropertyName("open")] int Open,
    [property: JsonPropertyName("in_progress")] int InProgress,
    [property: JsonPropertyName("closed")] int Closed);

public sealed record TicketPriorityCountsDto(
    [property: JsonPropertyName("low")] int Low,
    [property: JsonPropertyName("medium")] int Medium,
    [property: JsonPropertyName("high")] int High);

public sealed record TicketSummaryDto(
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("by_status")] TicketStatusCountsDto ByStatus,
    [property: JsonPropertyName("by_priority")] TicketPriorityCountsDto ByPriority);
