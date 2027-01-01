using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed partial class CollectionManagement
{
    private sealed record ThemeItem(BaseItem Item,string Text,string Tags,string Genres,string Studios,string People,string Directors,string Actors,string[] DirectorNames);
    private static bool NeedPeople(ThemeQuery q)=>q.Field is "all" or "person" or "director" or "actor";
    private static bool Scope(BaseItem b,string type)=>type switch
    {
        "movie"=>b is Movie,"tv"=>b is Series,"audiovisual"=>b is Movie or Series,
        "book"=>b is Book||b.GetType().Name=="AudioBook","other"=>b is not Movie and not Series and not Book&&b.GetType().Name!="AudioBook",_=>true
    };
    private static bool NormalContains(string text,string term)=>(" "+text+" ").Contains(" "+term+" ",StringComparison.Ordinal);
    private ThemeItem[] ThemeIndex(BaseItem[] inventory,bool people,CancellationToken ct)
    {
        var persons=new Dictionary<Guid,(string all,string directors,string actors,string[] directorNames)>();
        if(people)
            foreach(var chunk in inventory.Select(x=>x.Id).Chunk(250))
            {
                ct.ThrowIfCancellationRequested();
                foreach(var pair in _library.GetPeopleByItems(chunk))
                {
                    var all=pair.Value.Select(p=>p.Name).ToArray();
                    var directors=pair.Value.Where(p=>string.Equals(Convert.ToString(p.Type),"Director",StringComparison.OrdinalIgnoreCase)).Select(p=>p.Name).Distinct().ToArray();
                    var actors=pair.Value.Where(p=>string.Equals(Convert.ToString(p.Type),"Actor",StringComparison.OrdinalIgnoreCase)).Select(p=>p.Name).Distinct().ToArray();
                    persons[pair.Key]=(Normalize(string.Join(' ',all)),Normalize(string.Join(' ',directors)),Normalize(string.Join(' ',actors)),directors);
                }
            }
        var result=new List<ThemeItem>(inventory.Length);
        foreach(var b in inventory)
        {
            ct.ThrowIfCancellationRequested();var p=persons.GetValueOrDefault(b.Id,("","","",Array.Empty<string>()));
            result.Add(new(b,Normalize(string.Join(' ',new[]{b.Name,b.OriginalTitle??"",b.Overview??""})),Normalize(string.Join(' ',b.Tags??[])),Normalize(string.Join(' ',b.Genres??[])),Normalize(string.Join(' ',b.Studios??[])),p.all,p.directors,p.actors,p.directorNames));
        }
        return result.ToArray();
    }
    private static ThemeQuery ValidateTheme(ThemeQuery q)
    {
        var name=ValidName(q.Name);var terms=Terms(q.Terms);
        if(terms.Length==0)throw new InvalidOperationException("Saisissez au moins un critère.");
        if(q.Field is not ("all" or "person" or "director" or "actor" or "tag" or "genre" or "studio" or "text"))throw new InvalidOperationException("Critère invalide.");
        if(q.MediaType is not ("all" or "audiovisual" or "movie" or "tv" or "book" or "other"))throw new InvalidOperationException("Type de média invalide.");
        return q with{Name=name,Terms=string.Join("; ",terms),Exclude=string.Join("; ",Terms(q.Exclude))};
    }
    private static MediaChoice[] MatchTheme(ThemeQuery q,ThemeItem[] index,CancellationToken ct)
    {
        var terms=Terms(q.Terms).Select(Normalize).Distinct().ToArray();
        var excludes=Terms(q.Exclude).Select(Normalize).Distinct().ToArray();
        var hits=new List<MediaChoice>();
        foreach(var row in index)
        {
            ct.ThrowIfCancellationRequested();
            if(!Scope(row.Item,q.MediaType))continue;
            var fields=q.Field switch
            {
                "director"=>new[]{("Réalisation",row.Directors,100)},"actor"=>new[]{("Distribution",row.Actors,100)},
                "person"=>new[]{("Personne",row.People,100)},"tag"=>new[]{("Tag",row.Tags,95)},
                "genre"=>new[]{("Genre",row.Genres,90)},"studio"=>new[]{("Studio",row.Studios,90)},
                "text"=>new[]{("Titre / synopsis",row.Text,65)},
                _=>new[]{("Personne",row.People,100),("Tag",row.Tags,95),("Genre",row.Genres,90),("Studio",row.Studios,90),("Titre / synopsis",row.Text,65)}
            };
            // Exclusions are global, even when the positive match uses a specific field.
            if(excludes.Any(e=>new[]{row.Text,row.Tags,row.Genres,row.Studios,row.People}.Any(f=>NormalContains(f,e))))continue;
            var matched=terms.Select(t=>(term:t,field:fields.Where(f=>NormalContains(f.Item2,t)).OrderByDescending(f=>f.Item3).FirstOrDefault())).Where(m=>m.field.Item3>0).ToArray();
            if(matched.Length==0||q.MatchAll&&matched.Length!=terms.Length)continue;
            var score=q.MatchAll?matched.Sum(m=>m.field.Item3)/terms.Length:Math.Min(100,matched.Max(m=>m.field.Item3)+5*(matched.Length-1));
            hits.Add(Choice(row.Item) with{Score=score,Reason=string.Join(" · ",matched.Select(m=>m.term+" ("+m.field.Item1+")"))});
        }
        return hits.OrderByDescending(x=>x.Score).ThenBy(x=>x.Name).ToArray();
    }
    private static HashSet<string> HeldKeys(BaseItem[] inventory)=>inventory.Where(x=>x is Movie or Series).Select(x=>(x is Series?"tv:":"movie:")+Provider(x,"Tmdb")).ToHashSet();
    private ThemeResult EvaluateTheme(string key,ThemeQuery q,ThemeItem[] index,ThemeResult? previous,bool sameCriteria,bool remoteFresh,Entry[] remote,CancellationToken ct)
    {
        var local=MatchTheme(q,index,ct);var current=local.Select(m=>m.Id).ToHashSet();var old=previous?.Local.Select(m=>m.Id).ToHashSet()??new HashSet<Guid>();
        var newIds=sameCriteria&&previous!=null?(previous.NewIds??[]).Concat(current.Except(old)).Where(current.Contains).Distinct().ToArray():[];
        if(_state.Managed.TryGetValue(key,out var target)&&_library.GetItemById(target) is BoxSet box)newIds=newIds.Except(Members(box).Select(m=>m.Id)).ToArray();
        var held=HeldKeys(index.Select(r=>r.Item).ToArray());
        var missing=remote.Where(e=>!held.Contains(e.Key)).ToArray();
        var note="Correspondances locales par métadonnées ; score indicatif, pas une probabilité.";
        if(q.Remote&&(q.MediaType is "book" or "other"||q.Field is "genre" or "studio"))note+=" Recherche distante indisponible pour ce champ ou type de média.";
        else if(q.Remote)note+=remoteFresh?" TMDb : résultats limités et non exhaustifs.":" Résultats TMDb conservés ou indisponibles ; relancez la recherche distante pour les actualiser.";
        return new(key,local,missing,note,DateTimeOffset.UtcNow,newIds);
    }
    public async Task<ThemeResult> Theme(ThemeQuery request,string? key,CancellationToken ct)
    {
        await _gate.WaitAsync(ct);try
        {
            EnsureIdle();var q=ValidateTheme(request);
            if(key!=null&&(!_state.Themes.ContainsKey(key)||!key.StartsWith("theme:")))throw new InvalidOperationException("Thème inconnu.");
            key??="theme:"+Guid.NewGuid().ToString("N");var inventory=Inventory(false);
            var index=ThemeIndex(inventory,NeedPeople(q)||Terms(q.Exclude).Length>0,ct);
            var prior=_themes.GetValueOrDefault(key);var same=_state.Themes.GetValueOrDefault(key)==q;
            var remote=Array.Empty<Entry>();var fresh=false;
            if(q.Remote&&q.MediaType is not ("book" or "other")&&q.Field is not ("genre" or "studio"))
            {
                try{remote=await _analyzer.ThemeRemote(q,ct);fresh=true;}
                catch(Exception e) when(e is not OperationCanceledException){if(same&&prior!=null)remote=prior.Missing;}
            }
            var result=EvaluateTheme(key,q,index,prior,same,fresh,remote,ct);
            _state.Themes[key]=q;_themes[key]=result;_plans.Clear();Save();return result;
        }finally{_gate.Release();}
    }
    public async Task<object> ThemeDashboard(bool force,CancellationToken ct)
    {
        await _gate.WaitAsync(ct);try
        {
            var scan=_analyzer.Result()?.Date;
            bool Stale(string key)=>force||!_themes.TryGetValue(key,out var r)||r.Date==null||scan!=null&&scan>r.Date;
            var needs=_state.Themes.Keys.Any(Stale);
            if(needs&&!_analyzer.State().Running&&_state.Themes.Count>0)
            {
                var index=ThemeIndex(Inventory(false),_state.Themes.Values.Any(q=>NeedPeople(q)||Terms(q.Exclude).Length>0),ct);
                var updated=new Dictionary<string,ThemeResult>();
                foreach(var item in _state.Themes.Where(t=>Stale(t.Key)))
                {
                    var prior=_themes.GetValueOrDefault(item.Key);
                    updated[item.Key]=EvaluateTheme(item.Key,item.Value,index,prior,true,false,prior?.Missing??[],ct);
                }
                foreach(var item in updated)_themes[item.Key]=item.Value;
                _state.LastThemeScan=scan;_plans.Clear();Save();
            }
            return new{themes=_state.Themes.Select(t=>{var r=_themes.GetValueOrDefault(t.Key);return new{key=t.Key,query=t.Value,count=r?.Local.Length??0,newCount=r?.NewIds?.Length??0,date=r?.Date};}).ToArray(),running=_analyzer.State().Running};
        }finally{_gate.Release();}
    }
    public async Task<ThemeResult> SavedTheme(string key)
    {
        await _gate.WaitAsync();try
        {
            if(!_state.Themes.ContainsKey(key)||!_themes.TryGetValue(key,out var result))throw new InvalidOperationException("Relancez la recherche de ce thème.");
            return result;
        }finally{_gate.Release();}
    }
    public async Task<ThemeSuggestion[]> DiscoverThemes(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);try
        {
            EnsureIdle();var index=ThemeIndex(Inventory(false).Where(x=>x is Movie or Series).ToArray(),true,ct);
            var counts=new Dictionary<(string field,string normalized),(string name,HashSet<Guid> ids)>();
            void Add(string field,string name,Guid id)
            {
                var normalized=Normalize(name);
                if(normalized.Length<3||name.Length>100||name.Contains(';'))return;
                var key=(field,normalized);if(!counts.TryGetValue(key,out var value))counts[key]=value=(name,new());
                value.ids.Add(id);
            }
            foreach(var row in index)
            {
                ct.ThrowIfCancellationRequested();
                foreach(var genre in row.Item.Genres??[])Add("genre",genre,row.Item.Id);
                foreach(var director in row.DirectorNames)Add("director",director,row.Item.Id);
                foreach(var studio in row.Item.Studios??[])Add("studio",studio,row.Item.Id);
            }
            return counts.Where(x=>x.Value.ids.Count>=3&&!_state.Themes.Values.Any(t=>Normalize(t.Name)==Normalize(x.Value.name)))
                .GroupBy(x=>x.Key.field).SelectMany(g=>g.OrderByDescending(x=>x.Value.ids.Count).ThenBy(x=>x.Value.name).Take(8))
                .Select(x=>new ThemeSuggestion(new(x.Value.name,x.Value.name,x.Key.field,MediaType:"audiovisual"),x.Value.ids.Count,x.Key.field switch{"genre"=>"Genre","director"=>"Réalisateur",_=>"Studio"})).ToArray();
        }finally{_gate.Release();}
    }
}
