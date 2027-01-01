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
    private async Task<IActionResult> Safe(Func<Task<object>> action)
    {
        try{return Ok(await action());}catch(InvalidOperationException e){return Conflict(new{message=e.Message});}
    }
    [HttpGet("Manage/Proposals")] public Task<IActionResult> Proposals()=>Safe(()=>Manager.Proposals());
    [HttpGet("Manage/Find")] public Task<IActionResult> Find([FromQuery]string search)=>Safe(async()=>await Manager.Find(search));
    [HttpPost("Manage/Theme")] public Task<IActionResult> Theme([FromBody]ThemeQuery request,[FromQuery]string? key,CancellationToken ct)=>Safe(async()=>await Manager.Theme(request,key,ct));
    [HttpPost("Manage/Preview")] public Task<IActionResult> Preview([FromBody]ReviewRequest request)=>Safe(async()=>await Manager.Preview(request));
    [HttpPost("Manage/Apply")] public Task<IActionResult> Apply([FromBody]ApplyRequest request)=>Safe(async()=>await Manager.Apply(request));
    public sealed record ExcludeRequest(string Key,bool Exclude);
    [HttpPost("Manage/Exclude")] public Task<IActionResult> Exclude([FromBody]ExcludeRequest request)=>Safe(async()=>{await Manager.Exclude(request.Key,request.Exclude);return new{ok=true};});
    [HttpPost("Manage/Undo")] public Task<IActionResult> Undo([FromBody]ApplyRequest request)=>Safe(async()=>{await Manager.Undo(request.Token,request.Confirm);return new{ok=true};});
    [HttpGet("State")]
    public IActionResult State([FromQuery]bool progressOnly=false)=>Ok(new{progress=Engine.State(),result=progressOnly?null:Engine.Result()});
    [HttpGet("Config")]
    public IActionResult Config()
    {
        var c=Engine.Config();var configured=!string.IsNullOrWhiteSpace(c.TmdbToken);c.TmdbToken="";
        return Ok(new{settings=c,configured,libraries=Engine.Libraries()});
    }
    [HttpGet("Collections")] public IActionResult Collections()=>Ok(Engine.Collections());
    [HttpGet("Books")] public IActionResult Books()=>Ok(Engine.Books());
    [HttpPost("Config")]
    public IActionResult Config([FromBody]Settings settings)
    {
        try{Engine.Save(settings);return Ok();}catch(InvalidOperationException e){return Conflict(new{message=e.Message});}
    }
    [HttpPost("Analyze")]
    public IActionResult Analyze([FromQuery]bool resume=false)
    {
        try{Engine.Start(resume);return Accepted();}catch(InvalidOperationException e){return Conflict(new{message=e.Message});}
    }
    [HttpPost("Stop")] public IActionResult Stop(){Engine.Stop();return Accepted();}
    public sealed record TokenRequest(string Token);
    [HttpPost("Test")] public async Task<IActionResult> Test([FromBody]TokenRequest r,CancellationToken ct)
    {
        try{return Ok(new{message=await Engine.Test(r.Token,ct)});}catch{return BadRequest(new{message="Échec du test TMDb."});}
    }
}
