using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.ServerBranding.Configuration;

namespace Jellyfin.Plugin.ServerBranding;

public static partial class ManagedCss
{
    public const string Start = "/* Server Branding: BEGIN */";
    public const string End = "/* Server Branding: END */";
    public const string StyleRevision = "/* Server Branding: CSS v5 */";
    public const string DefaultTitle = "Le Sanctuaire du Dragon";
    public const string DefaultAccent = "#805487";
    public const string DefaultFocus = "#5DC3AC";

    // Refuse to modify malformed or duplicated markers rather than deleting unrelated CSS.
    public static string Remove(string? existing)
    {
        existing ??= string.Empty;
        int start = existing.IndexOf(Start, StringComparison.Ordinal);
        int end = existing.IndexOf(End, StringComparison.Ordinal);
        if (start == -1 && end == -1) return existing;
        if (start < 0 || end < start || existing.IndexOf(Start, start + Start.Length, StringComparison.Ordinal) >= 0
            || existing.IndexOf(End, end + End.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException("Bloc Server Branding invalide. Vérifiez le CSS personnalisé de Jellyfin.");
        // Remove ONLY the block including the single newline added before and after it.
        int first = start;
        if (first > 0 && existing[first - 1] == '\n') first--;
        int last = end + End.Length;
        if (last < existing.Length && existing[last] == '\n') last++;
        return existing.Remove(first, last - first);
    }

    public static string Build(string? existing, PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var original = Remove(existing);
        if (!config.Enabled) return original;
        Validate(config);
        var accent = config.Accent.ToUpperInvariant();
        var focus = config.Focus.ToUpperInvariant();
        var logoSource = ImageSources.LogoSource(config);
        var backgroundSource = ImageSources.BackgroundSource(config);
        var logoImage = ImageSources.LogoImage(config, logoSource);
        var backgroundImage = ImageSources.BackgroundImage(config, backgroundSource);
        var customFilter = backgroundSource != "native" && backgroundImage != "none" && BackgroundFilter(config) != "none";
        var css = ResourceText("login.css")
            .Replace("__ACCENT__", accent, StringComparison.Ordinal)
            .Replace("__FOCUS__", focus, StringComparison.Ordinal)
            .Replace("__BUTTON_TEXT__", ButtonText(accent), StringComparison.Ordinal)
            .Replace("__FOCUS_TEXT__", ButtonText(focus), StringComparison.Ordinal)
            .Replace("__OPACITY__", (config.PanelOpacity / 100.0).ToString("0.00", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__BACKGROUND_COLOR__", backgroundSource == "native" ? "transparent" : config.BackgroundColor.ToLowerInvariant(), StringComparison.Ordinal)
            .Replace("__LOGO__", logoImage, StringComparison.Ordinal)
            .Replace("__LOGO_CONTENT__", logoSource == "plugin" ? logoImage : logoImage == "none" ? "none" : "\"\"", StringComparison.Ordinal)
            .Replace("__BACKGROUND_ASSET__", backgroundImage, StringComparison.Ordinal)
            .Replace("__BACKGROUND_IMAGE__", backgroundImage == "none" || customFilter ? "" : ", var(--sb-background-image)", StringComparison.Ordinal)
            .Replace("__BACKGROUND_SIZE__", backgroundImage == "none" ? "auto" : "cover", StringComparison.Ordinal)
            .Replace("__TITLE__", config.ShowTitle ? CssString(config.Title.Trim()) : "none", StringComparison.Ordinal)
            .Replace("__LOGO_HEIGHT__", Px(config.LogoHeight), StringComparison.Ordinal)
            .Replace("__PANEL_WIDTH__", Px(config.PanelWidth), StringComparison.Ordinal)
            .Replace("__PANEL_RADIUS__", Px(config.PanelRadius), StringComparison.Ordinal)
            .Replace("__MARGIN_LEFT__", config.PanelAlignment == "left" ? "max(1rem, 5vw)" : "auto", StringComparison.Ordinal)
            .Replace("__MARGIN_RIGHT__", config.PanelAlignment == "right" ? "max(1rem, 5vw)" : "auto", StringComparison.Ordinal)
            .Replace("__BACKDROP_FILTER__", backgroundSource == "native" ? BackgroundFilter(config) : "none", StringComparison.Ordinal)
            .Replace("__IMAGE_FILTER_RULES__", customFilter ? ImportedBackgroundFilter(config) : "", StringComparison.Ordinal)
            .Replace("__WELCOME_RULES__", WelcomeRules(config), StringComparison.Ordinal)
            .Replace("__SECONDARY_RULES__", config.CompactSecondaryActions ? CompactSecondaryRules : string.Empty, StringComparison.Ordinal)
            .Replace("__ANIMATION__", config.EntranceAnimation ? "sb-login-appear 360ms ease-out both" : "none", StringComparison.Ordinal);
        return original + "\n" + Start + "\n" + StyleRevision + "\n" + css.TrimEnd() + "\n" + End + "\n";
    }

    public static void Validate(PluginConfiguration c)
    {
        if (string.IsNullOrWhiteSpace(c.Title) || c.Title.Length > 80 || c.Title.Any(char.IsControl))
            throw new ArgumentException("Le titre doit contenir entre 1 et 80 caractères imprimables.");
        if (!ColorRegex().IsMatch(c.Accent ?? "") || !ColorRegex().IsMatch(c.Focus ?? ""))
            throw new ArgumentException("Couleur invalide. Utilisez #RRGGBB.");
        ImageSources.Validate(c);
        Range(c.PanelOpacity, 75, 100, "Opacité");
        Range(c.LogoHeight, 48, 180, "Hauteur du logo");
        Range(c.BackgroundBrightness, 30, 130, "Luminosité");
        Range(c.BackgroundBlur, 0, 20, "Flou");
        Range(c.PanelWidth, 340, 620, "Largeur du cadre");
        Range(c.PanelRadius, 0, 40, "Arrondi du cadre");
        if (c.PanelAlignment is not ("left" or "center" or "right"))
            throw new ArgumentException("Position du cadre invalide.");
        if (c.WelcomeText is { } welcome && (welcome.Length > 120 || welcome.Any(char.IsControl)))
            throw new ArgumentException("Le texte de bienvenue doit contenir au maximum 120 caractères imprimables.");
    }

    private static void Range(int value, int min, int max, string field)
    {
        if (value < min || value > max)
            throw new ArgumentException($"{field} : valeur attendue entre {min} et {max}.");
    }

    private static string Px(int value) => value.ToString(CultureInfo.InvariantCulture) + "px";
    private static string BackgroundFilter(PluginConfiguration c) =>
        ImageSources.BackgroundSource(c) == "none" || (c.BackgroundBlur == 0 && c.BackgroundBrightness == 100)
            ? "none"
            : $"blur({Px(c.BackgroundBlur)}) brightness({c.BackgroundBrightness.ToString(CultureInfo.InvariantCulture)}%)";

    // A compact secondary area keeps native actions present in the accessibility tree.
    // True folding would require changing the login DOM, not supported by CSS alone.
    private const string CompactSecondaryRules = """
        #loginPage .readOnlyContent .btnQuick:not(.hide):not([hidden]),
        #loginPage .readOnlyContent .btnForgotPassword:not(.hide):not([hidden]),
        #loginPage .readOnlyContent .btnSelectServer:not(.hide):not([hidden]) {
            display: inline-flex;
            align-items: center;
            justify-content: center;
            vertical-align: middle;
            width: auto !important;
            max-width: 100%;
            min-width: 0;
            min-height: 44px;
            padding: .5rem .7rem;
            margin: .1rem .15rem !important;
            white-space: normal;
            overflow-wrap: anywhere;
        }
        #loginPage .readOnlyContent { text-align: center; }
        """;

    private static string ImportedBackgroundFilter(PluginConfiguration c)
    {
        var filter = BackgroundFilter(c);
        return "#loginPage { background-image: linear-gradient(160deg, rgba(10,11,23,.22), rgba(7,8,15,.53)) !important; isolation: isolate; }\n"
            + "#loginPage::before { content: \"\"; position: fixed; inset: 0; z-index: -1; pointer-events: none; "
            + "background: linear-gradient(160deg, rgba(10,11,23,.22), rgba(7,8,15,.53)), var(--sb-background-image)"
            + "; background-size: cover; background-position: center; background-repeat: no-repeat; filter: " + filter + "; }";
    }

    private const string WelcomeSelectors = "#loginPage .manualLoginForm > div:first-child > h1.sectionTitle,\n#loginPage .visualLoginForm > h1";

    private static string WelcomeRules(PluginConfiguration c)
    {
        // Keep Jellyfin's original translated heading on default settings. A custom
        // greeting replaces only its visual presentation, not any form behavior.
        if (c.ShowWelcome && string.IsNullOrWhiteSpace(c.WelcomeText)) return string.Empty;
        var hidden = WelcomeSelectors + " { font-size: 0 !important; line-height: 0; margin: 0 !important; }\n";
        if (!c.ShowWelcome) return hidden;
        return hidden + WelcomeSelectors.Replace(",", "::after,", StringComparison.Ordinal) + "::after {\n"
            + "    content: " + CssString(c.WelcomeText.Trim()) + ";\n"
            + "    display: block; font-size: .95rem; line-height: 1.45; margin: .55rem 0 1.45rem;\n"
            + "    overflow-wrap: anywhere; white-space: normal;\n}";
    }

    // Encode every Unicode scalar as a CSS escape: user input can never create a rule or URL.
    internal static string CssString(string value)
    {
        var b = new StringBuilder("\"");
        foreach (var rune in value.EnumerateRunes())
            b.Append('\\').Append(rune.Value.ToString("X", CultureInfo.InvariantCulture)).Append(' ');
        return b.Append('"').ToString();
    }

    private static string ButtonText(string color)
    {
        double Channel(int offset)
        {
            double c = Convert.ToInt32(color.Substring(offset, 2), 16) / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        double luminance = .2126 * Channel(1) + .7152 * Channel(3) + .0722 * Channel(5);
        // WCAG contrast: select black or white, whichever has the higher contrast.
        return luminance > .179 ? "#000000" : "#FFFFFF";
    }

    private static Stream Resource(string name) =>
        typeof(ManagedCss).Assembly.GetManifestResourceStream("Jellyfin.Plugin.ServerBranding.Assets." + name)
        ?? throw new InvalidOperationException("Ressource introuvable : " + name);

    private static string ResourceText(string name)
    {
        using var stream = Resource(name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\A#[0-9a-fA-F]{6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColorRegex();
}
