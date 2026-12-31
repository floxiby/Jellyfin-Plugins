using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ServerBranding.Configuration;

public sealed class PluginConfiguration : BasePluginConfiguration
{
    // Explicit activation only; installing the DLL does not change Jellyfin settings.
    public bool Enabled { get; set; }
    public string Title { get; set; } = "Le Sanctuaire du Dragon";
    public string Accent { get; set; } = "#805487";
    public string Focus { get; set; } = "#5DC3AC";
    public bool ShowTitle { get; set; } = true;
    public bool ShowLogo { get; set; } = true;
    public bool ShowBackground { get; set; } = true;
    public int PanelOpacity { get; set; } = 91;
    // Defaults preserve the validated 0.1.1 appearance on upgrade.
    public int LogoHeight { get; set; } = 88;
    public int BackgroundBrightness { get; set; } = 100;
    public int BackgroundBlur { get; set; } = 0;
    public string PanelAlignment { get; set; } = "center";
    public int PanelWidth { get; set; } = 430;
    public int PanelRadius { get; set; } = 22;
    public bool ShowWelcome { get; set; } = true;
    public string WelcomeText { get; set; } = string.Empty;
    public bool EntranceAnimation { get; set; }
    // Empty source migrates the former ShowLogo/ShowBackground flags.
    public string LogoSource { get; set; } = "";
    public string BackgroundSource { get; set; } = "";
    public string LogoUpload { get; set; } = "";
    public string BackgroundUpload { get; set; } = "";
    public string LogoWebCopy { get; set; } = "";
    public string BackgroundWebCopy { get; set; } = "";
    public string LogoWebUrl { get; set; } = "";
    public string BackgroundWebUrl { get; set; } = "";
    public string LogoDirectUrl { get; set; } = "";
    public string BackgroundDirectUrl { get; set; } = "";
    public string BackgroundColor { get; set; } = "#10101B";
    public bool CompactSecondaryActions { get; set; } = true;
}
