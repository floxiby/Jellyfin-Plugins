using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed partial class Analyzer
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web){WriteIndented=true,DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.Never};
    private readonly string _path;
    private readonly ILibraryManager _library;
    private readonly ILogger _log;
    private readonly object _gate=new();
    private readonly HttpClient _http=new(){Timeout=TimeSpan.FromSeconds(35)};
    private readonly Dictionary<string,JsonElement> _responses=new();
    private DateTimeOffset _lastTmdb=DateTimeOffset.MinValue,_lastAni=DateTimeOffset.MinValue;
    private CancellationTokenSource? _cancel;
    private Progress _progress=new(false,"En attente",0,0);
    private Settings _settings;
    private Snapshot? _snapshot;
    public Analyzer(string path,ILibraryManager library,ILogger logger)
    {
        _path=path; _library=library; _log=logger;
        _settings=Read<Settings>("settings.json")??new();
        // Existing files may omit lists or persist explicit null values.
        _settings.Ignored??=[];
        _settings.ExcludedLibraries??=[];
        _settings.Mapping??=new();
        _settings.Universes??=[];
        _settings.DismissedUniverses??=[];
        // Preserve the full legacy configuration in a separate backup before retiring presets.
        if(_settings.Universes.Any(u=>u?.Preset==true))
        {
            var backup=Path.Combine(_path,"universes-legacy-0.3.json");
            if(!File.Exists(backup))Write("universes-legacy-0.3.json",_settings.Universes);
            _settings.Universes=_settings.Universes.Where(u=>u!=null&&!u.Preset).ToList();
            Write("settings.json",_settings);
        }
        foreach(var universe in _settings.Universes.Where(u=>u!=null))
        {
            universe.Members??=[];
            universe.LocalCollectionIds??=[];
            universe.Works??=[];
        }
        _settings.TmdbToken??="";
        _settings.MinimumSagaMovies=Math.Clamp(_settings.MinimumSagaMovies,2,20);
        _snapshot=Read<Snapshot>("result.json");
    }
    private T? Read<T>(string name) where T:class { string p=Path.Combine(_path,name); return File.Exists(p)?JsonSerializer.Deserialize<T>(File.ReadAllText(p),Json):null; }
    private void Write<T>(string name,T data)
    {
        string p=Path.Combine(_path,name),tmp=p+".tmp"; File.WriteAllText(tmp,JsonSerializer.Serialize(data,Json)); File.Move(tmp,p,true);
    }
    public Settings Config(){lock(_gate)return JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(_settings,Json),Json)!;}
    public Snapshot? Result(){lock(_gate)return _snapshot;}
    public Progress State(){lock(_gate)return _progress;}
    public object Libraries()=>_library.GetVirtualFolders().Select(f=>new {id=f.ItemId,name=f.Name}).ToArray();
    public object Books()=>_library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.Book],IsVirtualItem=false}).Select(b=>new {id=b.Id,name=b.Name}).ToArray();
    public object Collections()=>_library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.BoxSet],IsVirtualItem=false}).OfType<MediaBrowser.Controller.Entities.Movies.BoxSet>().Select(b=>new {id=b.Id,name=b.Name}).ToArray();
    public void Save(Settings s)
    {
        lock(_gate)
        {
            if(_progress.Running)throw new InvalidOperationException("Analyse en cours.");
            if(string.IsNullOrWhiteSpace(s.TmdbToken))s.TmdbToken=_settings.TmdbToken;
            if(s.TmdbToken=="__CLEAR__")s.TmdbToken="";
            if(s.Universes==null||s.Ignored==null||s.ExcludedLibraries==null||s.Mapping==null||s.Universes.Any(u=>u==null||u.Preset||string.IsNullOrWhiteSpace(u.Name)||u.Name.Length>120||!ValidUniverseId(u.Id)||u.Members==null||u.LocalCollectionIds==null||u.Members.Any(m=>m==null||!ValidKey(m))||u.Works==null||u.Works.Count>1000||u.Works.Any(w=>!ValidUniverseWork(w)))||s.Universes.Select(u=>u.Id).Distinct().Count()!=s.Universes.Count)throw new InvalidOperationException("Configuration invalide.");
            s.MinimumSagaMovies=Math.Clamp(s.MinimumSagaMovies,2,20);
            s.Ignored=s.Ignored.Distinct().ToList();
            s.DismissedUniverses=(s.DismissedUniverses??[]).Where(x=>!string.IsNullOrWhiteSpace(x)&&x.Length<=200).Distinct().Take(10000).ToList();
            foreach(var u in s.Universes)u.Works=u.Works.DistinctBy(w=>w.Key).Select(w=>w with{LocalId=null}).ToList();
            Write("settings.json",s); _settings=s; MarkLocalChanged();
        }
    }
    public void Start(bool resume)
    {
        lock(_gate)
        {
            if(_progress.Running)throw new InvalidOperationException("Une analyse est déjà en cours.");
            if(string.IsNullOrWhiteSpace(_settings.TmdbToken))throw new InvalidOperationException("Renseignez le jeton TMDb.");
            if(!resume){_responses.Clear(); _lastTmdb=DateTimeOffset.MinValue; _lastAni=DateTimeOffset.MinValue;}
            _cancel=new();
            var token=_cancel.Token;
            var settings=Config();
            _progress=new(true,"Inventaire local",0,0);
            _=Task.Run(()=>Run(settings,token));
        }
    }
    public void Stop(){lock(_gate)_cancel?.Cancel();}
    private void Set(Progress p){lock(_gate)_progress=p;}
    private async Task Run(Settings s,CancellationToken ct)
    {
        try
        {
            var result=await Scan(s,ct);
            ct.ThrowIfCancellationRequested();
            lock(_gate)
            {
                Write("result.json",result); _snapshot=result;
                _progress=new(false,"Analyse terminée",result.Groups.Count,result.Groups.Count,result.Partial?"Certaines données sont à vérifier.":null);
                _responses.Clear();
            }
        }
        catch(OperationCanceledException){Set(new(false,"Analyse interrompue",0,0,"Les résultats précédents sont conservés.",true));}
        catch(Exception ex)
        {
            // Never log headers, URL query strings, or tokens.
            _log.LogWarning("Collection Completer analyse interrompue : {Type}",ex.GetType().Name);
            Set(new(false,"Analyse interrompue",0,0,"Échec réseau, quota ou données indisponibles. Le dernier résultat est conservé. "+(ex is SourceException?ex.Message:"Consultez les journaux Jellyfin."),true));
        }
    }
    private sealed class SourceException(string message):Exception(message);
    private static string? S(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static int? N(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int n)?n:null;
    private static JsonElement P(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(k,out var v)?v:default;
    private static IEnumerable<JsonElement> A(JsonElement e,string k)=>P(e,k).ValueKind==JsonValueKind.Array?P(e,k).EnumerateArray().ToArray():[];
    private static string? Poster(JsonElement e)=>S(e,"poster_path") is {Length:>0} p?"https://image.tmdb.org/t/p/w342"+p:null;
    private async Task<JsonElement> Request(string key,Func<HttpRequestMessage> build,bool anime,CancellationToken ct,bool cache=true)
    {
        if(cache&&_responses.TryGetValue(key,out var found))return found;
        for(int i=0;i<4;i++)
        {
            var last=anime?_lastAni:_lastTmdb;
            var delay=last.AddMilliseconds(anime?2300:550)-DateTimeOffset.UtcNow;
            if(delay>TimeSpan.Zero)await Task.Delay(delay,ct);
            using var req=build(); if(anime)_lastAni=DateTimeOffset.UtcNow;else _lastTmdb=DateTimeOffset.UtcNow;
            using var response=await _http.SendAsync(req,ct);
            if(response.StatusCode==HttpStatusCode.NotFound)return default;
            if(response.StatusCode==HttpStatusCode.TooManyRequests||(int)response.StatusCode>=500)
            {
                if(i==3)throw new SourceException(anime?"AniList temporairement indisponible.":"TMDb temporairement indisponible.");
                var wait=response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromSeconds(5*(i+1));
                await Task.Delay(wait>TimeSpan.Zero?wait:TimeSpan.FromSeconds(1),ct);continue;
            }
            if(!response.IsSuccessStatusCode)throw new SourceException((anime?"AniList":"TMDb")+" : HTTP "+(int)response.StatusCode);
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var value=doc.RootElement.Clone();
            if(anime&&P(value,"errors").ValueKind==JsonValueKind.Array)throw new SourceException("AniList : réponse GraphQL invalide.");
            if(cache)_responses[key]=value;
            return value;
        }
        throw new SourceException("Source indisponible.");
    }
    private Task<JsonElement> Tmdb(Settings s,string endpoint,CancellationToken ct,bool cache=true)
    {
        string sep=endpoint.Contains('?')?"&":"?";
        return Request("tmdb:"+endpoint,()=>{
            var r=new HttpRequestMessage(HttpMethod.Get,"https://api.themoviedb.org/3/"+endpoint+sep+"language=fr-FR");
            r.Headers.Authorization=new AuthenticationHeaderValue("Bearer",s.TmdbToken.Trim());return r;
        },false,ct,cache);
    }
    private Task<JsonElement> Ani(int id,string field,CancellationToken ct)
    {
        const string fields="id idMal format status title { romaji english native } startDate { year month day } coverImage { large } relations { edges { relationType node { id idMal type format status title { romaji english native } startDate { year month day } coverImage { large } } } }";
        var body=JsonSerializer.Serialize(new{query="query($id:Int){Media("+field+":$id,type:ANIME){"+fields+"}}",variables=new{id}});
        return Request("ani:"+field+":"+id,()=>new HttpRequestMessage(HttpMethod.Post,"https://graphql.anilist.co"){Content=new StringContent(body,Encoding.UTF8,"application/json")},true,ct);
    }
    public async Task<string> Test(string token,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(token))token=Config().TmdbToken;
        if(State().Running)throw new InvalidOperationException("Analyse en cours.");
        // Separate request: do not affect ongoing result or cache.
        using var req=new HttpRequestMessage(HttpMethod.Get,"https://api.themoviedb.org/3/configuration");
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token.Trim());
        using var r=await _http.SendAsync(req,ct);return r.IsSuccessStatusCode?"Connexion TMDb réussie.":"TMDb : HTTP "+(int)r.StatusCode;
    }
    private static string? Provider(BaseItem item,string key)=>item.ProviderIds.FirstOrDefault(x=>x.Key.Equals(key,StringComparison.OrdinalIgnoreCase)).Value;
    private static string Status(string? date,string? status=null)
    {
        if(status is "Canceled" or "Cancelled" or "CANCELLED")return "Annulé";
        if(DateOnly.TryParse(date,out var d)) return d<=DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1))?"Sorti":"À venir";
        return status is "Planned" or "In Production" or "Post Production" or "NOT_YET_RELEASED"?"Annoncé":"À vérifier";
    }
    private static string? Day(string? s)=>s is {Length:>=10}?s[..10]:null;
    private static string? PickRelease(JsonElement movie)
    {
        var countries=A(P(movie,"release_dates"),"results").ToList();
        string? Find(string? code,params int[] types)=>countries.Where(x=>S(x,"iso_3166_1")==code).SelectMany(x=>A(x,"release_dates")).Where(x=>N(x,"type") is int t&&types.Contains(t)).Select(x=>Day(S(x,"release_date"))).Where(x=>x!=null).Order().FirstOrDefault();
        var origins=A(movie,"origin_country").Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()).ToList();
        if(origins.Count==0)origins=A(movie,"production_countries").Select(x=>S(x,"iso_3166_1")).ToList();
        return Find("FR",2,3)??origins.Select(c=>Find(c,2,3)).FirstOrDefault(x=>x!=null)??Find("FR",4)??origins.Select(c=>Find(c,4)).FirstOrDefault(x=>x!=null);
    }
    private async Task<Snapshot> Scan(Settings s,CancellationToken ct)
    {
        var snapshot=new Snapshot();
        var local=new Dictionary<string,List<BaseItem>>();
        var all=new List<BaseItem>();
        foreach(var folder in _library.GetVirtualFolders())
        {
            ct.ThrowIfCancellationRequested();
            if(s.ExcludedLibraries.Contains(folder.ItemId)||!Guid.TryParse(folder.ItemId,out var folderId))continue;
            all.AddRange(_library.GetItemList(new InternalItemsQuery{ParentId=folderId,Recursive=true,IncludeItemTypes=[BaseItemKind.Movie,BaseItemKind.Series,BaseItemKind.Episode,BaseItemKind.Book,BaseItemKind.AudioBook],IsVirtualItem=false}));
        }
        all=all.DistinctBy(x=>x.Id).ToList();
        string? Key(BaseItem i)
        {
            if(s.Mapping.TryGetValue(i.Id.ToString(),out var mapped)&&ValidKey(mapped))return mapped;
            string type=i is MediaBrowser.Controller.Entities.Movies.Movie?"movie":i is Series?"tv":"";
            return type!=""&&int.TryParse(Provider(i,"Tmdb"),out int id)?type+":"+id:null;
        }
        foreach(var item in all.Where(x=>x is MediaBrowser.Controller.Entities.Movies.Movie or Series))
        {
            var key=Key(item);
            if(key==null&&Provider(item,"Imdb") is {Length:>0} imdb)
            {
                var match=await Tmdb(s,"find/"+Uri.EscapeDataString(imdb)+"?external_source=imdb_id",ct);
                var type=item is Series?"tv":"movie";
                var found=A(match,type+"_results").ToArray();
                if(found.Length==1&&N(found[0],"id") is int tid)key=type+":"+tid;
            }
            if(key==null){snapshot.Reviews.Add(new(item.Name,"Identifiant TMDb introuvable.",item.Id.ToString()));continue;}
            if(!local.TryGetValue(key,out var list))local[key]=list=[];
            list.Add(item);
        }
        var episodes=all.OfType<Episode>().GroupBy(e=>e.Series?.Id??Guid.Empty).ToDictionary(x=>x.Key,x=>x.ToList());
        var movieDetails=new Dictionary<string,Entry>();
        var seriesDetails=new Dictionary<string,Group>();
        async Task<Entry> Movie(string key)
        {
            if(movieDetails.TryGetValue(key,out var existing))return existing;
            var m=await Tmdb(s,"movie/"+key[6..]+"?append_to_response=release_dates,external_ids,keywords",ct);
            if(m.ValueKind!=JsonValueKind.Object)throw new SourceException("Film TMDb introuvable : "+key);
            var held=local.GetValueOrDefault(key)?.OrderBy(x=>x is MediaBrowser.Controller.Entities.Movies.Movie movie&&!string.IsNullOrEmpty(Convert.ToString(movie.PrimaryVersionId))&&Convert.ToString(movie.PrimaryVersionId)!=Guid.Empty.ToString()).FirstOrDefault();
            var date=PickRelease(m);
            var state=Status(date,S(m,"status"));
            var entry=new Entry(key,S(m,"title")??held?.Name??key,"Film",state,date,Poster(m),LocalId:held?.Id.ToString(),Imdb:S(m,"imdb_id")??S(P(m,"external_ids"),"imdb_id"),Source:"TMDb");
            if(state=="À vérifier")snapshot.Reviews.Add(new(entry.Title,"Date de sortie cinéma ou numérique non confirmée.",entry.LocalId));
            return movieDetails[key]=entry;
        }
        async Task<Group> SeriesGroup(string key)
        {
            if(seriesDetails.TryGetValue(key,out var existing))return existing;
            var data=await Tmdb(s,"tv/"+key[3..]+"?append_to_response=external_ids,keywords",ct);
            if(data.ValueKind!=JsonValueKind.Object)throw new SourceException("Série TMDb introuvable : "+key);
            var members=local.GetValueOrDefault(key)??[];
            var eps=members.SelectMany(x=>episodes.GetValueOrDefault(x.Id)??[]).ToList();
            var group=new Group{Key=key,Title=S(data,"name")??members.FirstOrDefault()?.Name??key,Type="Série",Poster=Poster(data)};
            var alternate=members.OfType<Series>().Any(x=>!string.IsNullOrWhiteSpace(x.DisplayOrder)&&!x.DisplayOrder.Equals("aired",StringComparison.OrdinalIgnoreCase)&&!x.DisplayOrder.Equals("default",StringComparison.OrdinalIgnoreCase));
            if(alternate) {group.Partial=true;snapshot.Partial=true;snapshot.Reviews.Add(new(group.Title,"Ordre alternatif : seules les correspondances par identifiant TMDb sont fiables.",members.FirstOrDefault()?.Id.ToString()));}
            foreach(var season in A(data,"seasons"))
            {
                ct.ThrowIfCancellationRequested();
                if(N(season,"season_number") is not int sn)continue;
                var detail=await Tmdb(s,"tv/"+key[3..]+"/season/"+sn,ct);
                if(detail.ValueKind!=JsonValueKind.Object){group.Partial=true;snapshot.Partial=true;continue;}
                foreach(var ep in A(detail,"episodes"))
                {
                    if(N(ep,"episode_number") is not int en)continue;
                    var held=eps.FirstOrDefault(x=>N(ep,"id") is int eid&&Provider(x,"Tmdb")==eid.ToString())??(!alternate?eps.FirstOrDefault(x=>x.ParentIndexNumber==sn&&x.IndexNumber<=en&&(x.IndexNumberEnd??x.IndexNumber)>=en):null);
                    var date=Day(S(ep,"air_date"));
                    var status=alternate&&held==null?"À vérifier":Status(date,date==null && S(data,"status") is "Planned" or "In Production" ? "Planned" : null);
                    var entry=new Entry(key+":s"+sn+":e"+en,S(ep,"name")??"Épisode "+en,sn==0?"Spécial":"Épisode",status,date,Poster(data),sn,en,held?.Id.ToString(),Source:"TMDb",ParentTitle:group.Title,Imdb:S(P(data,"external_ids"),"imdb_id"),Tvdb:N(P(data,"external_ids"),"tvdb_id")?.ToString());
                    group.Entries.Add(entry);
                }
            }
            if(!group.Entries.Any()) {group.Partial=true;snapshot.Partial=true;snapshot.Reviews.Add(new(group.Title,"Aucun épisode de référence disponible.",members.FirstOrDefault()?.Id.ToString()));}
            return seriesDetails[key]=group;
        }
        var movieKeys=local.Keys.Where(k=>k.StartsWith("movie:")).ToArray();
        var sagaIds=new Dictionary<int,List<string>>();
        int done=0,total=movieKeys.Length+local.Keys.Count(k=>k.StartsWith("tv:"));
        foreach(var key in movieKeys)
        {
            ct.ThrowIfCancellationRequested();Set(new(true,"Détection des sagas",done++,total));
            var known=local[key].Select(x=>Provider(x,"TmdbCollection")).Where(x=>int.TryParse(x,out var n)&&n>0).Distinct().ToArray();
            int? collectionId=known.Length==1?int.Parse(known[0]!):null;
            if(collectionId==null){var m=await Tmdb(s,"movie/"+key[6..]+"?append_to_response=release_dates,external_ids,keywords",ct);collectionId=N(P(m,"belongs_to_collection"),"id");}
            if(collectionId is int cid)
            {if(!sagaIds.TryGetValue(cid,out var seeds))sagaIds[cid]=seeds=[];seeds.Add(key);}
        }
        var existingSagaIds=_library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.BoxSet],IsVirtualItem=false}).Select(b=>Provider(b,"Tmdb")).OfType<string>().ToHashSet();
        foreach(var pair in sagaIds.Where(x=>x.Value.Distinct().Count()>=s.MinimumSagaMovies||existingSagaIds.Contains(x.Key.ToString())))
        {
            var remote=await Tmdb(s,"collection/"+pair.Key,ct);
            if(remote.ValueKind!=JsonValueKind.Object)continue;
            var g=new Group{Key="collection:"+pair.Key,Title=S(remote,"name")??"Collection "+pair.Key,Type="Saga",Poster=Poster(remote)};
            foreach(var part in A(remote,"parts"))if(N(part,"id") is int id)g.Entries.Add(await Movie("movie:"+id));
            snapshot.Groups.Add(g);
        }
        foreach(var key in local.Keys.Where(k=>k.StartsWith("tv:")).ToArray())
        {
            Set(new(true,"Analyse des séries",done++,total));snapshot.Groups.Add(await SeriesGroup(key));
        }
        if(s.AniList)
        {
            var seen=new HashSet<int>();
            foreach(var localItem in all.Where(x=>x is Series or MediaBrowser.Controller.Entities.Movies.Movie))
            {
                ct.ThrowIfCancellationRequested();
                string? aid=Provider(localItem,"AniList"),mal=Provider(localItem,"MAL")??Provider(localItem,"MyAnimeList");
                if(!int.TryParse(aid??mal,out int id))continue;
                Set(new(true,"Relations AniList",done,total));
                var data=P(P(await Ani(id,aid!=null?"id":"idMal",ct),"data"),"Media");
                var anid=N(data,"id");if(anid==null||!seen.Add(anid.Value))continue;
                var related=A(P(data,"relations"),"edges").Where(e=>S(e,"relationType") is "SEQUEL" or "PREQUEL" or "SIDE_STORY" or "SPIN_OFF" or "PARENT").Select(e=>P(e,"node")).Where(n=>S(n,"type")=="ANIME").ToList();
                var nodes=new[]{data}.Concat(related).DistinctBy(n=>N(n,"id")).ToArray();
                // Only report an anime relation when a second owned work can be identified explicitly.
                BaseItem? Held(JsonElement n)=>all.FirstOrDefault(x=>Provider(x,"AniList")==N(n,"id")?.ToString()&&N(n,"id")!=null||Provider(x,"MAL")==N(n,"idMal")?.ToString()&&N(n,"idMal")!=null||Provider(x,"MyAnimeList")==N(n,"idMal")?.ToString()&&N(n,"idMal")!=null);
                if(nodes.Count(n=>Held(n)!=null)<2)continue;
                string Title(JsonElement n)=>S(P(n,"title"),"english")??S(P(n,"title"),"romaji")??"Animé";
                var group=new Group{Key="ani:"+anid,Title=Title(data)+" et œuvres liées",Type="Univers animé",Partial=true};
                foreach(var n in nodes)
                {
                    var ni=N(n,"id");if(ni==null)continue;seen.Add(ni.Value);
                    var h=Held(n);var tm=h==null?null:Key(h);
                    // Do not inflate global metrics with alternate identities; related anime are informational.
                    var dt=P(n,"startDate");string? date=N(dt,"year") is int yy&&N(dt,"month") is int mm&&N(dt,"day") is int dd?$"{yy:D4}-{mm:D2}-{dd:D2}":null;
                    group.Entries.Add(new("ani:"+ni,Title(n),"Animé",Status(date,S(n,"status")),date,S(P(n,"coverImage"),"large"),LocalId:h?.Id.ToString(),AniId:ni.ToString(),Source:"AniList"));
                }
                snapshot.Groups.Add(group);
            }
        }
        Set(new(true,"Détection des univers",done,total));
        await BuildUniverseCatalogue(s,snapshot,all,local,Key,ct);
        snapshot.Date=DateTimeOffset.UtcNow;return snapshot;
    }
    internal static bool ValidKey(string key)=>key.StartsWith("movie:")&&int.TryParse(key[6..],out var m)&&m>0||key.StartsWith("tv:")&&int.TryParse(key[3..],out var t)&&t>0||key.StartsWith("book:")&&Guid.TryParse(key[5..],out _);
}

