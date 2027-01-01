const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm');
const source=fs.readFileSync(require('node:path').join(__dirname,'../Web/index.js'),'utf8');
const mock={dataset:{},querySelector:()=>({})};
const context={document:{getElementById:()=>mock},console};
vm.createContext(context);
const start=source.indexOf('for(const [id,title] of Object.entries(names))');
assert.ok(start>0);
vm.runInContext(source.slice(0,start)+`
globalThis.test={
 init:(s,r)=>{settings=s;result=r;},
 score,flat,groups,countable,missingSeasons
};})();`,context);
const t=context.test;
const film=(key,held,status='Sorti')=>({key,title:key,type:'Film',status,localId:held?'local':null});
const ep=(key,held,season=1,type='Épisode')=>({key,title:key,type,status:'Sorti',season,localId:held?'local':null});
const saga={key:'collection:1',type:'Saga',entries:[film('movie:1',true),film('movie:2',false),film('movie:3',false,'À venir'),{key:'book:1',type:'Livre',status:'Hors calcul',localId:'book'}]};
const universe={key:'universe:1',type:'Univers',entries:[film('movie:1',true),film('movie:2',false),film('movie:4',true)]};
const series={key:'tv:10',type:'Série',entries:[ep('tv:10:s1:e1',true),ep('tv:10:s1:e2',false),ep('tv:10:s2:e1',false,2),ep('tv:10:s0:e1',false,0,'Spécial')]};
const result={groups:[saga,universe,series]};
t.init({ignored:[],includeSpecials:false},result);
assert.equal(t.score(saga).pct,50);
assert.equal(t.score(saga).total,2);
assert.equal(t.score(series).total,3);
assert.equal(t.missingSeasons(t.flat()),1);
assert.equal(t.flat().filter(x=>x.key==='movie:1').length,1);
assert.equal(t.flat().filter(t.countable).length,6);
t.init({ignored:['movie:2','tv:10'],includeSpecials:true},result);
assert.equal(t.score(saga).pct,100);
assert.equal(t.groups().length,2);
t.init({ignored:[],includeSpecials:true},result);
assert.equal(t.score(series).total,4);
assert.equal(t.score(series).missing,3);
console.log('OK : dates futures, livres, doublons, saisons manquantes, exclusions et spéciaux.');

