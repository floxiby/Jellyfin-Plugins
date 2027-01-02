using MediaBrowser.Controller.Entities.Movies;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed record ProposalSummary(string Key,string Name,string Action,string Category,int Additions,int Existing,int Extras,int Duplicates,bool Partial,string Source,string? Poster,int Owned,int? ReferenceTotal,Guid? TargetId,Guid? ArtworkId);

public sealed partial class CollectionManagement
{
    private ProposalSummary[]? _summaryCache;
    private DateTimeOffset _summaryTime;
    private DateTimeOffset? _summaryAnalysis;
    private string? _summaryConfig;
    private long _summaryLocalRevision;
    private static ProposalSummary Summarize(CollectionCandidate p)
    {
        var before=p.Before.Select(m=>m.Id).ToHashSet();var wanted=p.Suggested.Select(m=>m.Id).ToHashSet();
        var adds=wanted.Except(before).Count();var extras=p.Partial?0:before.Except(wanted).Count();
        var category=p.Action=="choose"||p.Duplicates.Length>0||extras>0?"review":p.Action=="create"?"create":p.Action=="update"&&adds>0?"complete":"other";
        return new(p.Key,p.Name,p.Action,category,adds,before.Count,extras,p.Duplicates.Length,p.Partial,p.Source,p.Poster,p.Owned,p.ReferenceTotal,p.TargetId,p.TargetId??p.Suggested.FirstOrDefault()?.Id);
    }
    public async Task<object> Overview(string category,string? search,int offset,int limit,bool refresh)
    {
        await _gate.WaitAsync();try
        {
            EnsureIdle();
            if(category is not ("action" or "create" or "complete" or "review" or "other" or "all"))throw new InvalidOperationException("Filtre inconnu.");
            var date=_analyzer.Result()?.Date;var settings=_analyzer.Config();
            var localRevision=_analyzer.RefreshLocalSagas(refresh);
            var signature=System.Text.Json.JsonSerializer.Serialize(new{settings.Ignored,settings.Universes,settings.ExcludedLibraries,settings.MinimumSagaMovies,settings.StripCollectionKeywords},Analyzer.Json);
            if(refresh||_summaryCache==null||DateTimeOffset.UtcNow-_summaryTime>TimeSpan.FromSeconds(45)||_summaryAnalysis!=date||_summaryConfig!=signature||_summaryLocalRevision!=localRevision)
            {
                _summaryCache=Build(summary:true).Select(Summarize).OrderBy(p=>p.Name).ToArray();
                _summaryTime=DateTimeOffset.UtcNow;_summaryAnalysis=date;_summaryConfig=signature;_summaryLocalRevision=localRevision;
            }
            var all=_summaryCache; var term=Normalize(search);
            var filtered=all.Where(p=>(category=="all"||category=="action"&&p.Category!="other"||p.Category==category)&&(term.Length==0||Normalize(p.Name).Contains(term))).ToArray();
            return new{items=filtered.Skip(Math.Max(0,offset)).Take(Math.Clamp(limit,1,100)),total=filtered.Length,counts=new{create=all.Count(p=>p.Category=="create"),complete=all.Count(p=>p.Category=="complete"),review=all.Count(p=>p.Category=="review"),other=all.Count(p=>p.Category=="other")},date=_summaryTime};
        }finally{_gate.Release();}
    }
    public async Task<object> ExistingPage(string? search,int offset,int limit,bool anomalies,string mediaType="all")
    {
        await _gate.WaitAsync();try
        {
            var boxes=Boxes();var term=Normalize(search);
            var names=boxes.GroupBy(b=>Normalize(b.Name)).ToDictionary(g=>g.Key,g=>g.Count());
            var ids=boxes.Where(b=>!string.IsNullOrWhiteSpace(Provider(b,"Tmdb"))).GroupBy(b=>Provider(b,"Tmdb")!).ToDictionary(g=>g.Key,g=>g.Count());
            bool Duplicate(BoxSet b)=>names[Normalize(b.Name)]>1||(!string.IsNullOrWhiteSpace(Provider(b,"Tmdb"))&&ids[Provider(b,"Tmdb")!]>1);
            var counts=new Dictionary<Guid,MediaChoice[]>();
            MediaChoice[] Get(BoxSet b){if(!counts.TryGetValue(b.Id,out var n))counts[b.Id]=n=Members(b);return n;}
            int Count(BoxSet b)=>Get(b).Length;
            string Type(BoxSet b){var types=Get(b).Select(m=>m.Type).Distinct().ToArray();return types.Length>1?"mixed":types.FirstOrDefault() switch{"Movie"=>"movie","Series"=>"series",_=>"other"};}
            var filtered=boxes.Where(b=>term.Length==0||Normalize(b.Name).Contains(term)).Where(b=>mediaType=="all"||Type(b)==mediaType).Where(b=>!anomalies||Duplicate(b)||Count(b)<2).OrderBy(b=>b.Name).ToArray();
            var items=filtered.Skip(Math.Max(0,offset)).Take(Math.Clamp(limit,1,100)).Select(b=>new{id=b.Id,name=b.Name,members=Count(b),mediaType=Type(b),duplicate=Duplicate(b)}).ToArray();
            return new{items,total=filtered.Length};
        }finally{_gate.Release();}
    }
}

