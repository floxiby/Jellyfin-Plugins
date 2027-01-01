using System.Globalization;
using System.Text;
using System.Text.Json;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed record MediaChoice(Guid Id,string Name,string Type,int? Year=null,int Score=0,string Reason="");
public sealed record CollectionCandidate(string Key,string Name,string Action,Guid? TargetId,MediaChoice[] Before,MediaChoice[] Suggested,bool Partial,string Note,Guid[] Duplicates);
public sealed record ThemeQuery(string Name,string Terms,string Field="all",bool MatchAll=false,string Exclude="",bool Remote=false);
public sealed record ThemeResult(string Key,MediaChoice[] Local,Entry[] Missing,string Note);
public sealed record ReviewRequest(string Key,string Name,Guid[] Selected,Guid[] Removed,bool ConfirmRemoval=false);
public sealed record CollectionPlan(string Token,string Key,string Name,Guid? TargetId,MediaChoice[] Before,MediaChoice[] After,DateTimeOffset Expires);
public sealed record ApplyRequest(string Token,bool Confirm);
public sealed record HistoryRecord(string Id,string Key,string Name,Guid? TargetId,Guid[] Before,Guid[] After,DateTimeOffset Date,string Status,bool Created);
public sealed class ManagementState
{
    public Dictionary<string,Guid> Managed {get;set;}=new();
    public Dictionary<string,ThemeQuery> Themes {get;set;}=new();
    public HashSet<string> Excluded {get;set;}=[];
    public List<HistoryRecord> History {get;set;}=[];
}

