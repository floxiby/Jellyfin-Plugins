namespace Jellyfin.Plugin.CollectionCompleter;

public sealed class Settings
{
    public string TmdbToken { get; set; } = "";
    public bool AniList { get; set; } = true;
    public bool IncludeSpecials { get; set; }
    public bool AutoDetectSagas { get; set; } = true;
    public int MinimumSagaMovies { get; set; } = 2;
    public bool StripCollectionKeywords { get; set; }
    public List<string> ExcludedLibraries { get; set; } = [];
    public List<string> Ignored { get; set; } = [];
    public Dictionary<string,string> Mapping { get; set; } = new();
    public List<Universe> Universes { get; set; } = [];
    public List<string> DismissedUniverses { get; set; } = [];
}
public sealed class Universe
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Preset { get; set; }
    public List<string> Members { get; set; } = [];
    public List<string> LocalCollectionIds { get; set; } = [];
    public List<Entry> Works { get; set; } = [];
    public string? Origin { get; set; }
}
public sealed record Entry(string Key,string Title,string Type,string Status,string? Date=null,string? Poster=null,int? Season=null,int? Episode=null,string? LocalId=null,string? Imdb=null,string? AniId=null,string? Source=null,string? ParentTitle=null,string? Tvdb=null,string? Anidb=null);
public sealed class Group
{
    public string Key {get;set;}="";
    public string Title {get;set;}="";
    public string Type {get;set;}="";
    public string? Poster {get;set;}
    public bool Partial {get;set;}
    public List<Entry> Entries {get;set;}=[];
}
public sealed record Review(string Title,string Reason,string? LocalId=null);
public sealed record UniverseSuggestion(string Id,string Name,string Reason,Entry[] Works);
public sealed class Snapshot
{
    public DateTimeOffset Date {get;set;}=DateTimeOffset.UtcNow;
    public List<Group> Groups {get;set;}=[];
    public List<Review> Reviews {get;set;}=[];
    public bool Partial {get;set;}
    public List<Entry> UniverseWorks {get;set;}=[];
    public List<UniverseSuggestion> UniverseSuggestions {get;set;}=[];
}
public sealed record Progress(bool Running,string Phase,int Done,int Total,string? Message=null,bool Resumable=false);

