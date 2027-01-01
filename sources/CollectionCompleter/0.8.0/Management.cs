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
public sealed record CollectionCandidate(string Key,string Name,string Action,Guid? TargetId,MediaChoice[] Before,MediaChoice[] Suggested,bool Partial,string Note,Guid[] Duplicates)
{
    public MediaChoice[] MergeSources {get;init;}=[];
    public MediaChoice[] Targets {get;init;}=[];
    public string Source {get;init;}="";
    public string? Poster {get;init;}
    public int Owned {get;init;}
    public int? ReferenceTotal {get;init;}
}
public sealed record ThemeQuery(string Name,string Terms,string Field="all",bool MatchAll=false,string Exclude="",bool Remote=false,string MediaType="all");
public sealed record ThemeResult(string Key,MediaChoice[] Local,Entry[] Missing,string Note,DateTimeOffset? Date=null,Guid[]? NewIds=null);
public sealed record ThemeSuggestion(ThemeQuery Query,int Count,string Reason);
public sealed record ReviewRequest(string Key,string Name,Guid[] Selected,Guid[] Removed,bool ConfirmRemoval=false,Guid? TargetId=null);
public sealed record CollectionPlan(string Token,string Key,string Name,Guid? TargetId,MediaChoice[] Before,MediaChoice[] After,DateTimeOffset Expires,string? UniverseRevision=null);
public sealed record ApplyRequest(string Token,bool Confirm);
public sealed record MergeRequest(string Key,Guid SourceId);
public sealed record HistoryRecord(string Id,string Key,string Name,Guid? TargetId,Guid[] Before,Guid[] After,DateTimeOffset Date,string Status,bool Created,bool AssociationChanged=false);
public sealed class ManagementState
{
    public Dictionary<string,Guid> Managed {get;set;}=new();
    public Dictionary<string,ThemeQuery> Themes {get;set;}=new();
    public HashSet<string> Excluded {get;set;}=[];
    public List<HistoryRecord> History {get;set;}=[];
    public Dictionary<string,ThemeResult> ThemeResults {get;set;}=new();
    public DateTimeOffset? LastThemeScan {get;set;}
}

