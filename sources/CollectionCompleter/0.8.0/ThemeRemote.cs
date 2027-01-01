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
        var kinds=q.MediaType switch{"movie"=>new[]{"movie"},"tv"=>new[]{"tv"},"audiovisual" or "all"=>new[]{"movie","tv"},_=>Array.Empty<string>()};
        void Record(JsonElement x,string kind,string term)
        {
            if(N(x,"id") is not int id)return;
            var title=S(x,kind=="movie"?"title":"name")??"";
            if(string.IsNullOrWhiteSpace(title)||excludes.Any(e=>CollectionManagement.Contains(title+" "+S(x,"overview"),e)))return;
            var date=S(x,kind=="movie"?"release_date":"first_air_date");var key=kind+":"+id;
            if(!hits.TryGetValue(key,out var hit))hit=(new Entry(key,title,kind=="movie"?"Film":"Série",Status(date),date,Poster(x),Source:"TMDb"),new HashSet<string>());
            hit.terms.Add(term);hits[key]=hit;
        }
        foreach(var term in terms)
        {
            if(kinds.Length==0)break;
            var escaped=Uri.EscapeDataString(term);
            var filters=new List<string>();
            if(q.Field is "all" or "person" or "director" or "actor")
            {
                var people=await Get("search/person?query="+escaped);
                var peopleIds=A(people,"results").Where(x=>CollectionManagement.Normalize(S(x,"name"))==CollectionManagement.Normalize(term)).Select(x=>N(x,"id")).OfType<int>().Take(2).ToArray();
                foreach(var id in peopleIds)
                foreach(var kind in kinds)
                {
                    var credits=await Get("person/"+id+"/"+(kind=="movie"?"movie_credits":"tv_credits"));
                    if(q.Field!="director")foreach(var x in A(credits,"cast"))Record(x,kind,term);
                    if(q.Field!="actor")foreach(var x in A(credits,"crew"))
                        if(q.Field!="director"||S(x,"job")=="Director")Record(x,kind,term);
                }
            }
            if(q.Field is "all" or "tag" or "text")
            {
                var keywords=await Get("search/keyword?query="+escaped);
                var ids=A(keywords,"results").Where(x=>CollectionManagement.Contains(S(x,"name")??"",term)||CollectionManagement.Contains(term,S(x,"name")??"")).Select(x=>N(x,"id")).OfType<int>().Take(5).ToArray();
                if(ids.Length>0)filters.Add("with_keywords="+string.Join("%7C",ids));
            }
            if(q.Field is "all" or "text")filters.Add("search");
            foreach(var kind in kinds)
            foreach(var filter in filters)
            {
                var data=await Get(filter=="search"?"search/"+kind+"?query="+escaped:"discover/"+kind+"?"+filter+"&sort_by=popularity.desc");
                foreach(var x in A(data,"results"))Record(x,kind,term);
            }
        }
        return hits.Values.Where(x=>!q.MatchAll||x.terms.Count==terms.Length).OrderByDescending(x=>x.terms.Count).ThenBy(x=>x.entry.Title).Select(x=>x.entry).Take(200).ToArray();
    }
}

