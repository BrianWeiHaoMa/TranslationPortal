namespace TranslationPortal.Window;

/// <summary>
/// Where the control may go: only the page's own files, which it reads from the app folder under a host name of its
/// own (Composition Window: "loads only files from the app folder"; R3: the page opens no network connection).
/// </summary>
public static class WindowNavigation
{
    /// <summary>The host name the app folder's page files are mapped to, under a top-level domain reserved never to exist (RFC 2606).</summary>
    public const string PageHost = "translationportal.example";

    public static readonly Uri PageAddress = new($"https://{PageHost}/index.html");

    /// <summary>The page address carrying the host-resolved initial theme so light startup and recovery never flash dark (G32).</summary>
    public static Uri PageAddressForTheme(bool dark) =>
        new($"https://{PageHost}/index.html?theme={(dark ? "dark" : "light")}");

    /// <summary>Whether <paramref name="address"/> is one of the page's own files, which the control may load.</summary>
    public static bool IsPageFile(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && string.Equals(uri.Host, PageHost, StringComparison.OrdinalIgnoreCase)
        && string.IsNullOrEmpty(uri.UserInfo);

    /// <summary>
    /// Whether <paramref name="address"/>, refused to the control, may be handed to the user's own browser: a web
    /// address only, never a file, a program, or another scheme Windows would open.
    /// </summary>
    public static bool OpensInBrowser(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !IsPageFile(address);
}
