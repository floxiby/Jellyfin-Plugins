const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const src=fs.readFileSync(path.join(__dirname,'../Web/index.js'),'utf8');
let response={status:201,created:true},calls=[],confirms=0;
const ctx={
 document:{getElementById:()=>({dataset:{},querySelector:()=>({})}),createElement:()=>({dataset:{}})},
 window:{ApiClient:{accessToken:()=>'token',getUrl:p=>'https://jellyfin.example/'+p}},
 confirm:()=>{confirms++;return true;},fetch:async(url,opts)=>{calls.push({url,opts});return {status:response.status,json:async()=>response};},console
};
vm.createContext(ctx);
vm.runInContext(src.slice(0,src.indexOf('for(const [id,title] of Object.entries(names))'))+'globalThis.t={requestable,requestMissing,requestButton};})();',ctx);
(async()=>{
 const film={key:'movie:123',title:'Film futur',date:'2027-12-01',status:'À venir'};
 assert.equal(ctx.t.requestable(film),true);
 assert.equal(ctx.t.requestable({...film,status:'Annoncé'}),true);
 assert.equal(ctx.t.requestable({...film,status:'Annulé'}),false);
 assert.equal(ctx.t.requestable({...film,localId:'123'}),false);
 assert.equal(ctx.t.requestable({...film,key:'tv:123:s1:e2'}),false);
 const b=ctx.t.requestButton(film);
 assert.equal(b.textContent,'Ajouter aux demandes');assert.equal(b.disabled,false);
 await b.onclick();
 assert.equal(confirms,0);assert.equal(calls.length,1);assert.equal(b.textContent,'Demande envoyée');assert.equal(b.disabled,true);
 assert.equal(calls[0].opts.method,'POST');assert.equal(JSON.parse(calls[0].opts.body).tmdbId,'123');assert.equal(JSON.parse(calls[0].opts.body).year,2027);
 await b.onclick();assert.equal(calls.length,1);
 response={status:409,code:'duplicate'};const d=ctx.t.requestButton({...film,key:'movie:456'});await d.onclick();assert.equal(d.textContent,'Déjà demandé');
 response={status:409,code:'already_available'};assert.equal(await ctx.t.requestMissing({...film,key:'tv:789'}),'available');
 response={status:503,error:'Indisponible'};const e=ctx.t.requestButton({...film,key:'movie:222'});await e.onclick();assert.equal(e.disabled,false);
 response={status:201,created:true};const m=ctx.t.requestButton({...film,key:'movie:321',status:'Sorti'});await m.onclick();assert.equal(confirms,1);
 console.log('OK : envoi en un clic, session, doublons, réessai, exclusion des épisodes et annulations.');
})().catch(err=>{console.error(err);process.exitCode=1;});
