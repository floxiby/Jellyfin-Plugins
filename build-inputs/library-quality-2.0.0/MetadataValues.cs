using System.Security.Cryptography;
using System.Text.Json;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Entities;

namespace TagCleaner;

public sealed record MetadataInventoryRequest(string Field, string ItemType = "*", Guid? LibraryId = null);
public sealed record MetadataValueGroup(string Key, int Count, TagVariant[] Variants, Dictionary<string,int> TypeCounts);
public sealed record MetadataValueInventory(string Field, string ItemType, Guid? LibraryId, int TotalItems, MetadataValueGroup[] Values);
public sealed record GlobalMetadataInventory(Guid SnapshotId, DateTimeOffset ScannedUtc, Inventory Tags, MetadataValueInventory Genres, MetadataValueInventory Studios);
public sealed record ScopedInventoryRequest(Guid SnapshotId,string ItemType="*",Guid? LibraryId=null);
public sealed record ScopedMetadataInventory(Guid SnapshotId, MetadataValueInventory Genres, MetadataValueInventory Studios);
public sealed record MetadataEditRequest(string Field, string Operation, string[] Sources, string? Target, string ItemType = "*", Guid? LibraryId = null, bool IncludeLocked = false, string? Token = null);
public sealed record MetadataEditPreview(MetadataEditRequest Request, PreviewResult Plan);

internal static class MetadataValues
{
    internal static bool ValidField(string field) => field is "Genres" or "StudioValues";
    internal static MetadataField LockField(string field) => field switch
    {
        "Genres" => MetadataField.Genres, "StudioValues" => MetadataField.Studios,
        _ => throw new InvalidOperationException("Champ de métadonnées invalide.")
    };
    internal static bool Locked(BaseItem item,string field) => item.IsLocked || (item.LockedFields??[]).Contains(LockField(field));
    internal static string[] Transform(string[] before, HashSet<string> sources, string? target)
    {
        // Only touch selected values and the specified destination. Preserve all unrelated values verbatim.
        if(!before.Any(x=>x is not null&&sources.Contains(x.Trim())))return before.ToArray();
        var result=new List<string>(before.Length);
        bool emitted=false;
        foreach(var value in before)
        {
            var key=value?.Trim()??"";
            if(sources.Contains(key)||(target is not null&&string.Equals(key,target,StringComparison.OrdinalIgnoreCase)))
            {
                if(target is not null&&!emitted){result.Add(target);emitted=true;}
            }
            else result.Add(value!);
        }
        return result.ToArray();
    }
}

internal sealed partial class Cleaner
{
    private CleanupScope MetadataScope(string field,string type,Guid? libraryId)
    {
        if(!MetadataValues.ValidField(field)|| (type!="*"&&!MaintenanceRules.IsMedia(type)))
            throw new InvalidOperationException("Champ ou type de média invalide.");
        if(libraryId.HasValue&&!Libraries().Any(l=>l.Id==libraryId.Value))
            throw new InvalidOperationException("Bibliothèque introuvable.");
        return new CleanupScope {AllLibraries=!libraryId.HasValue,LibraryIds=libraryId.HasValue?[libraryId.Value]:[],
            ItemTypes=type=="*"?MaintenanceRules.MediaKinds.Select(k=>k.ToString()).ToArray():[type]};
    }

    private List<BaseItem> MetadataItems(CleanupScope scope,CancellationToken ct)
    {
        var kinds=scope.ItemTypes.Select(Enum.Parse<BaseItemKind>).ToArray();
        var items=AllMedia(kinds,ct);
        if(scope.AllLibraries)return items;
        var ids=scope.LibraryIds.ToHashSet();
        return items.Where(i=>{ct.ThrowIfCancellationRequested();return InScope(i,scope,ids);}).ToList();
    }

    internal MetadataValueInventory InventoryMetadata(MetadataInventoryRequest request,CancellationToken ct,IProgress<double>? progress=null)
    {
        if(request is null)throw new InvalidOperationException("Inventaire invalide.");
        var scope=MetadataScope(request.Field,request.ItemType,request.LibraryId);
        var items=MetadataItems(scope,ct);
        return BuildMetadataInventory(request,items.Select(i=>(i.GetBaseItemKind().ToString(),MaintenanceRules.Values(i,request.Field))).ToArray(),ct,progress);
    }

