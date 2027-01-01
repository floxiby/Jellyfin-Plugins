using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Collections;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed class Plugin : BasePlugin<BasePluginConfiguration>, IHasWebPages
{
    internal static Plugin Instance { get; private set; } = null!;
    public override string Name => "[Dragon] Collection Completer";
    public override Guid Id => Guid.Parse("df88cd65-1550-470f-b0a7-95022c742fc0");
    public override string Description => "Inventaire administratif des sagas et séries incomplètes.";
    internal string StorePath { get; }
    private readonly object _gate = new();
    private Analyzer? _analyzer;
    private CollectionManagement? _manager;
    public Plugin(IApplicationPaths paths, IXmlSerializer serializer) : base(paths, serializer)
    {
        Instance = this;
        StorePath = Path.Combine(paths.DataPath, "collection-completer");
        Directory.CreateDirectory(StorePath);
    }
    internal Analyzer GetAnalyzer(ILibraryManager library, ILogger<Analyzer> logger)
    {
        lock (_gate) return _analyzer ??= new Analyzer(StorePath, library, logger);
    }
    internal CollectionManagement GetManagement(ILibraryManager library,ICollectionManager collections,ILogger<Analyzer> logger)
    {
        lock (_gate) return _manager ??= new CollectionManagement(StorePath,GetAnalyzer(library,logger),library,collections);
    }
    public IEnumerable<PluginPageInfo> GetPages() => new[]
    {
        new PluginPageInfo { Name = "CollectionCompleter", EmbeddedResourcePath = GetType().Namespace + ".Web.index.html", EnableInMainMenu = true, MenuSection = "server", DisplayName = "Collection Completer", MenuIcon = "checklist" },
        new PluginPageInfo { Name = "CollectionCompleterJs", EmbeddedResourcePath = GetType().Namespace + ".Web.index.js" }
    };
}

