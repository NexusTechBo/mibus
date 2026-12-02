using MiBus.Application.Identity.Login;

namespace MiBus.Api.Auth;

internal static class AuthCookies
{
    public const string AccessToken = "__Host-mibus_at";
    public const string RefreshToken = "__Secure-mibus_rt";
    public const string RefreshTokenPath = "/auth";

    public static void Write(HttpResponse response, PanelSession session)
    {
        response.Cookies.Append(AccessToken, session.AccessToken.Value, Options("/", session.AccessToken.ExpiresAt));
        response.Cookies.Append(RefreshToken, session.RefreshToken.Value, Options(RefreshTokenPath, session.RefreshToken.ExpiresAt));
    }

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AccessToken, Options("/", null));
        response.Cookies.Delete(RefreshToken, Options(RefreshTokenPath, null));
    }

    public static string? ReadRefreshToken(HttpRequest request) =>
        request.Cookies.TryGetValue(RefreshToken, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    public static bool HasAny(HttpRequest request) =>
        request.Cookies.ContainsKey(AccessToken) || request.Cookies.ContainsKey(RefreshToken);

    private static CookieOptions Options(string path, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = path,
        Expires = expires,
        IsEssential = true,
    };
}
