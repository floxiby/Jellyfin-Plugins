using Jellyfin.Plugin.ServerBranding.Configuration;

namespace Jellyfin.Plugin.ServerBranding;

public static class ImageSources
{
    // Bounded inline raster images are persisted with the existing admin-only configuration.
    // No new public file endpoint, no server-side URL downloads, no arbitrary local path.
    public const int LogoLimit = 1024 * 1024;
    public const int BackgroundLimit = 3 * 1024 * 1024;

    public static string LogoSource(PluginConfiguration c) =>
        string.IsNullOrEmpty(c.LogoSource) ? (c.ShowLogo ? "plugin" : "none") : c.LogoSource;
    public static string BackgroundSource(PluginConfiguration c) =>
        string.IsNullOrEmpty(c.BackgroundSource) ? (c.ShowBackground ? "native" : "none") : c.BackgroundSource;
    public static string LogoImage(PluginConfiguration c, string source) => source switch
    {
        "plugin" => "var(--customlogo-image, none)",
        "upload" => RasterCss(c.LogoUpload),
        "cached" => RasterCss(c.LogoWebCopy),
        "direct" => RemoteCss(c.LogoDirectUrl),
        _ => "none"
    };
    public static string BackgroundImage(PluginConfiguration c, string source) => source switch
    {
        "upload" => RasterCss(c.BackgroundUpload),
        "cached" => RasterCss(c.BackgroundWebCopy),
        "direct" => RemoteCss(c.BackgroundDirectUrl),
        _ => "none"
    };

    public static void Validate(PluginConfiguration c)
    {
        if (LogoSource(c) is not ("plugin" or "upload" or "cached" or "direct" or "none")
            || BackgroundSource(c) is not ("native" or "upload" or "cached" or "direct" or "none"))
            throw new ArgumentException("Source d’image non reconnue.");
        if (c.BackgroundColor is null || !System.Text.RegularExpressions.Regex.IsMatch(c.BackgroundColor, @"\A#[0-9a-fA-F]{6}\z"))
            throw new ArgumentException("Couleur de fond invalide.");
        ValidateRaster(c.LogoUpload, LogoLimit);
        ValidateRaster(c.LogoWebCopy, LogoLimit);
        ValidateRaster(c.BackgroundUpload, BackgroundLimit);
        ValidateRaster(c.BackgroundWebCopy, BackgroundLimit);
        ValidateUrl(c.LogoWebUrl); ValidateUrl(c.BackgroundWebUrl);
        ValidateUrl(c.LogoDirectUrl); ValidateUrl(c.BackgroundDirectUrl);
    }

    private static void ValidateRaster(string? value, int limit)
    {
        if (string.IsNullOrEmpty(value)) return;
        // Exact data URI prefixes only; reject SVG, arbitrary MIME and CSS escapes.
        var comma = value.IndexOf(',');
        if (comma < 0 || value.Length > ((limit + 2) / 3) * 4 + 30)
            throw new ArgumentException("Image trop volumineuse ou invalide.");
        var prefix = value[..comma];
        var payload = value[(comma + 1)..];
        if (prefix is not ("data:image/png;base64" or "data:image/jpeg;base64" or "data:image/webp;base64")
            || payload.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=')))
            throw new ArgumentException("Format d’image non autorisé.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(payload); }
        catch (FormatException) { throw new ArgumentException("Image Base64 invalide."); }
        if (bytes.Length > limit || bytes.Length < 12 || Convert.ToBase64String(bytes) != payload)
            throw new ArgumentException("Image trop volumineuse ou invalide.");
        bool valid = prefix switch
        {
            "data:image/png;base64" => bytes.AsSpan(0,8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}),
            "data:image/jpeg;base64" => bytes[0]==255 && bytes[1]==216 && bytes[2]==255 && bytes[^2]==255 && bytes[^1]==217,
            "data:image/webp;base64" => bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8,4).SequenceEqual("WEBP"u8),
            _ => false
        };
        if (!valid) throw new ArgumentException("Le contenu ne correspond pas au format annoncé.");
    }

    private static void ValidateUrl(string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        if (value.Length > 2048 || value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("Utilisez une URL HTTPS sans identifiants.");
    }

    // Data URI was strictly validated (alphabet and MIME); avoid bloating CSS by escaping each byte.
    private static string RasterCss(string? data) => string.IsNullOrEmpty(data) ? "none" : "url(\"" + data + "\")";
    private static string RemoteCss(string? url) => string.IsNullOrEmpty(url) ? "none" : "url(" + ManagedCss.CssString(url) + ")";
}
