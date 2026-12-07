using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.DTOs;

public sealed class RegisterRequest : IValidatableObject
{
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
    [JsonPropertyName("full_name")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "A valid email address is required.")]
    [StringLength(256)]
    [JsonPropertyName("email")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [JsonPropertyName("password")]
    public string Password { get; init; } = string.Empty;

    [JsonPropertyName("role")]
    public string? Role { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrEmpty(FullName) && string.IsNullOrWhiteSpace(FullName))
        {
            yield return new ValidationResult("Full name cannot be whitespace only.", [nameof(FullName)]);
        }

        if (!string.IsNullOrWhiteSpace(Role) && !AppRoles.All.Contains(Role, StringComparer.Ordinal))
        {
            yield return new ValidationResult(
                $"Role must be one of: {string.Join(", ", AppRoles.All)}.",
                [nameof(Role)]);
        }
    }
}

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "A valid email address is required.")]
    [StringLength(256)]
    [JsonPropertyName("email")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128)]
    [JsonPropertyName("password")]
    public string Password { get; init; } = string.Empty;
}

public sealed record UserInfoDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles);

public sealed record AuthResponseDto(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in_seconds")] int ExpiresInSeconds,
    [property: JsonPropertyName("user")] UserInfoDto User);
