using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Collections;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
namespace Jellyfin.Plugin.CollectionCompleter;

[ApiController]
[Authorize(Policy="RequiresElevation")]
[Route("CollectionCompleter")]
public sealed class CompleterController(ILibraryManager library,ICollectionManager collections,ILogger<Analyzer> logger):ControllerBase
{
    private Analyzer Engine=>Plugin.Instance.GetAnalyzer(library,logger);
    private CollectionManagement Manager=>Plugin.Instance.GetManagement(library,collections,logger);
    // Keep the plugin wire format independent from Jellyfin's global serializer settings.
    private static JsonResult Payload(object value,int status=200)=>new(value,Analyzer.Json){StatusCode=status};
    private async Task<IActionResult> Safe(Func<Task<object>> action)
    {
        try{return Payload(await action());}catch(InvalidOperationException e){return Payload(new{message=e.Message},409);}
    }
    [HttpGet("Manage/Proposals")] public Task<IActionResult> Proposals([FromQuery]string view="proposals",[FromQuery]string? key=null,[FromQuery]Guid? targetId=null)=>Safe(()=>Manager.Proposals(view,key,targetId));
    [HttpGet("Manage/Find")] public Task<IActionResult> Find([FromQuery]string search)=>Safe(async()=>await Manager.Find(search));
    [HttpPost("Manage/Theme")] public Task<IActionResult> Theme([FromBody]ThemeQuery request,[FromQuery]string? key,CancellationToken ct)=>Safe(async()=>await Manager.Theme(request,key,ct));
    [HttpGet("Manage/ThemeDashboard")] public Task<IActionResult> ThemeDashboard(CancellationToken ct)=>Safe(()=>Manager.ThemeDashboard(false,ct));
    [HttpPost("Manage/ThemeRefresh")] public Task<IActionResult> ThemeRefresh(CancellationToken ct)=>Safe(()=>Manager.ThemeDashboard(true,ct));
    [HttpGet("Manage/ThemeResult")] public Task<IActionResult> ThemeResult([FromQuery]string key)=>Safe(async()=>await Manager.SavedTheme(key));
    [HttpGet("Manage/ThemeSuggestions")] public Task<IActionResult> ThemeSuggestions(CancellationToken ct)=>Safe(async()=>await Manager.DiscoverThemes(ct));
    [HttpPost("Manage/Preview")] public Task<IActionResult> Preview([FromBody]ReviewRequest request)=>Safe(async()=>await Manager.Preview(request));
    [HttpPost("Manage/MergePreview")] public Task<IActionResult> MergePreview([FromBody]MergeRequest request)=>Safe(async()=>await Manager.MergePreview(request));
    [HttpPost("Manage/Apply")] public Task<IActionResult> Apply([FromBody]ApplyRequest request)=>Safe(async()=>await Manager.Apply(request));
    public sealed record ExcludeRequest(string Key,bool Exclude);
    [HttpPost("Manage/Exclude")] public Task<IActionResult> Exclude([FromBody]ExcludeRequest request)=>Safe(async()=>{await Manager.Exclude(request.Key,request.Exclude);return new{ok=true};});
    [HttpPost("Manage/Undo")] public Task<IActionResult> Undo([FromBody]ApplyRequest request)=>Safe(async()=>{await Manager.Undo(request.Token,request.Confirm);return new{ok=true};});
    [HttpGet("Manage/Overview")] public Task<IActionResult> Overview([FromQuery]string category="action",[FromQuery]string? search=null,[FromQuery]int offset=0,[FromQuery]int limit=30,[FromQuery]bool refresh=false)=>Safe(()=>Manager.Overview(category,search,offset,limit,refresh));
    [HttpGet("Manage/ExistingPage")] public Task<IActionResult> ExistingPage([FromQuery]string? search=null,[FromQuery]int offset=0,[FromQuery]int limit=30,[FromQuery]bool anomalies=false,[FromQuery]string mediaType="all")=>Safe(()=>Manager.ExistingPage(search,offset,limit,anomalies,mediaType));
    [HttpGet("Native/Details")] public Task<IActionResult> NativeDetails([FromQuery]Guid id)=>Safe(()=>Manager.NativeDetails(id));
    // Public resource only: contains no settings, credentials or user data. Data routes require elevation.
    [AllowAnonymous]
    [HttpGet("NativeScript")] public IActionResult NativeScript()
    {
        using var stream=typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace+".Web.native.js");
        if(stream==null)return NotFound();
        using var reader=new StreamReader(stream);return Content(reader.ReadToEnd(),"application/javascript");
    }
    [HttpGet("State")]
    public IActionResult State([FromQuery]bool progressOnly=false)
    {
        var result=progressOnly?null:Engine.Result();
        return Payload(new{progress=Engine.State(),result=result==null?null:new{result.Date,Groups=result.Groups.Where(g=>g.Type!="Univers").ToArray(),result.Reviews,result.Partial}});
    }
    [HttpGet("Config")]
    public IActionResult Config()
    {
        var c=Engine.Config();var configured=!string.IsNullOrWhiteSpace(c.TmdbToken);c.TmdbToken="";
        return Payload(new{settings=c,configured,libraries=Engine.Libraries()});
    }
    [HttpGet("Universes")] public IActionResult Universes()=>Payload(Engine.UniverseData());
    [HttpGet("Universes/Search")] public Task<IActionResult> UniverseSearch([FromQuery]string search,[FromQuery]bool remote=false,CancellationToken ct=default)=>Safe(async()=>await Engine.UniverseSearch(search,remote,ct));
    [HttpGet("Collections")] public IActionResult Collections()=>Payload(Engine.Collections());
    [HttpGet("Books")] public IActionResult Books()=>Payload(Engine.Books());
    [HttpPost("Config")]
    public IActionResult Config([FromBody]Settings settings)
    {
        try{Engine.Save(settings);return Ok();}catch(InvalidOperationException e){return Payload(new{message=e.Message},409);}
    }
    [HttpPost("Analyze")]
    public IActionResult Analyze([FromQuery]bool resume=false)
    {
        try{Engine.Start(resume);return Accepted();}catch(InvalidOperationException e){return Payload(new{message=e.Message},409);}
    }
    [HttpPost("Stop")] public IActionResult Stop(){Engine.Stop();return Accepted();}
    public sealed record TokenRequest(string Token);
    [HttpPost("Test")] public async Task<IActionResult> Test([FromBody]TokenRequest r,CancellationToken ct)
    {
        try{return Payload(new{message=await Engine.Test(r.Token,ct)});}catch{return Payload(new{message="Échec du test TMDb."},400);}
    }
}


