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
            var item=ParentWork(_library.GetItemById(id));
            if(item is not Movie and not Series)return new{collections=Array.Empty<MediaChoice>(),missing=Array.Empty<Entry>(),future=Array.Empty<Entry>(),missingCount=0,futureCount=0,hasReference=false};
            var boxes=Boxes().Where(b=>b.GetLinkedChildren().Any(x=>(ParentWork(x)?.Id??x.Id)==item.Id)).Select(Choice).ToArray();
            var snap=_analyzer.Result();var key=WorkKey(item);var settings=_analyzer.Config();
            var groups=(snap?.Groups??[]).Where(g=>!settings.Ignored.Contains(g.Key)&&(item is Series?g.Type=="Série"&&g.Key==key:g.Type=="Saga"&&g.Entries.Any(e=>e.LocalId==item.Id.ToString()||key!=null&&e.Key==key))).ToArray();
            var entries=groups.SelectMany(g=>g.Entries).Where(e=>!settings.Ignored.Contains(e.Key)&&(!e.Key.StartsWith("tv:")||!settings.Ignored.Contains(string.Join(':',e.Key.Split(':').Take(2))))).Where(e=>e.Type!="Spécial"||settings.IncludeSpecials).DistinctBy(e=>e.Key).ToArray();
            var missing=entries.Where(e=>string.IsNullOrEmpty(e.LocalId)&&e.Status=="Sorti").ToArray();
            var future=entries.Where(e=>e.Status is "À venir" or "Annoncé").ToArray();
            return new{collections=boxes,missing=missing.Take(30).ToArray(),future=future.Take(30).ToArray(),missingCount=missing.Length,futureCount=future.Length,hasReference=groups.Length>0};
        }finally{_gate.Release();}
    }
}

