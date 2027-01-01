const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const read=f=>fs.readFileSync(path.join(__dirname,'../'+f),'utf8'),src=read('Web/index.js'),native=read('Web/native.js'),server=read('Management.cs'),overview=read('ManagementOverview.cs');
assert.doesNotMatch(src,/Sans collection|unassignedView/);assert.doesNotMatch(native,/Sans collection|WithoutCollection/);
assert.match(src,/managementMode==='home'/);assert.match(src,/Manage\/Overview/);assert.match(src,/Manage\/ExistingPage/);
assert.match(src,/loadProposal\(p.key\)/);
assert.match(overview,/Build\(summary:true\)/);assert.match(overview,/TimeSpan.FromSeconds\(45\)/);assert.match(overview,/Take\(Math.Clamp\(limit/);
assert.match(server,/_boxesByMember/);assert.match(server,/_summaryCache=null/);
assert.match(server,/Build\(request.Key,request.TargetId\)/);
assert.match(src,/confirm\('Appliquer exactement/);
console.log('OK : navigation, pagination, détails à la demande, cache et confirmation.');

