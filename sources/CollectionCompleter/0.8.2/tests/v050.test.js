const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const read=f=>fs.readFileSync(path.join(__dirname,'../'+f),'utf8'),src=read('Web/index.js'),ctx={document:{getElementById:()=>({dataset:{},querySelector:()=>({})})}};
vm.createContext(ctx);
vm.runInContext(src.slice(0,src.indexOf('for(const [id,title] of Object.entries(names))'))+'globalThis.t={names,themePresets};})();',ctx);
assert.equal(ctx.t.names.missing,undefined);assert.equal(ctx.t.themePresets.find(x=>x.name==='Tim Burton').field,'director');
assert.match(src,/Afficher uniquement les manquants/);
const gen=src.slice(src.indexOf('async function generateUniverse'),src.indexOf('function universeDetails'));
assert.match(gen,/reviewCollection\(target,p\)/);assert.doesNotMatch(gen,/Manage\/Apply/);
assert.match(src,/Manage\/ThemeRefresh/);assert.match(src,/Manage\/ThemeSuggestions/);
const theme=read('Themes.cs');assert.match(theme,/NeedPeople/);assert.match(theme,/current\.Except\(old\)/);assert.match(theme,/scan>r.Date/);
assert.doesNotMatch(theme,/CreateCollectionAsync|AddToCollectionAsync|RemoveFromCollectionAsync/);
assert.match(read('Management.cs'),/ThemeResults/);
console.log('OK : onglets, filtres dans les fiches, génération avec relecture, nouveaux médias et thèmes persistants.');

