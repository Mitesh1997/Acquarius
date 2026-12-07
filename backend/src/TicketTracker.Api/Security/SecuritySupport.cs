using System.ComponentModel.DataAnnotations;

namespace TicketTracker.Api.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = "TicketTracker.Api";

    [Required]
    public string Audience { get; init; } = "TicketTracker.Client";

    [Required]
    [MinLength(32, ErrorMessage = "Jwt:SigningKey must be at least 32 characters.")]
    public string SigningKey { get; init; } = string.Empty;

    [Range(1, 60)]
    public int AccessTokenMinutes { get; init; } = 15;

    [Range(1, 30)]
    public int RefreshTokenDays { get; init; } = 7;
}

public static class InputSanitizer
{
    /// <summary>
    /// Trims leading/trailing whitespace and strips non-printable ASCII control characters
    /// while optionally preserving newlines/tabs for multi-line fields.
    /// </summary>
    public static string SanitizeText(string input, bool allowNewlines = false)
    {
        var trimmed = input.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        Span<char> buffer = trimmed.Length <= 2048
            ? stackalloc char[trimmed.Length]
            : new char[trimmed.Length];

        var writeIndex = 0;
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch))
            {
                if (allowNewlines && (ch == '\n' || ch == '\r' || ch == '\t'))
                {
                    buffer[writeIndex++] = ch;
                }
                continue;
            }

            buffer[writeIndex++] = ch;
        }

        return new string(buffer[..writeIndex]).Trim();
    }
}
