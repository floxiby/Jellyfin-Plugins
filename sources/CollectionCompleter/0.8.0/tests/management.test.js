const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const src=fs.readFileSync(path.join(__dirname,'../Web/index.js'),'utf8');
const server=fs.readFileSync(path.join(__dirname,'../Management.cs'),'utf8');
const api=fs.readFileSync(path.join(__dirname,'../Api.cs'),'utf8');
assert.match(api,/Authorize\(Policy="RequiresElevation"\)/);
assert.match(src,/Manage\/Preview/);
assert.match(src,/Manage\/Apply/);
assert.match(src,/confirm\('Appliquer exactement/);
assert.match(server,/!r\.Confirm\|\|!_plans\.Remove/);
assert.match(server,/p\.Expires<DateTimeOffset\.UtcNow/);
assert.match(server,/Collection cible introuvable/);
assert.match(server,/DeleteFileLocation=false,DeleteFromExternalProvider=false/);
assert.match(server,/!Equal\(Members\(b\)\.Select/);
assert.match(server,/!request\.ConfirmRemoval/);
assert.match(src,/MediaSupport\/integration\/v1\/requests/);
console.log('OK : vérifications statiques des garde-fous et du contrat Media Support.');

