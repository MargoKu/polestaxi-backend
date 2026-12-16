using System.Text.RegularExpressions;
using PolesTaxi.Shared.Errors;

namespace PolesTaxi.Shared.Validation;

public static class Fields
{
    private static readonly Regex Email = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Phone = new(@"^\+[1-9]\d{6,14}$", RegexOptions.Compiled);

    public static void Name(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw AppException.Validation("name must be 1-100 characters");
        }
    }

    public static void EmailAddress(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !Email.IsMatch(email))
        {
            throw AppException.Validation("email is invalid");
        }
    }

    public static void PhoneNumber(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || !Phone.IsMatch(phone))
        {
            throw AppException.Validation("phone must be E.164-like");
        }
    }

    public static void Password(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        {
            throw AppException.Validation("password must be at least 8 characters");
        }
    }

    public static void NotEmpty(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw AppException.Validation($"{field} is required");
        }
    }
}
