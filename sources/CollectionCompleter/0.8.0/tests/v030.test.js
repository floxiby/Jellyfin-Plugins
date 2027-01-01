const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const src=fs.readFileSync(path.join(__dirname,'../Web/index.js'),'utf8'),html=fs.readFileSync(path.join(__dirname,'../Web/index.html'),'utf8');
assert.equal(html.split('<script>')[1].split('</script>')[0].trim(),src.trim());
const mock={dataset:{},querySelector:()=>({})},ctx={document:{getElementById:()=>mock}};vm.createContext(ctx);
vm.runInContext(src.slice(0,src.indexOf('for(const [id,title] of Object.entries(names))'))+`globalThis.test={init:(a)=>{settings={ignored:[]};result={groups:[{type:'Saga'},{type:'Série'},{type:'Univers'},{type:'Univers animé'}]};active=a;},groupList,formatDate};})();`,ctx);
ctx.test.init('series');assert.equal(ctx.test.groupList().length,1);assert.equal(ctx.test.groupList()[0].type,'Série');
ctx.test.init('collections');assert.equal(ctx.test.groupList().length,1);assert.equal(ctx.test.groupList()[0].type,'Saga');
assert.equal(ctx.test.formatDate('2026-03-07T23:59:59Z'),'07/03/2026');
assert.equal(ctx.test.formatDate(null),'');
const server=fs.readFileSync(path.join(__dirname,'../Management.cs'),'utf8');
assert.match(server,/view=="proposals"\?Build\(key,targetId\)/);assert.match(server,/!Equal\(Members\(source\)/);assert.match(server,/!Equal\(Members\(b\)/);
assert.match(src,/confirm\('Appliquer exactement les propositions/);assert.match(src,/removed:\[\],confirmRemoval:false/);
console.log('OK : séparation des onglets, format de date, script embarqué, protections et validation groupée.');

