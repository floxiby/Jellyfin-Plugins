using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;

namespace Jellyfin.Plugin.CollectionCompleter;

// Read-only local catalogue. No remote request, collection write or metadata update.
public sealed partial class Analyzer
{
    private sealed record LocalFilm(Guid Id,string Key,string Name,string? CollectionId,string? CollectionName,bool Primary);
    private readonly object _localGate=new();
    private LocalFilm[] _localFilms=[];
    private string? _localSignature;
    private DateTimeOffset _localDate;
    private long _localDirty=1,_localObserved,_localRevision;
    internal void MarkLocalChanged()=>Interlocked.Increment(ref _localDirty);
    internal long RefreshLocalSagas(bool force=false)
    {
        var config=Config();
        var signature=System.Text.Json.JsonSerializer.Serialize(new{config.ExcludedLibraries,config.Mapping},Json);
        lock(_localGate)
        {
            var pending=Interlocked.Read(ref _localDirty);
            if(!force&&signature==_localSignature&&(!config.AutoDetectSagas||pending==_localObserved)&&DateTimeOffset.UtcNow-_localDate<TimeSpan.FromMinutes(10))return _localRevision;
            var found=new List<LocalFilm>();
            foreach(var folder in _library.GetVirtualFolders())
            {
                if(config.ExcludedLibraries.Contains(folder.ItemId)||!Guid.TryParse(folder.ItemId,out var folderId))continue;
                foreach(var movie in _library.GetItemList(new InternalItemsQuery{ParentId=folderId,Recursive=true,IncludeItemTypes=[BaseItemKind.Movie],IsVirtualItem=false}).OfType<Movie>())
                {
                    if(!_library.GetLibraryOptions(movie).Enabled)continue;
                    var key=config.Mapping.GetValueOrDefault(movie.Id.ToString())??"movie:"+Provider(movie,"Tmdb");
                    if(!key.StartsWith("movie:")||!ValidKey(key))key="local:"+movie.Id;
                    var cid=Provider(movie,"TmdbCollection");
                    if(!int.TryParse(cid,out var number)||number<=0)cid=null;
                    var primary=Convert.ToString(movie.PrimaryVersionId);
                    found.Add(new(movie.Id,key,movie.Name,cid,movie.TmdbCollectionName,string.IsNullOrEmpty(primary)||primary==Guid.Empty.ToString()));
                }
            }
            var next=found.DistinctBy(m=>m.Id).OrderBy(m=>m.Id).ToArray();
            if(!_localFilms.SequenceEqual(next)||_localSignature!=signature){_localFilms=next;_localRevision++;}
            _localSignature=signature;_localObserved=pending;_localDate=DateTimeOffset.UtcNow;
            return _localRevision;
        }
    }
    internal Dictionary<Guid,string> LocalFilmKeys()
    {
        lock(_localGate)return _localFilms.ToDictionary(m=>m.Id,m=>m.Key);
    }
    internal static string SagaName(string title,bool strip)
    {
        if(!strip)return title;
        var trimmed=System.Text.RegularExpressions.Regex.Replace(title,@"\s*(?:[-:–—]\s*)?\b(?:(?:la|the)\s+)?(?:collection|saga|box\s*set)\s*$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        return string.IsNullOrWhiteSpace(trimmed)?title:trimmed;
    }
    internal Group[] LocalSagaGroups(Settings config,BoxSet[] boxes)
    {
        LocalFilm[] movies;
        lock(_localGate)movies=_localFilms;
        var reference=(Result()?.Groups??[]).Where(g=>g.Type=="Saga").ToDictionary(g=>g.Key);
        var byKey=movies.GroupBy(m=>m.Key).ToDictionary(g=>g.Key,g=>g.OrderByDescending(m=>m.Primary).ThenBy(m=>m.Id).First());
        var byId=movies.ToDictionary(m=>m.Id);
        var localGroups=movies.Where(m=>m.CollectionId!=null&&m.Key.StartsWith("movie:")).GroupBy(m=>"collection:"+m.CollectionId).ToDictionary(g=>g.Key,g=>g.DistinctBy(x=>x.Key).ToArray());
        var existing=boxes.Where(b=>int.TryParse(Provider(b,"Tmdb"),out var n)&&n>0).GroupBy(b=>"collection:"+Provider(b,"Tmdb")).ToDictionary(g=>g.Key,g=>g.First().Name);
        var result=new List<Group>();
        foreach(var key in reference.Keys.Concat(localGroups.Keys).Distinct())
        {
            var remote=reference.GetValueOrDefault(key);
            var local=localGroups.GetValueOrDefault(key)??[];
            var entries=(remote?.Entries??[]).Select(e=>e with{LocalId=byKey.TryGetValue(e.Key,out var m)?m.Id.ToString():Guid.TryParse(e.LocalId,out var previous)&&byId.TryGetValue(previous,out var fallback)&&fallback.Key.StartsWith("local:")?fallback.Id.ToString():null}).DistinctBy(e=>e.Key).ToDictionary(e=>e.Key);
            foreach(var m in local)
                if(!entries.ContainsKey(m.Key))entries[m.Key]=new(m.Key,m.Name,"Film","Sorti",LocalId:byKey[m.Key].Id.ToString(),Source:"Jellyfin (TMDb)");
            var owned=entries.Values.Count(e=>e.LocalId!=null&&!config.Ignored.Contains(e.Key));
            if(owned<config.MinimumSagaMovies&&!existing.ContainsKey(key))continue;
            // Do not propose deletion, or treat a locally inferred reference as exhaustive.
            if(owned==0)continue;
            var name=remote?.Title??local.Select(m=>m.CollectionName).FirstOrDefault(n=>!string.IsNullOrWhiteSpace(n))??existing.GetValueOrDefault(key);
            if(string.IsNullOrWhiteSpace(name))continue; // No guessed collection names.
            result.Add(new Group{Key=key,Title=SagaName(name,config.StripCollectionKeywords),Type="Saga",Poster=remote?.Poster,
                Partial=remote==null||remote.Partial||entries.Count!=remote.Entries.Count,Entries=entries.Values.ToList()});
        }
        return result.ToArray();
    }
}