    private static MetadataValueInventory BuildMetadataInventory(MetadataInventoryRequest request,IReadOnlyList<(string Type,string[] Values)> items,CancellationToken ct,IProgress<double>? progress=null)
    {
        var buckets=new Dictionary<string,TagBucket>(StringComparer.OrdinalIgnoreCase);
        int n=0;
        foreach(var item in items)
        {
            ct.ThrowIfCancellationRequested();
            var type=item.Type;
            foreach(var group in item.Values.Where(x=>!string.IsNullOrWhiteSpace(x)).GroupBy(x=>x.Trim(),StringComparer.OrdinalIgnoreCase))
            {
                if(!buckets.TryGetValue(group.Key,out var bucket))buckets[group.Key]=bucket=new();
                bucket.Count++;
                bucket.Types[type]=bucket.Types.GetValueOrDefault(type)+1;
                foreach(var value in group.Distinct(StringComparer.Ordinal))bucket.Variants[value]=bucket.Variants.GetValueOrDefault(value)+1;
            }
            if(++n%100==0)progress?.Report(n*100.0/Math.Max(1,items.Count));
        }
        var values=buckets.Values.Select(b=>
        {
            var variants=b.Variants.OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new TagVariant(x.Key,x.Value)).ToArray();
            return new MetadataValueGroup(variants[0].Tag.Trim(),b.Count,variants,b.Types);
        }).OrderBy(x=>x.Count).ThenBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).ToArray();
        progress?.Report(100);
        return new(request.Field,request.ItemType,request.LibraryId,items.Count,values);
    }

    // One read-only snapshot of lightweight metadata, not Jellyfin BaseItem references.
    private sealed record InventoryRow(string Type, Guid[] Libraries, string[] Tags, string[] Genres, string[] Studios);
    private sealed record InventorySnapshot(Guid Id, DateTimeOffset ScannedUtc, Guid[] Libraries, InventoryRow[] Rows);
    private static InventorySnapshot? _inventorySnapshot;
    internal GlobalMetadataInventory GetGlobalInventory(CancellationToken ct,IProgress<double>? progress=null)
    {
        if(progress is JobProgress j)j.Stage("Inventaire global des métadonnées");
        var items=AllMedia(MaintenanceRules.MediaKinds,ct);
        var known=Libraries().Select(l=>l.Id).ToHashSet();
        var rows=new List<InventoryRow>(items.Count);
        int n=0;
        foreach(var item in items)
        {
            ct.ThrowIfCancellationRequested();
            var ids=library.GetCollectionFolders(item).Select(f=>f.Id).Where(known.Contains).Distinct().ToArray();
            rows.Add(new(item.GetBaseItemKind().ToString(),ids,(item.Tags??[]).ToArray(),(item.Genres??[]).ToArray(),(item.Studios??[]).ToArray()));
            if(++n%100==0)progress?.Report(70.0*n/Math.Max(1,items.Count));
        }
        var snapshot=new InventorySnapshot(Guid.NewGuid(),DateTimeOffset.UtcNow,known.ToArray(),rows.ToArray());
        var tags=BuildTagInventory(rows.Where(r=>KindNames.Contains(r.Type)).Select(r=>(r.Type,r.Tags)).ToArray(),ct);
        var scoped=BuildScoped(snapshot,new(snapshot.Id),ct);
        ct.ThrowIfCancellationRequested();
        _inventorySnapshot=snapshot;
        progress?.Report(100);
        return new(snapshot.Id,snapshot.ScannedUtc,tags,scoped.Genres,scoped.Studios);
    }
    internal ScopedMetadataInventory CachedMetadata(ScopedInventoryRequest request,CancellationToken ct)
    {
        var snapshot=_inventorySnapshot;
        if(request is null||snapshot is null||request.SnapshotId!=snapshot.Id)
            throw new InvalidOperationException("Inventaire expiré. Actualise l’inventaire global.");
        if((request.ItemType!="*"&&!MaintenanceRules.IsMedia(request.ItemType))||
            (request.LibraryId.HasValue&&!snapshot.Libraries.Contains(request.LibraryId.Value)))
            throw new InvalidOperationException("Type de média ou bibliothèque invalide.");
        return BuildScoped(snapshot,request,ct);
    }
    private static ScopedMetadataInventory BuildScoped(InventorySnapshot snapshot,ScopedInventoryRequest request,CancellationToken ct)
    {
        var scoped=new List<InventoryRow>();
        foreach(var row in snapshot.Rows)
        {
            ct.ThrowIfCancellationRequested();
            if((request.ItemType=="*"||row.Type==request.ItemType)&&(!request.LibraryId.HasValue||row.Libraries.Contains(request.LibraryId.Value)))scoped.Add(row);
        }
        return new(snapshot.Id,
            BuildMetadataInventory(new("Genres",request.ItemType,request.LibraryId),scoped.Select(r=>(r.Type,r.Genres)).ToArray(),ct),
            BuildMetadataInventory(new("StudioValues",request.ItemType,request.LibraryId),scoped.Select(r=>(r.Type,r.Studios)).ToArray(),ct));
    }

    internal MetadataEditPreview PreviewMetadata(MetadataEditRequest request,CancellationToken ct,IProgress<double>? progress=null)
    {
        if(request is null||request.Sources is null||request.Sources.Length is <1 or >5000||
            request.Sources.Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>1024)||
            request.Operation is not ("merge" or "remove")||
            (request.Operation=="merge"?(string.IsNullOrWhiteSpace(request.Target)||request.Target.Length>1024):request.Target is not null))
            throw new InvalidOperationException("Sélection ou destination invalide.");
        var scope=MetadataScope(request.Field,request.ItemType,request.LibraryId);
        var sources=request.Sources.Select(s=>s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
        var target=request.Target?.Trim();
        var normalized=request with {Sources=sources,Target=target,Token=null};
        var selected=sources.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items=MetadataItems(scope,ct);
        var changes=new List<Change>();
        int lockedSkipped=0,removed=0,empty=0,n=0;
        foreach(var item in items.OrderBy(i=>i.Id))
        {
            ct.ThrowIfCancellationRequested();
            if(++n%100==0)progress?.Report(n*100.0/Math.Max(1,items.Count));
            var before=MaintenanceRules.Values(item,request.Field);
            if(!before.Any(x=>x is not null&&selected.Contains(x.Trim())))continue;
            var after=MetadataValues.Transform(before,selected,target);
            if(before.SequenceEqual(after,StringComparer.Ordinal))continue;
            if(!request.IncludeLocked&&MetadataValues.Locked(item,request.Field)){lockedSkipped++;continue;}
            if(after.Length==0)empty++;
            removed+=Math.Max(0,before.Length-after.Length);
            changes.Add(MaintenanceRules.Change(item,request.Field,after));
        }
        ct.ThrowIfCancellationRequested();
        using var sha=SHA256.Create();
        using(var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write,true))
        {
            JsonSerializer.Serialize(stream,new {Request=normalized,Changes=changes,Skipped=lockedSkipped},Json);
            stream.FlushFinalBlock();
        }
        var warnings=new List<string>();
        if(lockedSkipped>0)warnings.Add($"{lockedSkipped} média(s) verrouillé(s) exclu(s).");
        if(empty>0)warnings.Add($"{empty} média(s) n’auront plus de valeur dans ce champ.");
        var plan=new PreviewResult(Convert.ToHexString(sha.Hash!),items.Count,changes.Count,removed,0,changes.ToArray(),[],"metadataValues",warnings.ToArray());
        progress?.Report(100);
        return new(normalized,plan);
    }

    internal async Task<OperationResult> ApplyMetadata(MetadataEditRequest request,CancellationToken ct,IProgress<double>? progress=null)
    {
        var preview=PreviewMetadata(request,ct,new MappedProgress(progress,0,35));
        if(string.IsNullOrEmpty(request.Token)||!string.Equals(request.Token,preview.Plan.Token,StringComparison.Ordinal))
            throw new InvalidOperationException("Les métadonnées ou la sélection ont changé. Relance la simulation.");
        var scope=MetadataScope(request.Field,request.ItemType,request.LibraryId);
        var mode="manuel · "+(request.Field=="Genres"?"Genres":"Studios")+" · "+(request.Operation=="remove"?"Suppression":"Fusion / renommage");
        var result=await WriteChanges(preview.Plan.Changes,mode,new MappedProgress(progress,35,65),ct,scope,respectValueLocks:!request.IncludeLocked);
        RecordLastRun(new(DateTimeOffset.UtcNow,mode,result.Failed>0?"terminé avec erreurs":"terminé",result.Changed,result.Skipped,result.Failed,result.BackupId));
        progress?.Report(100);
        return result;
    }
}
