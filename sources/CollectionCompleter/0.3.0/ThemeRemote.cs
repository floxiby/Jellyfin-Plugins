using System.Net.Http.Headers;
using System.Text.Json;

namespace Jellyfin.Plugin.CollectionCompleter;

public sealed partial class Analyzer
{
    // Bounded discovery: do not claim a complete thematic catalogue.
    internal async Task<Entry[]> ThemeRemote(ThemeQuery q,CancellationToken ct)
    {
        var config=Config();if(string.IsNullOrWhiteSpace(config.TmdbToken))throw new InvalidOperationException("Jeton TMDb requis.");
        var terms=CollectionManagement.Terms(q.Terms).Take(4).ToArray();
        var excludes=CollectionManagement.Terms(q.Exclude);
        var hits=new Dictionary<string,(Entry entry,HashSet<string> terms)>();
        async Task<JsonElement> Get(string path)
        {
            await Task.Delay(350,ct);
            using var req=new HttpRequestMessage(HttpMethod.Get,"https://api.themoviedb.org/3/"+path+(path.Contains('?')?"&":"?")+"language=fr-FR");
            req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",config.TmdbToken.Trim());
            using var response=await _http.SendAsync(req,ct);response.EnsureSuccessStatusCode();
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));return doc.RootElement.Clone();
        }
        foreach(var term in terms)
        {
            var escaped=Uri.EscapeDataString(term);
            var filters=new List<string>();
            if(q.Field is "all" or "person")
            {
                var people=await Get("search/person?query="+escaped);
                var peopleIds=A(people,"results").Where(x=>CollectionManagement.Normalize(S(x,"name"))==CollectionManagement.Normalize(term)).Select(x=>N(x,"id")).Where(x=>x.HasValue).Take(3).ToArray();
                if(peopleIds.Length>0)filters.Add("with_people="+string.Join("%7C",peopleIds));
            }
            if(q.Field is "all" or "tag" or "text")
            {
                var keywords=await Get("search/keyword?query="+escaped);
                var ids=A(keywords,"results").Where(x=>CollectionManagement.Contains(S(x,"name")??"",term)||CollectionManagement.Contains(term,S(x,"name")??"")).Select(x=>N(x,"id")).Where(x=>x.HasValue).Take(5).ToArray();
                if(ids.Length>0)filters.Add("with_keywords="+string.Join("%7C",ids));
            }
            if(q.Field is "all" or "text")filters.Add("search");
            foreach(var kind in new[]{"movie","tv"})
            foreach(var filter in filters)
            {
                if(kind=="tv"&&filter.StartsWith("with_people"))continue; // TV discover does not support with_people consistently.
                var data=await Get(filter=="search"?"search/"+kind+"?query="+escaped:"discover/"+kind+"?"+filter+"&sort_by=popularity.desc");
                foreach(var x in A(data,"results"))
                {
                    if(N(x,"id") is not int id)continue;
                    var title=S(x,kind=="movie"?"title":"name")??"";
                    if(excludes.Any(e=>CollectionManagement.Contains(title+" "+S(x,"overview"),e)))continue;
                    var date=S(x,kind=="movie"?"release_date":"first_air_date");
                    var key=kind+":"+id;
                    if(!hits.TryGetValue(key,out var hit))hit=(new Entry(key,title,kind=="movie"?"Film":"Série",Status(date),date,Poster(x),Source:"TMDb"),new HashSet<string>());
                    hit.terms.Add(term);hits[key]=hit;
                }
            }
        }
        return hits.Values.Where(x=>!q.MatchAll||x.terms.Count==terms.Length).OrderByDescending(x=>x.terms.Count).ThenBy(x=>x.entry.Title).Select(x=>x.entry).Take(200).ToArray();
    }
}