public sealed partial class CollectionManagement
{
    private readonly Analyzer _analyzer;
    private readonly ILibraryManager _library;
    private readonly ICollectionManager _collections;
    private readonly string _file;
    private readonly SemaphoreSlim _gate=new(1,1);
    private readonly Dictionary<string,CollectionPlan> _plans=new();
    private readonly Dictionary<string,(Guid Source,Guid[] Members)> _mergeSources=new();
    private Dictionary<string,ThemeResult> _themes=>_state.ThemeResults;
    private ManagementState _state;
    public CollectionManagement(string path,Analyzer analyzer,ILibraryManager library,ICollectionManager collections)
    {
        _analyzer=analyzer;_library=library;_collections=collections;
        _file=Path.Combine(path,"management.json");
        _state=File.Exists(_file)?JsonSerializer.Deserialize<ManagementState>(File.ReadAllText(_file),Analyzer.Json)??new():new();
        _state.ThemeResults??=new();
        _state.Themes??=new();
        _state.Managed??=new();
        _state.Excluded??=[];
        _state.History??=[];
    }
    private void Save()
    {
        _summaryCache=null;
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
    private BaseItem[] Inventory(bool includeEpisodes=true)
    {
        var config=_analyzer.Config();var items=new List<BaseItem>();
        BaseItemKind[] types=includeEpisodes?[BaseItemKind.Movie,BaseItemKind.Series,BaseItemKind.Book,BaseItemKind.AudioBook,BaseItemKind.MusicVideo,BaseItemKind.MusicAlbum,BaseItemKind.Audio,BaseItemKind.Episode]:[BaseItemKind.Movie,BaseItemKind.Series,BaseItemKind.Book,BaseItemKind.AudioBook,BaseItemKind.MusicVideo,BaseItemKind.MusicAlbum,BaseItemKind.Audio];
        foreach(var f in _library.GetVirtualFolders())
            if(!config.ExcludedLibraries.Contains(f.ItemId)&&Guid.TryParse(f.ItemId,out var id))
                items.AddRange(_library.GetItemList(new InternalItemsQuery{ParentId=id,Recursive=true,IsVirtualItem=false,IncludeItemTypes=types}));
        return items.DistinctBy(x=>x.Id).ToArray();
    }
    private static BaseItem? ParentWork(BaseItem? x)=>x is Episode e?e.Series:x;
    private bool IsManaged(string key,BoxSet box)=>_state.Managed.TryGetValue(key,out var id)&&id==box.Id;
    private bool Official(string key,BoxSet box)=>key.StartsWith("collection:")&&Provider(box,"Tmdb")==key[11..];
    private Dictionary<Guid,MediaChoice[]> _boxMembers=new();
    private Dictionary<Guid,string> _boxNames=new();
    private Dictionary<string,BoxSet[]> _boxesByName=new();
    private Dictionary<string,BoxSet[]> _boxesByTmdb=new();
    private Dictionary<Guid,BoxSet[]> _boxesByMember=new();
    private Dictionary<Guid,BoxSet> _boxesById=new();
    private void IndexBoxes(BoxSet[] boxes)
    {
        _boxMembers=boxes.ToDictionary(b=>b.Id,Members);
        _boxNames=boxes.ToDictionary(b=>b.Id,b=>Normalize(b.Name));
        _boxesByName=boxes.GroupBy(b=>_boxNames[b.Id]).ToDictionary(g=>g.Key,g=>g.ToArray());
        _boxesByTmdb=boxes.Where(b=>!string.IsNullOrWhiteSpace(Provider(b,"Tmdb"))).GroupBy(b=>Provider(b,"Tmdb")!).ToDictionary(g=>g.Key,g=>g.ToArray());
        _boxesById=boxes.ToDictionary(b=>b.Id);
        _boxesByMember=boxes.SelectMany(b=>_boxMembers[b.Id].Select(m=>(Id:m.Id,Box:b))).GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Box).DistinctBy(b=>b.Id).ToArray());
    }
    private Dictionary<Guid,string> _filmKeys=new();
    private CollectionCandidate Candidate(string key,string name,MediaChoice[] suggested,bool partial,BoxSet[] boxes,Guid? selectedTarget=null)
    {
        var wanted=suggested.Select(x=>x.Id).ToHashSet();
        var officialSaga=key.StartsWith("collection:");
        string? FilmKey(Guid id)=>_filmKeys.GetValueOrDefault(id);
        var wantedWorks=officialSaga?wanted.Select(FilmKey).OfType<string>().ToHashSet():new HashSet<string>();
        bool IsWanted(Guid id)=>wanted.Contains(id)||officialSaga&&FilmKey(id) is string work&&wantedWorks.Contains(work);
        var byId=new List<BoxSet>();
        if(_state.Managed.TryGetValue(key,out var managed)&&_boxesById.TryGetValue(managed,out var mb))byId.Add(mb);
        if(key.StartsWith("collection:")&&_boxesByTmdb.TryGetValue(key[11..],out var official))byId.AddRange(official);
        var known=byId.DistinctBy(b=>b.Id).ToArray();
        var normalized=Normalize(name);
        var universe=key.StartsWith("universe:")||key.StartsWith("theme:");
        var sameName=_boxesByName.GetValueOrDefault(normalized)??[];
        var bySimilarity=sameName.Concat(wanted.Count<2?Array.Empty<BoxSet>():wanted.Concat(officialSaga?_filmKeys.Where(x=>wantedWorks.Contains(x.Value)).Select(x=>x.Key):Array.Empty<Guid>()).SelectMany(id=>_boxesByMember.GetValueOrDefault(id)??[]).DistinctBy(b=>b.Id).Where(b=>_boxMembers[b.Id].Length>=2&&(!universe||_boxMembers[b.Id].Length==wanted.Count)&&_boxMembers[b.Id].All(x=>IsWanted(x.Id)))).DistinctBy(b=>b.Id).ToArray();
        var matches=known.Concat(bySimilarity).DistinctBy(b=>b.Id).ToArray();
        // An uncertain match is never silently selected. Require the exact target in the review.
        BoxSet? target=null;
        if(selectedTarget is Guid selected)
            target=matches.FirstOrDefault(b=>b.Id==selected)??throw new InvalidOperationException("Collection cible introuvable dans les correspondances.");
        else target=known.OrderByDescending(b=>IsManaged(key,b)).ThenBy(b=>b.Id).FirstOrDefault();
        var duplicates=matches.Where(b=>b.Id!=target?.Id).Select(b=>b.Id).ToArray();
        if(target==null&&matches.Length>0)return new(key,name,"choose",null,[],suggested,partial,"Choisissez la collection existante à modifier, ou créez une collection distincte avec un autre nom.",duplicates){Targets=matches.Select(Choice).ToArray()};
        if(target==null)return new(key,name,suggested.Length>=2?"create":"insufficient",null,[],suggested,partial,"",duplicates);
        var before=_boxMembers[target.Id];
        if(officialSaga){var equivalents=before.Where(m=>FilmKey(m.Id)!=null).GroupBy(m=>FilmKey(m.Id)!).ToDictionary(g=>g.Key,g=>g.First());
            suggested=suggested.Select(m=>FilmKey(m.Id) is string work&&equivalents.TryGetValue(work,out var held)?held:m).DistinctBy(m=>m.Id).ToArray();wanted=suggested.Select(m=>m.Id).ToHashSet();}
        var action=before.Select(x=>x.Id).ToHashSet().SetEquals(wanted)?"same":"update";
        return new(key,target.Name,action,target.Id,before,suggested,partial,"La collection existante sera modifiée uniquement après confirmation.",duplicates){Targets=matches.Select(Choice).ToArray(),MergeSources=matches.Where(b=>b.Id!=target.Id&&Official(key,b)&&Official(key,target)).Select(Choice).ToArray()};
    }
    private CollectionCandidate[] Build(string? key=null,Guid? selectedTarget=null,bool summary=false)
    {
        if(key?.StartsWith("existing:")==true)
        {
            if(!Guid.TryParse(key[9..],out var id)||selectedTarget.HasValue&&selectedTarget!=id)throw new InvalidOperationException("Collection cible invalide.");
            var b=Current(id);var members=Members(b);
            return [new(key,b.Name,"update",id,members,members,true,"Modification manuelle de la composition. Les métadonnées et fichiers restent intacts.",[])];
        }
        var settings=_analyzer.Config();var boxes=Boxes();IndexBoxes(boxes);var list=new List<CollectionCandidate>();
        _analyzer.RefreshLocalSagas();_filmKeys=_analyzer.LocalFilmKeys();
        var local=new Dictionary<Guid,MediaChoice?>();
        MediaChoice? Resolve(Guid id)
        {
            if(local.TryGetValue(id,out var cached))return cached;
            var work=ParentWork(_library.GetItemById(id));
            return local[id]=work==null||work is BoxSet?null:Choice(work);
        }
        foreach(var g in _analyzer.LocalSagaGroups(settings,boxes).Concat(key==null||key.StartsWith("universe:")?_analyzer.UniverseGroups():Array.Empty<Group>()))
        {
            if((key!=null&&g.Key!=key)||g.Type=="Série"||settings.Ignored.Contains(g.Key)||_state.Excluded.Contains(g.Key))continue;
            var media=g.Entries.Where(e=>!settings.Ignored.Contains(e.Key)&&!(e.Key.StartsWith("tv:")&&settings.Ignored.Contains(string.Join(':',e.Key.Split(':').Take(2))))&&Guid.TryParse(e.LocalId,out _))
                .GroupBy(e=>e.Key.StartsWith("tv:")?string.Join(':',e.Key.Split(':').Take(2)):e.LocalId!)
                .Select(workGroup=>workGroup.Select(e=>summary?new MediaChoice(Guid.Parse(e.LocalId!),e.Title,e.Type):Resolve(Guid.Parse(e.LocalId!))).FirstOrDefault(x=>x!=null))
                .OfType<MediaChoice>().DistinctBy(x=>x.Id).ToArray();
            list.Add(Candidate(g.Key,g.Title,media,g.Partial,boxes,selectedTarget) with{Source=g.Type=="Saga"?(g.Partial?"Saga TMDb · métadonnées locales":"Saga officielle TMDb"):"Univers validé",Poster=g.Poster??g.Entries.FirstOrDefault(e=>e.Poster!=null)?.Poster,Owned=media.Length,ReferenceTotal=g.Partial?null:g.Entries.Count(e=>!settings.Ignored.Contains(e.Key)&&e.Status=="Sorti")});
        }
        foreach(var t in _themes)if((key==null||key==t.Key)&&!_state.Excluded.Contains(t.Key))
            list.Add(Candidate(t.Key,_state.Themes.GetValueOrDefault(t.Key)?.Name??t.Key,summary?t.Value.Local:t.Value.Local.Where(m=>_library.GetItemById(m.Id)!=null).ToArray(),true,boxes,selectedTarget) with{Source="Thème enregistré",Owned=t.Value.Local.Length});
        return list.ToArray();
    }
    public async Task<object> Proposals(string view="proposals",string? key=null,Guid? targetId=null)
    {
        await _gate.WaitAsync();try
        {
            if(view is not ("proposals" or "existing" or "history" or "theme"))throw new InvalidOperationException("Vue inconnue.");
            if(view=="proposals")EnsureIdle();
            if(targetId.HasValue&&string.IsNullOrEmpty(key))throw new InvalidOperationException("Proposition cible requise.");
            var proposals=view=="proposals"?Build(key,targetId):Array.Empty<CollectionCandidate>();
            var boxes=view=="existing"?Boxes():Array.Empty<BoxSet>();
            var providerGroups=boxes.Where(b=>!string.IsNullOrWhiteSpace(Provider(b,"Tmdb"))).GroupBy(b=>Provider(b,"Tmdb")).ToDictionary(g=>g.Key!,g=>g.Count());
            var nameGroups=boxes.GroupBy(b=>Normalize(b.Name)).ToDictionary(g=>g.Key,g=>g.Count());
            var existing=boxes.Select(b=>new{id=b.Id,name=b.Name,members=Members(b).Length,known=_state.Managed.ContainsValue(b.Id)||!string.IsNullOrWhiteSpace(Provider(b,"Tmdb")),locked=b.IsLocked,duplicate=nameGroups[Normalize(b.Name)]>1||(!string.IsNullOrWhiteSpace(Provider(b,"Tmdb"))&&providerGroups[Provider(b,"Tmdb")!]>1)}).ToArray();
            return new{proposals,existing,excluded=_state.Excluded,history=view=="history"?_state.History.OrderByDescending(h=>h.Date).ToArray():Array.Empty<HistoryRecord>(),themes=_state.Themes.Select(x=>new{key=x.Key,query=x.Value})};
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
    public async Task<CollectionPlan> Preview(ReviewRequest request)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();var p=Build(request.Key,request.TargetId).SingleOrDefault(x=>x.Key==request.Key)??throw new InvalidOperationException("Relancez la simulation.");
            if(p.Action=="choose"&&request.TargetId.HasValue)throw new InvalidOperationException("Sélectionnez une collection cible valide.");
            var name=p.TargetId.HasValue?p.Name:ValidName(request.Name);
            var inventory=Inventory().ToDictionary(x=>x.Id);var before=p.Before.Select(x=>x.Id).ToHashSet();
            var removed=(request.Removed??[]).ToHashSet();
            if(!removed.IsSubsetOf(before)||removed.Count>0&&!request.ConfirmRemoval)throw new InvalidOperationException("Retrait non autorisé sans confirmation explicite.");
            var ids=before.Except(removed).Concat((request.Selected??[]).Where(id=>!removed.Contains(id))).Distinct().ToArray();
            if((!p.TargetId.HasValue&&ids.Length<2)||ids.Any(id=>!before.Contains(id)&&!inventory.ContainsKey(id)))throw new InvalidOperationException("Médias locaux valides requis ; deux minimum pour une création.");
            // Existing collection name is preserved; do not overwrite user metadata.
            if(!p.TargetId.HasValue&&Boxes().Any(b=>Normalize(b.Name)==Normalize(name)))throw new InvalidOperationException("Une collection porte déjà ce nom.");
            var after=ids.Select(id=>inventory.TryGetValue(id,out var item)?Choice(item):p.Before.First(b=>b.Id==id)).ToArray();
            foreach(var old in _plans.Where(x=>x.Value.Expires<DateTimeOffset.UtcNow).Select(x=>x.Key).ToArray())_plans.Remove(old);
            if(_plans.Count>=100)_plans.Clear();
            var plan=new CollectionPlan(Guid.NewGuid().ToString("N"),p.Key,name,p.TargetId,p.Before,after,DateTimeOffset.UtcNow.AddMinutes(20),_analyzer.UniverseRevision(p.Key));
            _plans[plan.Token]=plan;return plan;
        }finally{_gate.Release();}
    }
    public async Task<CollectionPlan> MergePreview(MergeRequest r)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();
            var p=Build(r.Key).SingleOrDefault()??throw new InvalidOperationException("Proposition introuvable.");
            if(p.TargetId is not Guid target||!p.Duplicates.Contains(r.SourceId)||target==r.SourceId)throw new InvalidOperationException("Doublon non admissible.");
            var b=Current(target);var source=Current(r.SourceId);
            if(!Official(r.Key,b)||!Official(r.Key,source))throw new InvalidOperationException("Le regroupement porte uniquement sur des doublons TMDb certains.");
            var before=Members(b);var other=Members(source);
            var after=before.Concat(other).DistinctBy(x=>x.Id).ToArray();
            if(after.Length<2||after.Length==before.Length)throw new InvalidOperationException("Aucun média supplémentaire à regrouper.");
            var inventory=Inventory().Select(x=>x.Id).ToHashSet();
            if(after.Except(before).Any(x=>!inventory.Contains(x.Id)))throw new InvalidOperationException("Média hors des bibliothèques analysées.");
            var plan=new CollectionPlan(Guid.NewGuid().ToString("N"),p.Key,b.Name,b.Id,before,after,DateTimeOffset.UtcNow.AddMinutes(20));
            foreach(var token in _mergeSources.Keys.Where(k=>!_plans.ContainsKey(k)||_plans[k].Expires<DateTimeOffset.UtcNow).ToArray())_mergeSources.Remove(token);
            _plans[plan.Token]=plan;_mergeSources[plan.Token]=(source.Id,other.Select(x=>x.Id).ToArray());return plan;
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
            if(p.Key.StartsWith("universe:")&&(p.UniverseRevision==null||p.UniverseRevision!=_analyzer.UniverseRevision(p.Key)))throw new InvalidOperationException("Univers modifié, supprimé ou désactivé. Relancez la simulation.");
            var before=p.Before.Select(x=>x.Id).ToArray();var after=p.After.Select(x=>x.Id).ToArray();
            if(_mergeSources.Remove(r.Token,out var merge))
            {
                var source=Current(merge.Source);
                if(!Official(p.Key,source)||!Equal(Members(source).Select(x=>x.Id),merge.Members))throw new InvalidOperationException("La collection source a changé. Relancez la simulation.");
            }
            var inventory=Inventory().Select(x=>x.Id).ToHashSet();
            if(after.Except(before).Any(id=>!inventory.Contains(id)))throw new InvalidOperationException("Un média a changé depuis la simulation.");
            if(p.TargetId is Guid existing)
            {
                var b=Current(existing);
                if(b.Name!=p.Name||!Equal(Members(b).Select(x=>x.Id),before))throw new InvalidOperationException("La collection a changé. Relancez la simulation.");
            }
            else if(Boxes().Any(b=>Normalize(b.Name)==Normalize(p.Name)||Official(p.Key,b)||IsManaged(p.Key,b)))throw new InvalidOperationException("Une collection porte déjà ce nom.");
            var associate=p.TargetId.HasValue&&!p.Key.StartsWith("existing:")&&!_state.Managed.ContainsKey(p.Key);
            var record=new HistoryRecord(Guid.NewGuid().ToString("N"),p.Key,p.Name,p.TargetId,before,after,DateTimeOffset.UtcNow,"pending",!p.TargetId.HasValue,AssociationChanged:associate);
            ReplaceHistory(record);
            try
            {
                if(p.TargetId is Guid target)
                {
                    var add=after.Except(before).ToArray();var remove=before.Except(after).ToArray();
                    if(add.Length>0)await _collections.AddToCollectionAsync(target,add);
                    if(remove.Length>0)await _collections.RemoveFromCollectionAsync(target,remove);
                    if(associate)_state.Managed[p.Key]=target;
                }
                else
                {
                    var opts=new CollectionCreationOptions{Name=p.Name,ItemIdList=after.Select(x=>x.ToString("N")).ToList()};
                    if(p.Key.StartsWith("collection:"))opts.ProviderIds=new Dictionary<string,string>{{"Tmdb",p.Key[11..]}};
                    var created=await _collections.CreateCollectionAsync(opts);
                    record=record with{TargetId=created.Id};_state.Managed[p.Key]=created.Id;
                }
                if(_themes.TryGetValue(p.Key,out var theme))
                    _themes[p.Key]=theme with{NewIds=(theme.NewIds??[]).Except(after).ToArray()};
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
            if(b.Name!=h.Name||!Equal(Members(b).Select(x=>x.Id),h.After))throw new InvalidOperationException("La collection a changé. Annulation refusée.");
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
                if(h.AssociationChanged&&IsManaged(h.Key,b))_state.Managed.Remove(h.Key);
                ReplaceHistory(h with{Status="undone"});
            }
            catch{ReplaceHistory(h with{Status="undo-failed-review"});throw new InvalidOperationException("Annulation interrompue : vérifiez la collection.");}
        }finally{_gate.Release();}
    }
}


