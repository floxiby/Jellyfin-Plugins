using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed partial class Analyzer
{
    private static readonly string[] UniverseTypes=["Film","Série","Livre","Animé","Autre"];
    private static bool ValidUniverseId(string? id)=>!string.IsNullOrWhiteSpace(id)&&id.Length<=80&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-');
    private static bool ValidUniverseWork(Entry? w)=>w!=null&&!string.IsNullOrWhiteSpace(w.Title)&&w.Title.Length<=500&&UniverseTypes.Contains(w.Type)&&w.Status is ("Sorti" or "À venir" or "Annoncé" or "Annulé" or "À vérifier" or "Hors calcul")&&
        !string.IsNullOrWhiteSpace(w.Key)&&(ValidKey(w.Key)||w.Key.StartsWith("ani:")&&int.TryParse(w.Key[4..],out var ani)&&ani>0||w.Key.StartsWith("local:")&&Guid.TryParse(w.Key[6..],out _)||w.Key.StartsWith("manual:")&&Guid.TryParse(w.Key[7..],out _));
    private static string LabelRoot(string title)
    {
        var root=CollectionManagement.Normalize(title.Split(':','–','—')[0].Split(" - ")[0]);
        foreach(var suffix in new[]{" la collection"," collection"," la saga"," saga"," trilogy"," trilogie"," box set"})
            if(root.EndsWith(suffix,StringComparison.Ordinal))root=root[..^suffix.Length].Trim();
        return root;
    }
    private static bool StrongRoot(string root)=>root.Length>=5&&(root.Contains(' ')||root.Length>=7)&&root is not ("collection" or "animation" or "documentaire" or "fantastique" or "aventure" or "disney" or "marvel studios" or "la serie");
    private static bool SameRoot(string title,string root)
    {
        var value=CollectionManagement.Normalize(title);
        return value==root||value.StartsWith(root+" ",StringComparison.Ordinal);
    }
    private static string SuggestionId(string type,string value)=>type+":"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..24].ToLowerInvariant();
    private static bool IsAnime(BaseItem? item)=>item!=null&&new[]{"AniList","MAL","MyAnimeList","AniDB"}.Any(k=>!string.IsNullOrWhiteSpace(Provider(item,k)));
    private static string WorkType(BaseItem item)=>item is Book||item.GetType().Name=="AudioBook"?"Livre":IsAnime(item)?"Animé":item is Series?"Série":item is Movie?"Film":"Autre";
    private static string LocalKey(BaseItem item)=>item is Book?"book:"+item.Id:"local:"+item.Id;
    private static Entry LocalWork(BaseItem item,string? key=null)=>new(key??LocalKey(item),item.Name,WorkType(item),"Sorti",LocalId:item.Id.ToString(),Source:"Jellyfin");
    private async Task BuildUniverseCatalogue(Settings s,Snapshot snapshot,List<BaseItem> all,Dictionary<string,List<BaseItem>> local,Func<BaseItem,string?> keyOf,CancellationToken ct)
    {
        var works=new Dictionary<string,Entry>();var keywords=new Dictionary<string,(string label,HashSet<string> ids)>();
        foreach(var pair in local.Where(p=>p.Key.StartsWith("movie:")||p.Key.StartsWith("tv:")))
        {
            ct.ThrowIfCancellationRequested();
            var m=pair.Value.First();var film=pair.Key.StartsWith("movie:");
            var data=await Tmdb(s,film?"movie/"+pair.Key[6..]+"?append_to_response=release_dates,external_ids,keywords":"tv/"+pair.Key[3..]+"?append_to_response=external_ids,keywords",ct);
            var date=Day(S(data,film?"release_date":"first_air_date"));
            works[pair.Key]=new(pair.Key,S(data,film?"title":"name")??m.Name,WorkType(m),"Sorti",date,Poster(data),LocalId:m.Id.ToString(),Source:"TMDb");
            foreach(var word in A(P(data,"keywords"),film?"keywords":"results"))
            {
                var label=S(word,"name")??"";var normalized=CollectionManagement.Normalize(label);
                // Only explicit franchise / universe labels, never generic shared topics or genres.
                if(!(normalized.Contains(" cinematic universe")||normalized.Contains(" shared universe")||normalized.Contains(" franchise")||normalized.Contains(" univers cinematographique")||normalized.Contains(" univers partage")))continue;
                if(!keywords.TryGetValue(normalized,out var entry))keywords[normalized]=entry=(label,new());
                entry.ids.Add(pair.Key);
            }
        }
        foreach(var item in all.Where(x=>x is Movie or Series or Book||x.GetType().Name=="AudioBook"))
        {
            var key=keyOf(item);
            if(key==null||!works.ContainsKey(key))
            {
                if(key!=null&&ValidKey(key))works.TryAdd(key,LocalWork(item,key));
                else works.TryAdd(LocalKey(item),LocalWork(item));
            }
        }
        foreach(var e in snapshot.Groups.Where(g=>g.Type=="Saga").SelectMany(g=>g.Entries))
            if(!works.ContainsKey(e.Key))works[e.Key]=e;
        foreach(var e in snapshot.Groups.Where(g=>g.Type=="Univers animé").SelectMany(g=>g.Entries))
        {
            works.TryAdd(e.Key,e);
        }
        // Refresh approved remote references at work level, without fetching seasons or claiming completeness.
        foreach(var key in s.Universes.Where(u=>u.Enabled).SelectMany(u=>u.Members.Concat(u.Works.Select(w=>w.Key))).Distinct().Where(k=>k.StartsWith("movie:")||k.StartsWith("tv:")))
        {
            ct.ThrowIfCancellationRequested();
            if(works.ContainsKey(key))continue;
            var film=key.StartsWith("movie:");
            var data=await Tmdb(s,film?"movie/"+key[6..]+"?append_to_response=release_dates,external_ids,keywords":"tv/"+key[3..]+"?append_to_response=external_ids,keywords",ct);
            if(data.ValueKind!=JsonValueKind.Object)continue;
            var title=S(data,film?"title":"name");if(string.IsNullOrWhiteSpace(title))continue;
            var date=Day(S(data,film?"release_date":"first_air_date"));
            works[key]=new(key,title,film?"Film":"Série",Status(date,S(data,"status")),date,Poster(data),Source:"TMDb");
        }
        var entries=works.Values.ToArray();
        var byLocal=entries.Where(x=>x.LocalId!=null).GroupBy(x=>x.LocalId!).ToDictionary(g=>g.Key,g=>g.First());
        var proposals=new Dictionary<string,UniverseSuggestion>();
        void Add(string id,string name,string reason,IEnumerable<Entry> candidates,bool requireMixed)
        {
            var members=candidates.DistinctBy(x=>x.LocalId??x.Key).Take(1000).ToArray();
            if(members.Length<2||members.Count(x=>x.LocalId!=null)<2||(requireMixed&&members.Select(x=>x.Type).Distinct().Count()<2))return;
            if(proposals.Values.Any(p=>p.Works.Select(w=>w.Key).ToHashSet().SetEquals(members.Select(w=>w.Key))))return;
            proposals.TryAdd(id,new(id,name,reason,members));
        }
        // Native mixed collections: read-only evidence, never adopt or modify them.
        foreach(var box in _library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.BoxSet],IsVirtualItem=false}).OfType<BoxSet>())
        {
            ct.ThrowIfCancellationRequested();
            Add("box:"+box.Id.ToString("N"),box.Name,"Collection Jellyfin mixte",box.GetLinkedChildren().Select(x=>x is Episode ep?ep.Series?.Id??Guid.Empty:x.Id).Distinct().Select(id=>byLocal.GetValueOrDefault(id.ToString())).OfType<Entry>(),true);
        }
        foreach(var pair in keywords)
            Add(SuggestionId("keyword",pair.Key),pair.Value.label,"Mot-clé de franchise TMDb",pair.Value.ids.Select(id=>works[id]),false);
        foreach(var saga in snapshot.Groups.Where(g=>g.Type=="Saga"))
        {
            var root=LabelRoot(saga.Title);
            if(!StrongRoot(root))continue;
            var matching=entries.Where(e=>SameRoot(e.Title,root)).Concat(saga.Entries.Select(e=>works.GetValueOrDefault(e.Key)??e));
            Add(SuggestionId("saga",saga.Key),saga.Title,"Saga TMDb et titres apparentés de types différents",matching,true);
        }
        // Index title roots by first two words; a cross-media candidate requires an exact title root,
        // never just a genre, person, studio or shared single generic word.
        var titles=entries.Where(e=>e.LocalId!=null).Select(e=>(e,root:LabelRoot(e.Title))).Where(x=>StrongRoot(x.root)).ToArray();
        var idx=entries.GroupBy(e=>CollectionManagement.Normalize(e.Title).Split(' ')[0]).ToDictionary(g=>g.Key,g=>g.ToArray());
        foreach(var rootGroup in titles.GroupBy(x=>x.root))
        {
            ct.ThrowIfCancellationRequested();
            var root=rootGroup.Key;
            if(!idx.TryGetValue(root.Split(' ')[0],out var candidates))continue;
            var matches=candidates.Where(e=>SameRoot(e.Title,root)).ToArray();
            var name=rootGroup.First().e.Title.Split(':','–','—')[0].Split(" - ")[0];
            Add(SuggestionId("title",root),name,"Titres apparentés entre types de médias : à vérifier",matches,true);
        }
        foreach(var group in snapshot.Groups.Where(g=>g.Type=="Univers animé"))
            Add(group.Key,group.Title,"Relations directes AniList",group.Entries.Select(e=>e.LocalId!=null&&byLocal.TryGetValue(e.LocalId,out var w)?w:e),false);
        snapshot.UniverseWorks=entries.OrderBy(e=>e.Title).ToList();
        snapshot.UniverseSuggestions=proposals.Values.OrderBy(p=>p.Name).ToList();
    }

    private Entry[] ResolveUniverse(Universe universe,Snapshot? snap)
    {
        var catalogue=(snap?.UniverseWorks??[]).Where(w=>w!=null).ToDictionary(w=>w.Key,w=>w);
        // Keep approved remote/manual titles even if a later scan does not find them.
        var legacyKeys=new List<Entry>();
        if(universe.LocalCollectionIds.Count>0)
        {
            var byLocal=catalogue.Values.Where(w=>w.LocalId!=null).GroupBy(w=>w.LocalId!).ToDictionary(g=>g.Key,g=>g.First());
            foreach(var id in universe.LocalCollectionIds)
                if(Guid.TryParse(id,out var cid)&&_library.GetItemById(cid) is BoxSet box)
                    foreach(var member in box.GetLinkedChildren())
                        if(byLocal.TryGetValue((member is Episode ep?ep.Series?.Id??Guid.Empty:member.Id).ToString(),out var entry))legacyKeys.Add(entry);
        }
        var list=universe.Works.Concat(universe.Members.Select(k=>catalogue.GetValueOrDefault(k)??new Entry(k,k,k.StartsWith("tv:")?"Série":k.StartsWith("book:")?"Livre":"Film","À vérifier"))).Concat(legacyKeys).DistinctBy(w=>w.Key);
        return list.Select(w=>
        {
            if(catalogue.TryGetValue(w.Key,out var found))return found;
            if(w.Key.StartsWith("manual:"))
            {
                var exact=catalogue.Values.Where(c=>c.LocalId!=null&&c.Type==w.Type&&CollectionManagement.Normalize(c.Title)==CollectionManagement.Normalize(w.Title)).DistinctBy(c=>c.LocalId).Take(2).ToArray();
                if(exact.Length==1)return w with{LocalId=exact[0].LocalId,Source="Jellyfin (titre exact)"};
            }
            return w with{LocalId=null};
        }).DistinctBy(w=>w.LocalId??w.Key).ToArray();
    }
    internal string? UniverseRevision(string key)
    {
        if(!key.StartsWith("universe:"))return null;
        var u=Config().Universes.FirstOrDefault(u=>u.Enabled&&!u.Preset&&"universe:"+u.Id==key);
        return u==null?null:Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(u,Json))));
    }
    internal Group[] UniverseGroups()
    {
        var s=Config();var snap=Result();
        return s.Universes.Where(u=>u.Enabled&&!u.Preset).Select(u=>new Group{Key="universe:"+u.Id,Title=u.Name,Type="Univers",Partial=true,Entries=ResolveUniverse(u,snap).ToList()}).ToArray();
    }
    internal object UniverseData()
    {
        var s=Config();var snap=Result();
        var known=s.Universes.Where(u=>!u.Preset).ToArray();
        var dismissed=s.DismissedUniverses.ToHashSet();
        var origins=known.Select(u=>u.Origin).Where(o=>o!=null).ToHashSet();
        var suggestions=(snap?.UniverseSuggestions??[]).Where(p=>!dismissed.Contains(p.Id)&&!origins.Contains(p.Id)).ToArray();
        return new{universes=known.Select(u=>new{definition=u,works=ResolveUniverse(u,snap)}),suggestions,hasCatalogue=snap?.UniverseWorks?.Count>0,date=snap?.Date};
    }
    internal async Task<Entry[]> UniverseSearch(string search,bool remote,CancellationToken ct)
    {
        search=(search??"").Trim();if(search.Length<2||search.Length>120)return [];
        var catalogue=Result()?.UniverseWorks??[];
        var hits=catalogue.Where(e=>CollectionManagement.Contains(e.Title,search)||CollectionManagement.Normalize(e.Title).Contains(CollectionManagement.Normalize(search))).DistinctBy(e=>e.LocalId??e.Key).Take(100).ToDictionary(e=>e.Key,e=>e);
        if(!remote)return hits.Values.ToArray();
        if(State().Running)throw new InvalidOperationException("Attendez la fin de l’analyse pour rechercher sur TMDb.");
        var s=Config();if(string.IsNullOrWhiteSpace(s.TmdbToken))throw new InvalidOperationException("Jeton TMDb requis.");
        foreach(var kind in new[]{"movie","tv"})
        {
            using var req=new HttpRequestMessage(HttpMethod.Get,"https://api.themoviedb.org/3/search/"+kind+"?query="+Uri.EscapeDataString(search)+"&language=fr-FR");
            req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",s.TmdbToken.Trim());
            using var response=await _http.SendAsync(req,ct);
            if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Recherche TMDb indisponible ("+(int)response.StatusCode+").");
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach(var item in A(doc.RootElement,"results"))
            {
                if(N(item,"id") is not int id)continue;
                var key=kind+":"+id;var title=S(item,kind=="movie"?"title":"name");
                if(string.IsNullOrWhiteSpace(title))continue;
                var date=Day(S(item,kind=="movie"?"release_date":"first_air_date"));
                hits.TryAdd(key,catalogue.FirstOrDefault(e=>e.Key==key)??new Entry(key,title,kind=="movie"?"Film":"Série",Status(date),date,Poster(item),Source:"TMDb"));
            }
        }
        return hits.Values.ToArray();
    }
}

