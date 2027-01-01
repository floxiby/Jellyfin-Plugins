const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const source=fs.readFileSync(path.join(__dirname,'../Web/index.js'),'utf8');
const html=fs.readFileSync(path.join(__dirname,'../Web/index.html'),'utf8');
assert.equal(html.split('<script>')[1].split('</script>')[0].trim(),source.trim());
const mock={dataset:{},querySelector:()=>({})};
const calls=[];
let reply={settings:{}};
let failure;
const client={
  accessToken:()=> 'fake-session',
  getUrl:p=>'https://jellyfin.invalid/'+p,
  ajax:async opts=>{calls.push(opts);if(failure)throw failure;return reply;}
};
const ctx={document:{getElementById:()=>mock},window:{ApiClient:client},console};
vm.createContext(ctx);
vm.runInContext(source.slice(0,source.indexOf('for(const [id,title] of Object.entries(names))'))+'globalThis.api=api;})();',ctx);
(async()=>{
 assert.equal(await ctx.api('Config'),reply);
 assert.equal(calls.at(-1).dataType,'json');
 assert.equal(calls.at(-1).url,'https://jellyfin.invalid/CollectionCompleter/Config');
 await ctx.api('State');
 assert.equal(calls.at(-1).type,'GET');
 reply=undefined;
 await ctx.api('Analyze?resume=false','POST');
 assert.equal(calls.at(-1).dataType,undefined);
 await ctx.api('Stop','POST');
 assert.equal(calls.at(-1).dataType,undefined);
 await ctx.api('Config','POST',{ignored:[]});
 assert.equal(calls.at(-1).contentType,'application/json');
 assert.equal(calls.at(-1).data,'{"ignored":[]}');
 reply={message:'TMDb OK'};
 await ctx.api('Test','POST',{token:'fake-tmdb-token'});
 assert.equal(calls.at(-1).dataType,'json');
 failure={status:401};await assert.rejects(ctx.api('Config'),e=>e.status===401 && /Session Jellyfin.*401.*CollectionCompleter\/Config/.test(e.message));
 failure={status:403};await assert.rejects(ctx.api('State'),/administrateur Jellyfin/);
 failure={status:400,json:async()=>({message:'Échec du test TMDb.'})};await assert.rejects(ctx.api('Test','POST',{}),/Échec du test TMDb/);
 failure=null;client.accessToken=()=>null;
 const n=calls.length;await assert.rejects(ctx.api('Config'),/Session Jellyfin indisponible/);assert.equal(calls.length,n);
 console.log('OK : client natif, JSON, réponses vides, erreurs 401/403, test TMDb et absence de session.');
})().catch(err=>{console.error(err);process.exitCode=1;});

