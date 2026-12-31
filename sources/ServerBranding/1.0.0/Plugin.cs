using Jellyfin.Plugin.ServerBranding.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Branding;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ServerBranding;

public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid PluginId = new("e721b653-574a-4929-b0d7-f1873fd5f742");
    private readonly IServerConfigurationManager _server;
    private readonly ILogger<Plugin> _logger;
    private readonly object _gate = new();

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer,
        IServerConfigurationManager server, ILogger<Plugin> logger)
        : base(applicationPaths, xmlSerializer)
    {
        _server = server;
        _logger = logger;
    }

    public override string Name => "[Dragon] Server Branding";
    public override Guid Id => PluginId;
    public override string Description => "Personnalisation visuelle de la connexion native Jellyfin, sans code exécuté avant authentification.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "ServerBranding",
            DisplayName = "Server Branding",
            EmbeddedResourcePath = "Jellyfin.Plugin.ServerBranding.Web.config.html",
            EnableInMainMenu = true,
            MenuSection = "server",
            MenuIcon = "palette"
        };
    }

    // This method is reached by the existing administrator-only
    // POST /Plugins/{id}/Configuration. No custom HTTP endpoint is registered.
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is not PluginConfiguration settings)
            throw new ArgumentException("Configuration Server Branding invalide.");
        if (settings.Enabled) ManagedCss.Validate(settings);
        lock (_gate)
        {
            var branding = ReadBranding();
            string? before = branding.CustomCss;
            string next = ManagedCss.Build(before, settings);
            if (!string.Equals(next, before ?? string.Empty, StringComparison.Ordinal))
            {
                SaveCss(branding, next);
            }

            try
            {
                base.UpdateConfiguration(settings);
            }
            catch
            {
                // Best-effort rollback if persistence of plugin settings fails.
                try { SaveCss(ReadBranding(), before); }
                catch (Exception ex) { _logger.LogError(ex, "Impossible de rétablir le CSS précédent."); }
                throw;
            }
        }
    }

    private BrandingOptions ReadBranding() => _server.GetConfiguration("branding") as BrandingOptions
        ?? throw new InvalidOperationException("Configuration d’apparence de Jellyfin indisponible.");

    private void SaveCss(BrandingOptions branding, string? css)
    {
        // Preserve the disclaimer, splash screen, and splash screen location.
        var next = new BrandingOptions
        {
            CustomCss = css,
            LoginDisclaimer = branding.LoginDisclaimer,
            SplashscreenEnabled = branding.SplashscreenEnabled,
            SplashscreenLocation = branding.SplashscreenLocation
        };
        _server.SaveConfiguration("branding", next);
    }

    public override void OnUninstalling()
    {
        lock (_gate)
        {
            try
            {
                var branding = ReadBranding();
                var next = ManagedCss.Remove(branding.CustomCss);
                if (!string.Equals(next, branding.CustomCss ?? string.Empty, StringComparison.Ordinal))
                    SaveCss(branding, next);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Le bloc CSS Server Branding n’a pas pu être retiré. Retirez-le manuellement dans Apparence.");
            }
        }
        base.OnUninstalling();
    }
}
