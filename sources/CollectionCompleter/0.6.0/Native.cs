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
    private HashSet<Guid> InCollections(BoxSet[] boxes)=>boxes.SelectMany(b=>b.GetLinkedChildren()).Select(x=>ParentWork(x)?.Id??x.Id).ToHashSet();
    public async Task<object> WithoutCollection(string type,string? search,int offset,int limit)
    {
        await _gate.WaitAsync();try
        {
            if(type is not ("all" or "movie" or "tv"))throw new InvalidOperationException("Type inconnu.");
            var inventory=Inventory(false).Where(x=>x is Movie or Series).ToArray();
            var included=InCollections(Boxes());var snap=_analyzer.Result();var works=snap?.UniverseWorks??[];
            var knownIds=works.Where(w=>w.LocalId!=null).Select(w=>w.LocalId!).ToHashSet();
            var knownKeys=works.Select(w=>w.Key).ToHashSet();
            var newCount=inventory.Count(x=>!knownIds.Contains(x.Id.ToString())&&(WorkKey(x) is not string key||!knownKeys.Contains(key)));
            var norm=Normalize(search);var all=inventory.Where(x=>!included.Contains(x.Id)&&(type=="all"||(type=="movie"?x is Movie:x is Series))&&(norm.Length==0||Normalize(x.Name).Contains(norm))).OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToArray();
            return new{items=all.Skip(Math.Max(0,offset)).Take(Math.Clamp(limit,1,100)).Select(Choice).ToArray(),total=all.Length,newCount,hasAnalysis=snap!=null,date=snap?.Date};
        }finally{_gate.Release();}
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
