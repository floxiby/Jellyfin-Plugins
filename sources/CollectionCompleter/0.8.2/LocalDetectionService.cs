using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed class LocalDetectionRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services,IServerApplicationHost host)=>services.AddHostedService<LocalDetectionService>();
}
public sealed class LocalDetectionService(ILibraryManager library,ILogger<Analyzer> analyzerLogger,ILogger<LocalDetectionService> log):BackgroundService
{
    private void Changed(object? sender,ItemChangeEventArgs e)
    {
        if(e.Item is Movie or BoxSet)Plugin.Instance?.GetAnalyzer(library,analyzerLogger).MarkLocalChanged();
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        library.ItemAdded+=Changed;library.ItemUpdated+=Changed;library.ItemRemoved+=Changed;
        try
        {
            // Coalesce library events; one read-only inventory pass for a batch, never per movie.
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
            while(await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    if(Plugin.Instance is not { } plugin)continue;
                    var analyzer=plugin.GetAnalyzer(library,analyzerLogger);
                    if(analyzer.Config().AutoDetectSagas&&!analyzer.State().Running)analyzer.RefreshLocalSagas();
                }
                catch(Exception ex){log.LogWarning("Collection Completer : inventaire local indisponible ({Type}).",ex.GetType().Name);}
            }
        }
        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){}
        finally{library.ItemAdded-=Changed;library.ItemUpdated-=Changed;library.ItemRemoved-=Changed;}
    }
}
