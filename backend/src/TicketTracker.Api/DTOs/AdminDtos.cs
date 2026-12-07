using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.DTOs;

public sealed record AdminUserDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles,
    [property: JsonPropertyName("created_at")] DateTime CreatedAt,
    [property: JsonPropertyName("lockout_end")] DateTimeOffset? LockoutEnd);

public sealed class UpdateUserRoleRequest : IValidatableObject
{
    [Required(ErrorMessage = "Role is required.")]
    [JsonPropertyName("role")]
    public string Role { get; init; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AppRoles.All.Contains(Role, StringComparer.Ordinal))
        {
            yield return new ValidationResult(
                $"Role must be one of: {string.Join(", ", AppRoles.All)}.",
                [nameof(Role)]);
        }
    }
}

public sealed record PurgeClosedTicketsResultDto(
    [property: JsonPropertyName("deleted_count")] int DeletedCount);

public sealed record AssigneeTicketStatusSummaryDto(
    [property: JsonPropertyName("user_id")] string? UserId,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("open")] int Open,
    [property: JsonPropertyName("in_progress")] int InProgress,
    [property: JsonPropertyName("closed")] int Closed,
    [property: JsonPropertyName("total")] int Total);
