using System.Text.RegularExpressions;

namespace DotnetSvelte.Core.Errors;

public static partial class Validate
{
    public static string Length(string? value, string field, int min, int max)
    {
        if (value is null) throw AppException.Invalid($"{field} is required", field: field);
        if (value.Length < min || value.Length > max)
            throw AppException.Invalid($"{field} must be between {min} and {max} characters", field: field);
        return value;
    }

    public static void MaxLength(string? value, string field, int max)
    {
        if (value is not null && value.Length > max)
            throw AppException.Invalid($"{field} must be at most {max} characters", field: field);
    }

    /// <summary>A person's name: trimmed, at most 255 characters; null and blank both mean "not given".</summary>
    public static string? PersonName(string? value, string field = "full_name")
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        MaxLength(trimmed, field, 255);
        return trimmed;
    }

    /// <summary>True for something shaped like <c>name@host.tld</c>. A bare word is not an address.</summary>
    public static bool IsEmail(string? value) => value is not null && EmailPattern().IsMatch(value.Trim());

    public static string Email(string? value, string field = "email")
    {
        var v = Length(value, field, 3, 255);
        if (!IsEmail(v)) throw AppException.Invalid($"{field} is not a valid email address", field: field);
        return v;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
