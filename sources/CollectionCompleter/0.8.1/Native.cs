using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed partial class CollectionManagement
{
    private static string? WorkKey(BaseItem b)
    {
        var id=Provider(b,"Tmdb");
        return int.TryParse(id,out var n)&&n>0?(b is Series?"tv:":"movie:")+n:null;
    }
    public async Task<object> NativeDetails(Guid id)
    {
        await _gate.WaitAsync();try
        {
            var raw=_library.GetItemById(id);
            var item=raw is Season season?season.Series:ParentWork(raw);
            int? seasonNumber=raw is Season se?se.IndexNumber:null;
            if(item is not Movie and not Series)return new{collections=Array.Empty<MediaChoice>(),missing=Array.Empty<Entry>(),future=Array.Empty<Entry>(),missingSeasons=Array.Empty<int>(),missingCount=0,futureCount=0,hasReference=false};
            var boxes=Boxes().Where(b=>b.GetLinkedChildren().Any(x=>(ParentWork(x)?.Id??x.Id)==item.Id)).Select(Choice).ToArray();
            var snap=_analyzer.Result();var settings=_analyzer.Config();var key=settings.Mapping.GetValueOrDefault(item.Id.ToString())??WorkKey(item);
            var groups=(snap?.Groups??[]).Where(g=>!settings.Ignored.Contains(g.Key)&&(item is Series?g.Type=="Série"&&g.Key==key:g.Type=="Saga"&&g.Entries.Any(e=>e.LocalId==item.Id.ToString()||key!=null&&e.Key==key))).ToArray();
            var entries=groups.SelectMany(g=>g.Entries).Where(e=>!settings.Ignored.Contains(e.Key)&&(!e.Key.StartsWith("tv:")||!settings.Ignored.Contains(string.Join(':',e.Key.Split(':').Take(2))))).Where(e=>e.Type!="Spécial"||settings.IncludeSpecials).DistinctBy(e=>e.Key).ToArray();
            if(item is Series series)
            {
                var current=_library.GetItemList(new InternalItemsQuery{ParentId=series.Id,Recursive=true,IncludeItemTypes=[BaseItemKind.Episode],IsVirtualItem=false}).OfType<Episode>().ToArray();
                var alternate=!string.IsNullOrWhiteSpace(series.DisplayOrder)&&!series.DisplayOrder.Equals("aired",StringComparison.OrdinalIgnoreCase)&&!series.DisplayOrder.Equals("default",StringComparison.OrdinalIgnoreCase);
                if(!alternate)
                    entries=entries.Select(e=>e with{LocalId=current.FirstOrDefault(x=>e.Season==x.ParentIndexNumber&&e.Episode>=x.IndexNumber&&e.Episode<=(x.IndexNumberEnd??x.IndexNumber))?.Id.ToString()}).ToArray();
                else // Never infer an alternative order from episode counts or sequence numbers.
                    entries=entries.Select(e=>e.LocalId!=null&&current.Any(x=>x.Id.ToString()==e.LocalId)?e:e with{LocalId=null,Status="À vérifier"}).ToArray();
            }
            else
            {
                _analyzer.RefreshLocalSagas();
                var owned=_analyzer.LocalFilmKeys().GroupBy(x=>x.Value).ToDictionary(g=>g.Key,g=>g.First().Key.ToString());
                entries=entries.Select(e=>e with{LocalId=owned.GetValueOrDefault(e.Key)??(Guid.TryParse(e.LocalId,out var previous)&&_library.GetItemById(previous) is Movie?e.LocalId:null)}).ToArray();
            }
            var missingSeasons=raw is Series?entries.Where(e=>e.Season>0&&e.Status=="Sorti").GroupBy(e=>e.Season!.Value).Where(g=>g.All(e=>e.LocalId==null)&&!entries.Any(e=>e.Season==g.Key&&e.LocalId!=null)).Select(g=>g.Key).Order().ToArray():[];
            if(seasonNumber.HasValue)entries=entries.Where(e=>e.Season==seasonNumber).ToArray();
            var missing=entries.Where(e=>string.IsNullOrEmpty(e.LocalId)&&e.Status=="Sorti").ToArray();
            var future=entries.Where(e=>e.Status is "À venir" or "Annoncé").ToArray();
            return new{collections=boxes,missing=missing.Take(30).ToArray(),future=future.Take(30).ToArray(),missingSeasons,missingCount=missing.Length,futureCount=future.Length,hasReference=groups.Length>0};
        }finally{_gate.Release();}
    }
}