public sealed class CollectionManagement
{
    private readonly Analyzer _analyzer;
    private readonly ILibraryManager _library;
    private readonly ICollectionManager _collections;
    private readonly string _file;
    private readonly SemaphoreSlim _gate=new(1,1);
    private readonly Dictionary<string,CollectionPlan> _plans=new();
    private readonly Dictionary<string,ThemeResult> _themes=new();
    private ManagementState _state;
    public CollectionManagement(string path,Analyzer analyzer,ILibraryManager library,ICollectionManager collections)
    {
        _analyzer=analyzer;_library=library;_collections=collections;
        _file=Path.Combine(path,"management.json");
        _state=File.Exists(_file)?JsonSerializer.Deserialize<ManagementState>(File.ReadAllText(_file),Analyzer.Json)??new():new();
    }
    private void Save()
    {
        var tmp=_file+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(_state,Analyzer.Json));File.Move(tmp,_file,true);
    }
    private void EnsureIdle()
    { if(_analyzer.State().Running)throw new InvalidOperationException("Attendez la fin de l’analyse."); }
    private BoxSet[] Boxes()=>_library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.BoxSet],IsVirtualItem=false}).OfType<BoxSet>().ToArray();
    private static MediaChoice Choice(BaseItem b)=>new(b.Id,b.Name,b.GetType().Name,b.ProductionYear);
    private static MediaChoice[] Members(BoxSet b)=>b.GetLinkedChildren().Select(Choice).DistinctBy(x=>x.Id).OrderBy(x=>x.Name).ToArray();
    private static string? Provider(BaseItem x,string key)=>x.ProviderIds.FirstOrDefault(p=>p.Key.Equals(key,StringComparison.OrdinalIgnoreCase)).Value;
    internal static string Normalize(string? value)=>string.Join(" ",(value??"").Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).Select(c=>char.IsLetterOrDigit(c)?char.ToLowerInvariant(c):' ').Aggregate(new StringBuilder(),(b,c)=>b.Append(c)).ToString().Split(' ',StringSplitOptions.RemoveEmptyEntries));
    internal static bool Contains(string text,string term)=>(" "+Normalize(text)+" ").Contains(" "+Normalize(term)+" ",StringComparison.Ordinal);
    internal static string[] Terms(string? s)=>(s??"").Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Where(t=>Normalize(t).Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
    private static string ValidName(string name)
    {
        name=(name??"").Trim();
        if(name.Length is <1 or >120||name.Any(char.IsControl)||name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|'])>=0)throw new InvalidOperationException("Nom de collection invalide.");
        return name;
    }
    private BaseItem[] Inventory()
    {
        var config=_analyzer.Config();var items=new List<BaseItem>();
        foreach(var f in _library.GetVirtualFolders())
            if(!config.ExcludedLibraries.Contains(f.ItemId)&&Guid.TryParse(f.ItemId,out var id))
                items.AddRange(_library.GetItemList(new InternalItemsQuery{ParentId=id,Recursive=true,IsVirtualItem=false,IncludeItemTypes=[BaseItemKind.Movie,BaseItemKind.Series,BaseItemKind.Book,BaseItemKind.AudioBook,BaseItemKind.MusicVideo,BaseItemKind.MusicAlbum,BaseItemKind.Audio,BaseItemKind.Episode]}));
        return items.DistinctBy(x=>x.Id).ToArray();
    }
    private static BaseItem? ParentWork(BaseItem? x)=>x is Episode e?e.Series:x;
    private bool IsManaged(string key,BoxSet box)=>_state.Managed.TryGetValue(key,out var id)&&id==box.Id;
    private bool Official(string key,BoxSet box)=>key.StartsWith("collection:")&&Provider(box,"Tmdb")==key[11..];
    private Dictionary<Guid,MediaChoice[]> _boxMembers=new();
    private CollectionCandidate Candidate(string key,string name,MediaChoice[] suggested,bool partial,BoxSet[] boxes)
    {
        var wanted=suggested.Select(x=>x.Id).ToHashSet();
        var byId=boxes.Where(b=>IsManaged(key,b)||Official(key,b)).ToArray();
        var bySimilarity=boxes.Where(b=>Normalize(b.Name)==Normalize(name)||(wanted.Count>=2&&_boxMembers[b.Id].Length>=2&&_boxMembers[b.Id].All(x=>wanted.Contains(x.Id)))).ToArray();
        var target=byId.OrderByDescending(b=>IsManaged(key,b)).ThenBy(b=>b.Id).FirstOrDefault();
        var duplicates=byId.Concat(bySimilarity).DistinctBy(b=>b.Id).Where(b=>b.Id!=target?.Id).Select(b=>b.Id).ToArray();
        if(target==null&&bySimilarity.Length>0)return new(key,name,"protected",null,Members(bySimilarity[0]),suggested,partial,"Collection existante personnalisée ou correspondance incertaine : aucune modification.",duplicates);
        if(target==null)return new(key,name,suggested.Length>=2?"create":"insufficient",null,[],suggested,partial,"",duplicates);
        var before=Members(target);
        var action=target.IsLocked?"protected":before.Select(x=>x.Id).ToHashSet().SetEquals(wanted)?"same":"update";
        return new(key,target.Name,action,target.Id,before,suggested,partial,target.IsLocked?"Collection verrouillée.":duplicates.Length>0?"Doublons possibles : sources conservées, aucune suppression automatique.":"",duplicates);
    }
    private CollectionCandidate[] Build()
    {
        var settings=_analyzer.Config();var boxes=Boxes();_boxMembers=boxes.ToDictionary(b=>b.Id,Members);var list=new List<CollectionCandidate>();
        foreach(var g in _analyzer.Result()?.Groups??[])
        {
            if(g.Type=="Série"||settings.Ignored.Contains(g.Key)||_state.Excluded.Contains(g.Key))continue;
            var media=g.Entries.Where(e=>!settings.Ignored.Contains(e.Key)&&!(e.Key.StartsWith("tv:")&&settings.Ignored.Contains(string.Join(':',e.Key.Split(':').Take(2))))&&Guid.TryParse(e.LocalId,out _))
                .Select(e=>ParentWork(_library.GetItemById(Guid.Parse(e.LocalId!)))).Where(x=>x!=null&&x is not BoxSet).Select(x=>Choice(x!)).DistinctBy(x=>x.Id).ToArray();
            list.Add(Candidate(g.Key,g.Title,media,g.Partial,boxes));
        }
        foreach(var t in _themes)if(!_state.Excluded.Contains(t.Key))
            list.Add(Candidate(t.Key,_state.Themes.GetValueOrDefault(t.Key)?.Name??t.Key,t.Value.Local,true,boxes));
        return list.ToArray();
    }
    public async Task<object> Proposals()
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();var proposals=Build();var boxes=Boxes();
            var referenced=proposals.SelectMany(p=>p.Duplicates.Concat(p.TargetId is Guid id?new[]{id}:Array.Empty<Guid>())).ToHashSet();
            return new{proposals,existing=boxes.Select(b=>new{id=b.Id,name=b.Name,members=Members(b).Length,known=referenced.Contains(b.Id),locked=b.IsLocked}),excluded=_state.Excluded,history=_state.History.OrderByDescending(h=>h.Date).ToArray(),themes=_state.Themes.Select(x=>new{key=x.Key,query=x.Value})};
        }finally{_gate.Release();}
    }
    public async Task Exclude(string key,bool exclude)
    {
        await _gate.WaitAsync();try{EnsureIdle();if(exclude)_state.Excluded.Add(key);else _state.Excluded.Remove(key);_plans.Clear();Save();}finally{_gate.Release();}
    }
    public async Task<MediaChoice[]> Find(string search)
    {
        await _gate.WaitAsync();try
        {
            if(Normalize(search).Length<2)return [];
            return Inventory().Where(x=>Contains(x.Name,search)||Contains(x.OriginalTitle??"",search)).Take(100).Select(Choice).ToArray();
        }finally{_gate.Release();}
    }
    public async Task<ThemeResult> Theme(ThemeQuery q,string? key,CancellationToken ct)
    {
        await _gate.WaitAsync(ct);try
        {
            EnsureIdle();var name=ValidName(q.Name);var terms=Terms(q.Terms);var excludes=Terms(q.Exclude);
            if(terms.Length==0)throw new InvalidOperationException("Saisissez au moins un critère.");
            if(q.Field is not ("all" or "person" or "tag" or "genre" or "studio" or "text"))throw new InvalidOperationException("Critère invalide.");
            if(key!=null&&(!_state.Themes.ContainsKey(key)||!key.StartsWith("theme:")))throw new InvalidOperationException("Thème inconnu.");
            key??="theme:"+Guid.NewGuid().ToString("N");var inventory=Inventory();
            var hits=new List<MediaChoice>();
            var peopleById=new Dictionary<Guid,string>();
            if(q.Field is "all" or "person")
                foreach(var chunk in inventory.Select(x=>x.Id).Chunk(250))
                {
                    ct.ThrowIfCancellationRequested();
                    foreach(var pair in _library.GetPeopleByItems(chunk))
                        peopleById[pair.Key]=string.Join(" ",pair.Value.Select(p=>p.Name));
                }
            foreach(var x in inventory)
            {
                ct.ThrowIfCancellationRequested();
                var text=string.Join(' ',new[]{x.Name,x.OriginalTitle??"",x.Overview??""});
                var tags=string.Join(' ',x.Tags??[]);var genres=string.Join(' ',x.Genres??[]);var studios=string.Join(' ',x.Studios??[]);
                var people=peopleById.GetValueOrDefault(x.Id,"");
                var fields=q.Field switch{"person"=>new[]{("Personne",people,100)},"tag"=>new[]{("Tag",tags,90)},"genre"=>new[]{("Genre",genres,85)},"studio"=>new[]{("Studio",studios,85)},"text"=>new[]{("Titre / synopsis",text,60)},_=>new[]{("Personne",people,100),("Tag",tags,90),("Genre",genres,85),("Studio",studios,85),("Titre / synopsis",text,60)}};
                if(excludes.Any(e=>fields.Any(f=>Contains(f.Item2,e))))continue;
                var matched=terms.Select(t=>fields.Where(f=>Contains(f.Item2,t)).OrderByDescending(f=>f.Item3).FirstOrDefault()).ToArray();
                var count=matched.Count(m=>m.Item3>0);
                if(count==0||q.MatchAll&&count!=terms.Length)continue;
                hits.Add(Choice(x) with {Score=matched.Sum(m=>m.Item3)/terms.Length,Reason=string.Join(", ",matched.Where(m=>m.Item3>0).Select(m=>m.Item1).Distinct())});
            }
            var missing=Array.Empty<Entry>();var note="Recherche locale par métadonnées. Résultats à vérifier.";
            if(q.Remote)
            {
                try
                {
                    var remote=await _analyzer.ThemeRemote(q,ct);
                    var held=inventory.Where(x=>x is Movie or Series).Select(x=>(x is Series?"tv:":"movie:")+Provider(x,"Tmdb")).ToHashSet();
                    missing=remote.Where(e=>!held.Contains(e.Key)).ToArray();
                    note+=" TMDb : recherche limitée aux premiers résultats, non exhaustive ; vérifier les identifiants locaux manquants.";
                }
                catch(Exception e) when(e is not OperationCanceledException){note+=" Recherche TMDb indisponible.";}
            }
            var result=new ThemeResult(key,hits.OrderByDescending(x=>x.Score).ThenBy(x=>x.Name).ToArray(),missing,note);
            _state.Themes[key]=q with{Name=name};_themes[key]=result;_plans.Clear();Save();return result;
        }finally{_gate.Release();}
    }
    public async Task<CollectionPlan> Preview(ReviewRequest request)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();var p=Build().SingleOrDefault(x=>x.Key==request.Key)??throw new InvalidOperationException("Relancez la simulation.");
            if(p.Action=="protected")throw new InvalidOperationException("Collection protégée.");
            var name=p.TargetId.HasValue?p.Name:ValidName(request.Name);
            var inventory=Inventory().ToDictionary(x=>x.Id);var before=p.Before.Select(x=>x.Id).ToHashSet();
            var removed=(request.Removed??[]).ToHashSet();
            if(!removed.IsSubsetOf(before)||removed.Count>0&&(!request.ConfirmRemoval||(p.Partial&&!p.Key.StartsWith("theme:"))))throw new InvalidOperationException("Retrait non autorisé (référence partielle ou absence de confirmation).");
            var ids=before.Except(removed).Concat((request.Selected??[]).Where(id=>!removed.Contains(id))).Distinct().ToArray();
            if(ids.Length<2||ids.Any(id=>!before.Contains(id)&&!inventory.ContainsKey(id)))throw new InvalidOperationException("Deux médias locaux valides minimum.");
            // Existing collection name is preserved; do not overwrite user metadata.
            if(!p.TargetId.HasValue&&Boxes().Any(b=>Normalize(b.Name)==Normalize(name)))throw new InvalidOperationException("Une collection porte déjà ce nom.");
            var after=ids.Select(id=>inventory.TryGetValue(id,out var item)?Choice(item):p.Before.First(b=>b.Id==id)).ToArray();
            foreach(var old in _plans.Where(x=>x.Value.Expires<DateTimeOffset.UtcNow).Select(x=>x.Key).ToArray())_plans.Remove(old);
            if(_plans.Count>=100)_plans.Clear();
            var plan=new CollectionPlan(Guid.NewGuid().ToString("N"),p.Key,name,p.TargetId,p.Before,after,DateTimeOffset.UtcNow.AddMinutes(20));
            _plans[plan.Token]=plan;return plan;
        }finally{_gate.Release();}
    }
    private BoxSet Current(Guid id)=>_library.GetItemById(id) as BoxSet??throw new InvalidOperationException("Collection introuvable.");
    private static bool Equal(IEnumerable<Guid> a,IEnumerable<Guid> b)=>a.ToHashSet().SetEquals(b);
    private void ReplaceHistory(HistoryRecord h){var i=_state.History.FindIndex(x=>x.Id==h.Id);if(i<0)_state.History.Add(h);else _state.History[i]=h;Save();}
    public async Task<HistoryRecord> Apply(ApplyRequest r)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();if(!r.Confirm||!_plans.Remove(r.Token,out var p)||p.Expires<DateTimeOffset.UtcNow||_state.Excluded.Contains(p.Key))throw new InvalidOperationException("Simulation expirée ou non confirmée.");
            var before=p.Before.Select(x=>x.Id).ToArray();var after=p.After.Select(x=>x.Id).ToArray();
            var inventory=Inventory().Select(x=>x.Id).ToHashSet();
            if(after.Except(before).Any(id=>!inventory.Contains(id)))throw new InvalidOperationException("Un média a changé depuis la simulation.");
            if(p.TargetId is Guid existing)
            {
                var b=Current(existing);
                if(b.IsLocked||!(IsManaged(p.Key,b)||Official(p.Key,b))||b.Name!=p.Name||!Equal(Members(b).Select(x=>x.Id),before))throw new InvalidOperationException("La collection a changé. Relancez la simulation.");
            }
            else if(Boxes().Any(b=>Normalize(b.Name)==Normalize(p.Name)||Official(p.Key,b)||IsManaged(p.Key,b)))throw new InvalidOperationException("Une collection porte déjà ce nom.");
            var record=new HistoryRecord(Guid.NewGuid().ToString("N"),p.Key,p.Name,p.TargetId,before,after,DateTimeOffset.UtcNow,"pending",!p.TargetId.HasValue);
            ReplaceHistory(record);
            try
            {
                if(p.TargetId is Guid target)
                {
                    var add=after.Except(before).ToArray();var remove=before.Except(after).ToArray();
                    if(add.Length>0)await _collections.AddToCollectionAsync(target,add);
                    if(remove.Length>0)await _collections.RemoveFromCollectionAsync(target,remove);
                }
                else
                {
                    var opts=new CollectionCreationOptions{Name=p.Name,ItemIdList=after.Select(x=>x.ToString("N")).ToList()};
                    if(p.Key.StartsWith("collection:"))opts.ProviderIds=new Dictionary<string,string>{{"Tmdb",p.Key[11..]}};
                    var created=await _collections.CreateCollectionAsync(opts);
                    record=record with{TargetId=created.Id};_state.Managed[p.Key]=created.Id;
                }
                record=record with{Status="applied"};ReplaceHistory(record);return record;
            }
            catch{ReplaceHistory(record with{Status="failed-review"});throw new InvalidOperationException("Application interrompue : vérifiez la collection et l’historique avant de réessayer.");}
        }finally{_gate.Release();}
    }
    public async Task Undo(string id,bool confirm)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();if(!confirm)throw new InvalidOperationException("Confirmation requise.");
            var h=_state.History.SingleOrDefault(x=>x.Id==id&&x.Status=="applied")??throw new InvalidOperationException("Historique introuvable.");
            var b=Current(h.TargetId??Guid.Empty);
            if(b.IsLocked||b.Name!=h.Name||!(IsManaged(h.Key,b)||Official(h.Key,b))||!Equal(Members(b).Select(x=>x.Id),h.After))throw new InvalidOperationException("La collection a changé. Annulation refusée.");
            if(h.Before.Any(id=>_library.GetItemById(id)==null))throw new InvalidOperationException("Un média précédent a été supprimé.");
            ReplaceHistory(h with{Status="undo-pending"});
            try
            {
                if(h.Created)
                {
                    if(!IsManaged(h.Key,b))throw new InvalidOperationException("Collection non gérée.");
                    // Only delete the collection entity, never media or source files.
                    _library.DeleteItem(b,new DeleteOptions{DeleteFileLocation=false,DeleteFromExternalProvider=false});
                    _state.Managed.Remove(h.Key);
                }
                else
                {
                    var add=h.Before.Except(h.After).ToArray();var remove=h.After.Except(h.Before).ToArray();
                    if(add.Length>0)await _collections.AddToCollectionAsync(b.Id,add);
                    if(remove.Length>0)await _collections.RemoveFromCollectionAsync(b.Id,remove);
                }
                ReplaceHistory(h with{Status="undone"});
            }
            catch{ReplaceHistory(h with{Status="undo-failed-review"});throw new InvalidOperationException("Annulation interrompue : vérifiez la collection.");}
        }finally{_gate.Release();}
    }
}
