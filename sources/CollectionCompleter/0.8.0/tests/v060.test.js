const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const read=f=>fs.readFileSync(path.join(__dirname,'../'+f),'utf8'),src=read('Web/index.js'),server=read('Management.cs'),api=read('Api.cs'),native=read('Web/native.js');
assert.doesNotMatch(server,/SetProtection|_state\.Protected|p.Action=="protected"/);
assert.doesNotMatch(src,/Manage\/Protection|Protégée/);
assert.match(server,/Build\(request.Key,request.TargetId\)/);
assert.match(server,/if\(selectedTarget is Guid selected\)/);
assert.match(server,/key\?\.StartsWith\("existing:"\)/);
assert.match(server,/!request\.ConfirmRemoval/);
assert.match(server,/!r\.Confirm\|\|!_plans\.Remove/);
assert.match(src,/Modifier : /);assert.match(src,/targetId:p.targetId\?\?null/);
assert.doesNotMatch(src,/unassigned:'Sans collection'/);assert.match(api,/Authorize\(Policy="RequiresElevation"\)/);
assert.match(native,/Policy\?\.IsAdministrator/);assert.doesNotMatch(native,/Manage\/Apply|method:'POST'|type:'POST'/);
console.log('OK : aucune protection spécifique, cible explicite, confirmation et intégration Web en lecture seule.');


