namespace Jellyfin.Plugin.CollectionCompleter;

public sealed class Settings
{
    public string TmdbToken { get; set; } = "";
    public bool AniList { get; set; } = true;
    public bool IncludeSpecials { get; set; }
    public List<string> ExcludedLibraries { get; set; } = [];
    public List<string> Ignored { get; set; } = [];
    public Dictionary<string,string> Mapping { get; set; } = new();
    public List<Universe> Universes { get; set; } = Seeds.Create();
}
public sealed class Universe
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Preset { get; set; }
    public List<string> Members { get; set; } = [];
    public List<string> LocalCollectionIds { get; set; } = [];
}
public static class Seeds
{
    // Deliberately editable starter lists, not authoritative franchise catalogues.
    public static List<Universe> Create() =>
    [
        Make("mcu","Marvel Cinematic Universe","movie:1726","movie:1724","movie:10138","movie:10195","movie:1771","movie:24428","movie:99861","movie:299536","movie:299534","tv:85271","tv:84958"),
        Make("dceu","DC Extended Universe (DCEU)","movie:49521","movie:209112","movie:297762","movie:141052","movie:297802"),
        Make("dcu","DC Universe (DCU)","movie:1061474","tv:196492"),
        Make("xmen","X-Men","movie:36657","movie:36658","movie:36668","movie:127585","movie:246655","movie:263115"),
        Make("ssu","Sony's Spider-Man Universe","movie:335983","movie:580489","movie:526896"),
        Make("starwars","Star Wars","movie:11","movie:1891","movie:1892","movie:1893","movie:1894","movie:1895","movie:140607","movie:181808","movie:181812","tv:82856"),
        Make("avatar","Avatar : le dernier maître de l’air","tv:246","tv:33880"),
        Make("wizard","Wizarding World (Harry Potter)","movie:671","movie:672","movie:673","movie:674","movie:675","movie:767","movie:12444","movie:12445","movie:259316","movie:338952","movie:338953"),
        Make("middleearth","Terre du Milieu","movie:120","movie:121","movie:122","movie:49051","movie:57158","movie:122917","tv:84773"),
        Make("startrek","Star Trek","tv:253","tv:655","tv:580","movie:13475","movie:54138","movie:188927"),
        Make("doctorwho","Doctor Who","tv:121","tv:57243","tv:239770"),
        Make("pokemon","Pokémon","tv:60572","movie:10228"),
        Make("dragonball","Dragon Ball","tv:12609","tv:12971","tv:61709"),
        Make("naruto","Naruto","tv:46260","tv:31910","tv:70881")
    ];
    private static Universe Make(string id,string name,params string[] members) => new(){Id=id,Name=name,Members=[..members],Preset=true};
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
public sealed class Snapshot
{
    public DateTimeOffset Date {get;set;}=DateTimeOffset.UtcNow;
    public List<Group> Groups {get;set;}=[];
    public List<Review> Reviews {get;set;}=[];
    public bool Partial {get;set;}
}
public sealed record Progress(bool Running,string Phase,int Done,int Total,string? Message=null,bool Resumable=false);
