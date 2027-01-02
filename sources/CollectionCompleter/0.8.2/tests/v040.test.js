const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const src=fs.readFileSync(path.join(__dirname,'../Web/index.js'),'utf8'),read=f=>fs.readFileSync(path.join(__dirname,'../'+f),'utf8');
const ctx={document:{getElementById:()=>({dataset:{},querySelector:()=>({})})}};vm.createContext(ctx);
vm.runInContext(src.slice(0,src.indexOf('for(const [id,title] of Object.entries(names))'))+'globalThis.t={readConfig,universeState,universeCounts};})();',ctx);
const work=[{type:'Film',status:'Sorti',localId:'1'},{type:'Livre',status:'Sorti'},{type:'Série',status:'À venir'},{type:'Animé',status:'À vérifier'}];
assert.equal(ctx.t.universeState(work[0]),'Possédé');assert.equal(ctx.t.universeState(work[1]),'Manquant');assert.equal(ctx.t.universeState(work[2]),'À venir');
assert.deepEqual(JSON.parse(JSON.stringify(ctx.t.universeCounts(work))),{owned:1,missing:1,other:2});
const config=ctx.t.readConfig({settings:{dismissedUniverses:['id'],universes:[{id:'a',name:'A',works:[work[0]],origin:'source'}]}}).settings;
assert.equal(config.universes[0].works.length,1);assert.equal(config.universes[0].origin,'source');assert.equal(config.dismissedUniverses[0],'id');
assert.match(read('Analyzer.cs'),/universes-legacy-0\.3\.json/);
assert.match(read('Universes.cs'),/requireMixed&&members\.Select/);
assert.match(read('Universes.cs'),/!dismissed\.Contains\(p\.Id\)&&!origins\.Contains\(p\.Id\)/);
assert.match(read('Management.cs'),/UniverseRevision!=_analyzer\.UniverseRevision/);
assert.match(src,/Enregistrer cet univers et les œuvres sélectionnées \? Aucune modification Jellyfin/);
assert.match(src,/Générer la collection/);
assert.doesNotMatch(read('Universes.cs'),/CreateCollectionAsync|AddToCollectionAsync|RemoveFromCollectionAsync/);
console.log('OK : statuts par œuvre, persistance, validation des univers, migration et absence de modification native.');

