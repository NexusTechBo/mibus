namespace MiBus.Application.Identity;

public static class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 128;

    public const string TooShortMessage = "La contraseña debe tener al menos 10 caracteres.";
    public const string TooLongMessage = "La contraseña no puede tener más de 128 caracteres.";
    public const string SameAsEmailMessage = "La contraseña no puede ser igual al correo.";
    public const string SameAsCurrentMessage = "La nueva contraseña debe ser distinta de la actual.";

    public static bool EqualsEmail(string password, string email) =>
        string.Equals(password.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase);
}
