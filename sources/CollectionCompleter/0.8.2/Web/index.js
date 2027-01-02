(function(){
'use strict';
const page=document.getElementById('ccPage');if(!page||page.dataset.ccInit)return;page.dataset.ccInit='1';
const q=s=>page.querySelector(s),body=q('#ccBody'), tabs=q('#ccTabs');
let settings=null, libraries=[],configured=false,result=null,progress={},active='dashboard',timer=null,search='',type='all',sort='completeness',futureSort='dateAsc',showComplete=false,offset=0,detail=null,configDirty=false;
const names={dashboard:'Tableau de bord',collections:'Collections',series:'Séries',manage:'Gestion des collections',future:'À venir',ignored:'Ignorés',review:'À vérifier',universes:'Univers',config:'Configuration'};
const el=(tag,cls,txt)=>{const n=document.createElement(tag);if(cls)n.className=cls;if(txt!==undefined)n.textContent=txt;return n;};
const button=(txt,fn,cls='cc-small')=>{const b=el('button',cls,txt);b.type='button';b.onclick=async()=>{if(b.disabled)return;b.disabled=true;try{await fn();}catch(e){error(e);}finally{b.disabled=false;}};return b;};
const error=e=>{q('#ccMessage').textContent=e?.message||'Une erreur est survenue.';q('#ccMessage').className='cc-bad';};
const msg=t=>{q('#ccMessage').textContent=t;q('#ccMessage').className='cc-ok';};
// Use the authenticated Jellyfin client (Authorization: MediaBrowser ...).
const api=async(path,method='GET',data)=>{
    const client=window.ApiClient;
    if(!client?.accessToken?.()||typeof client.ajax!=='function')
        throw Error('Session Jellyfin indisponible. Reconnectez-vous au serveur.');
    const route=path.split('?')[0];
    const opts={url:client.getUrl('CollectionCompleter/'+path),type:method};
    // Analyze, Stop and Config POST return an empty success body.
    if(method==='GET'||route==='Test'||route.startsWith('Manage/'))opts.dataType='json';
    if(data!==undefined){opts.contentType='application/json';opts.data=JSON.stringify(data);}
    try{return await client.ajax(opts);}
    catch(cause){
        const response=cause?.response??cause;
        const status=Number(response?.status??cause?.status??0);
        let message;
        if(status===401)message='Session Jellyfin refusée (401). Reconnectez-vous puis réessayez.';
        else if(status===403)message='Accès refusé (403). Un compte administrateur Jellyfin est requis.';
        else {
            let payload=response?.responseJSON;
            if(!payload)try{payload=typeof response?.json==='function'?await response.json():JSON.parse(response?.responseText??'null');}catch{}
            message=payload?.message||payload?.detail||(status?'Requête refusée ('+status+').':'Impossible de contacter Jellyfin.');
        }
        const err=Error(message+' [CollectionCompleter/'+route+']');err.status=status;throw err;
    }
};
// Jellyfin can expose PascalCase fields or omit empty collections. Never rely on
// those formatting choices to render settings or overwrite dictionary keys.
const objectValue=v=>v!==null&&typeof v==='object'&&!Array.isArray(v);
const field=(v,k)=>objectValue(v)?(v[k]??v[k[0].toUpperCase()+k.slice(1)]):undefined;
const array=v=>Array.isArray(v)?v:[];
function readConfig(payload){
    const raw=field(payload,'settings');
    if(!objectValue(raw))throw Error('Configuration Collection Completer indisponible ou invalide.');
    const mapping=field(raw,'mapping');
    const settings={
        tmdbToken:'', autoDetectSagas:field(raw,'autoDetectSagas')!==false, minimumSagaMovies:Math.min(20,Math.max(2,Number(field(raw,'minimumSagaMovies'))||2)), stripCollectionKeywords:field(raw,'stripCollectionKeywords')===true, aniList:field(raw,'aniList')!==false, includeSpecials:field(raw,'includeSpecials')===true,
        ignored:array(field(raw,'ignored')), excludedLibraries:array(field(raw,'excludedLibraries')),
        mapping:objectValue(mapping)?mapping:{}, dismissedUniverses:array(field(raw,'dismissedUniverses')),
        universes:array(field(raw,'universes')).filter(objectValue).map(u=>({
            id:field(u,'id'),name:field(u,'name')??'',enabled:field(u,'enabled')!==false,preset:field(u,'preset')===true,
            members:array(field(u,'members')),localCollectionIds:array(field(u,'localCollectionIds')),works:array(field(u,'works')),origin:field(u,'origin')??null
        }))
    };
    return {settings,configured:field(payload,'configured')===true,
        libraries:array(field(payload,'libraries')).filter(objectValue).map(l=>({id:field(l,'id'),name:field(l,'name')??''}))};
}
function readProgress(raw){
    if(!objectValue(raw))return {};
    return {running:field(raw,'running')===true,phase:field(raw,'phase'),done:field(raw,'done'),total:field(raw,'total'),message:field(raw,'message'),resumable:field(raw,'resumable')===true};
}
const refresh=async()=>{const c=readConfig(await api('Config'));const s=await api('State');settings=c.settings;libraries=c.libraries;configured=c.configured;result=field(s,'result')??null;progress=readProgress(field(s,'progress'));q('#ccMessage').textContent='';q('#ccRetry').hidden=true;updateProgress();render();};
const ignored=k=>settings?.ignored?.includes(k);
const excluded=e=>ignored(e.key)||(/^tv:\d+:/.test(e.key)&&ignored(e.key.split(':').slice(0,2).join(':')));
const groups=()=> (result?.groups||[]).filter(g=>!ignored(g.key));
const entries=g=>g.entries.filter(e=>!excluded(e));
const countable=e=>e.type!=='Livre'&&e.type!=='Animé'&&(e.type!=='Spécial'||settings.includeSpecials)&&e.status==='Sorti';
const score=g=>{const xs=entries(g).filter(countable);return {total:xs.length,owned:xs.filter(x=>x.localId).length,missing:xs.filter(x=>!x.localId).length,pct:xs.length?100*xs.filter(x=>x.localId).length/xs.length:null};};
const formatDate=value=>{const m=/^(\d{4})-(\d{2})-(\d{2})/.exec(value||'');return m?m[3]+'/'+m[2]+'/'+m[1]:'';};
const groupList=()=>groups().filter(g=>active==='series'?g.type==='Série':g.type==='Saga');
const entryList=()=>flat().filter(e=>!e.localId&&['À venir','Annoncé','Annulé'].includes(e.status));
const groupTab=()=>active==='collections'||active==='series';
const percent=p=>p===null?'Non calculé':p.toLocaleString('fr-FR',{maximumFractionDigits:1})+' %';
const flat=()=>{const map=new Map();for(const g of groups())for(const e of entries(g)){let x=map.get(e.key);if(!x)map.set(e.key,x={...e,groups:[]});if(e.localId)x.localId=e.localId;x.groups.push(g.title);}return [...map.values()];};
const art=(url)=>{const n=el(url?'img':'div','cc-art');if(url){try{const u=new URL(url);if(u.protocol==='https:'&&['image.tmdb.org','s4.anilist.co','s.anilist.co'].includes(u.hostname)){n.src=u.href;n.loading='lazy';n.alt='';}else n.removeAttribute('src');}catch{}}return n;};
const link=(parent,label,url)=>{const a=el('a',null,label);a.href=url;a.target='_blank';a.rel='noopener noreferrer';parent.append(a);};
// Media Support v1 accepts complete films/series, not individual episodes.
const requestable=e=>!e.localId&&['Sorti','À venir','Annoncé'].includes(e.status)&&/^(movie|tv):[1-9]\d*$/.test(e.key);
let requestSession=null,requestStates=new Map();
function statesForSession(){
 const session=window.ApiClient?.accessToken?.()||null;
 if(requestSession!==session){requestSession=session;requestStates=new Map();}
 return requestStates;
}
const requestLabels={pending:'Envoi en cours…',sent:'Demande envoyée',duplicate:'Déjà demandé',available:'Déjà disponible',conflict:'Déjà demandé ou disponible'};
const requestMissing=async e=>{
 if(!requestable(e))throw Error('Ce contenu ne peut pas faire l’objet d’une demande de film ou de série.');
 const m=/^(movie|tv):([1-9]\d*)$/.exec(e.key),c=window.ApiClient;
 if(!c?.accessToken?.())throw Error('Session Jellyfin indisponible.');
 const parsedYear=/^(\d{4})-/.exec(e.date||'');
 const response=await fetch(c.getUrl('MediaSupport/integration/v1/requests'),{
  method:'POST',headers:{Authorization:'MediaBrowser Token="'+c.accessToken()+'"','Content-Type':'application/json',Accept:'application/json'},
  body:JSON.stringify({kind:m[1],tmdbId:m[2],title:e.title,year:parsedYear?Number(parsedYear[1]):undefined})
 });
 const d=await response.json().catch(()=>({}));
 if(response.status===201&&d.created===true)return 'sent';
 if(response.status===409)return d.code==='duplicate'?'duplicate':d.code==='already_available'?'available':'conflict';
 if(response.status===404)throw Error('Media Support indisponible ou version incompatible.');
 if(response.status===401||response.status===403)throw Error('Session Jellyfin refusée. Vérifiez vos droits dans Media Support.');
 throw Error(d.error||d.message||'Demande Media Support refusée ('+response.status+').');
};
function requestButton(e){
 const b=el('button','cc-small cc-request');b.type='button';b.dataset.requestKey=e.key;
 const update=()=>{const state=statesForSession().get(e.key);const nodes=[b,...(page.querySelectorAll?.('.cc-request')||[])];for(const n of nodes){if(n.dataset.requestKey!==e.key)continue;n.textContent=requestLabels[state]||'Ajouter aux demandes';n.disabled=!!state;}};
 update();
 b.onclick=async()=>{
  const states=statesForSession();if(states.has(e.key))return;
  // For upcoming titles, the explicit button is the only confirmation.
  if(e.status==='Sorti'&&!confirm('Envoyer une demande Media Support pour « '+e.title+' » ?'))return;
  states.set(e.key,'pending');update();
  try{const state=await requestMissing(e);states.set(e.key,state);if(statesForSession()===states)msg(requestLabels[state]+' : '+e.title);}
  catch(err){states.delete(e.key);if(statesForSession()===states)error(err);}
  finally{update();}
 };
 return b;
}
const links=e=>{const x=el('div','cc-links');const m=/^(movie|tv):(\d+)/.exec(e.key);if(m)link(x,'TMDb','https://www.themoviedb.org/'+m[1]+'/'+m[2]);if(/^tt\d+$/.test(e.imdb||''))link(x,'IMDb','https://www.imdb.com/title/'+e.imdb+'/');if(/^\d+$/.test(e.tvdb||''))link(x,'TVDB','https://thetvdb.com/dereferrer/series/'+e.tvdb);if(/^\d+$/.test(e.anidb||''))link(x,'AniDB','https://anidb.net/anime/'+e.anidb);if(/^\d+$/.test(e.aniId||''))link(x,'AniList','https://anilist.co/anime/'+e.aniId);if(e.localId)link(x,'Jellyfin','#/details?id='+encodeURIComponent(e.localId));return x;};
const persist=async()=>{await api('Config','POST',settings);settings.tmdbToken='';configDirty=false;msg('Configuration enregistrée.');};
const ignore=async(key,title)=>{if(!confirm('Ignorer « '+title+' » ?'))return;settings.ignored=[...new Set([...settings.ignored,key])];await persist();render();};
const updateProgress=()=>{q('#ccDate').textContent=result?.date?'Dernière analyse : '+formatDate(result.date):'Aucune analyse disponible';q('#ccAnalyze').disabled=!!progress.running;q('#ccStop').hidden=!progress.running;q('#ccResume').hidden=!!progress.running||!progress.resumable;const p=q('#ccProgress');p.replaceChildren();if(progress.phase)p.append(el('div','cc-muted',progress.phase+(progress.total?' · '+progress.done+' / '+progress.total:'')));if(progress.running){const bar=el('div','cc-bar');const v=el('span');v.style.width=(progress.total?Math.min(100,progress.done*100/progress.total):10)+'%';bar.append(v);p.append(bar);}if(progress.message)p.append(el('div','cc-muted',progress.message));};
let polling=false;const poll=async()=>{if(polling)return;polling=true;try{let was=progress.running;const s=await api('State?progressOnly=true');progress=readProgress(field(s,'progress'));if(was&&!progress.running){const state=await api('State');result=field(state,'result')??null;}updateProgress();if(was&&!progress.running&&!configDirty&&active!=='manage'){render();}}catch(e){error(e);if(e.status===401||e.status===403){clearInterval(timer);timer=null;q('#ccRetry').hidden=false;}}finally{polling=false;}};
const start=async(resume=false)=>{await api('Analyze?resume='+resume,'POST');progress.running=true;await poll();};
q('#ccAnalyze').onclick=()=>start().catch(error);q('#ccResume').onclick=()=>start(true).catch(error);q('#ccStop').onclick=()=>api('Stop','POST').then(poll).catch(error);
const kpi=(title,value)=>{const x=el('div','cc-kpi');x.append(el('span','cc-muted',title),el('strong',null,String(value)));return x;};
const dashboard=()=>{const gs=groups(),es=flat(),eligible=es.filter(countable),scores=gs.filter(g=>g.type!=='Univers animé').map(score).filter(s=>s.pct!==null),missing=es.filter(e=>!e.localId&&e.status==='Sorti'&&e.type!=='Livre');
const stat=el('div','cc-kpis');const items=[['Complétude par contenu',percent(eligible.length?100*eligible.filter(e=>e.localId).length/eligible.length:null)],['Complétude par collection',percent(scores.length?scores.reduce((a,s)=>a+s.pct,0)/scores.length:null)],['Sagas complètes',gs.filter(g=>g.type==='Saga'&&score(g).pct===100).length],['Sagas incomplètes',gs.filter(g=>g.type==='Saga'&&score(g).missing).length],['Séries complètes',gs.filter(g=>g.type==='Série'&&score(g).pct===100).length],['Séries incomplètes',gs.filter(g=>g.type==='Série'&&score(g).missing).length],['Films manquants',missing.filter(e=>e.type==='Film').length],['Saisons manquantes',missingSeasons(es)],['Épisodes manquants',missing.filter(e=>e.type==='Épisode').length],['Spéciaux manquants',missing.filter(e=>e.type==='Spécial').length],['À venir / annoncés',es.filter(e=>['À venir','Annoncé'].includes(e.status)).length],['Ignorés',settings.ignored.length],['À vérifier',(result?.reviews||[]).length+es.filter(e=>e.status==='À vérifier').length]];for(const [title,from,to] of [['Complétude',0,2],['Collections et séries',2,6],['Contenus à retrouver',6,10],['Suivi',10,13]]){const section=el('section','cc-dashboard-section'),grid=el('div','cc-kpis');section.append(el('h3',null,title),grid);items.slice(from,to).forEach(([a,b])=>grid.append(kpi(a,b)));body.append(section);}body.append(el('p','cc-muted','Les indicateurs portent sur les références identifiées. Les univers sont consultables dans leur propre onglet ; AniList est informatif et exclu du calcul global pour éviter les doubles identités.'));
if(!result)body.append(el('p',null,'Renseignez votre jeton TMDb dans Configuration, puis lancez une analyse.'));
};
function missingSeasons(es){const seasons=new Map();es.filter(e=>e.type==='Épisode'&&e.status==='Sorti').forEach(e=>{const k=e.key.split(':e')[0];const a=seasons.get(k)||[];a.push(e);seasons.set(k,a);});return [...seasons.values()].filter(a=>a.length&&a.every(e=>!e.localId)).length;}
const futureSortOptions=[['dateAsc','Date : plus proche'],['dateDesc','Date : plus lointaine'],['nameAsc','Nom : A à Z'],['nameDesc','Nom : Z à A'],['type','Type de média']];
const detailSortOptions=[['episode','Ordre des épisodes'],...futureSortOptions.filter(x=>x[0]!=='type')];
const dateKey=e=>/^\d{4}-\d{2}-\d{2}/.test(e?.date||'')?e.date.slice(0,10):null;
const lexical=(a,b)=>String(a??'').localeCompare(String(b??''),'fr',{numeric:true,sensitivity:'base'});
function compareDates(a,b,descending=false){
 if(!a||!b)return a? -1:b?1:0; // Undated announcements always last.
 return (descending?-1:1)*a.localeCompare(b);
}
function compareEntries(a,b,mode){
 const name=lexical(a.title,b.title)||lexical(a.key,b.key);
 if(mode==='nameAsc')return name;if(mode==='nameDesc')return -name;
 if(mode==='episode')return (a.episode??Number.MAX_SAFE_INTEGER)-(b.episode??Number.MAX_SAFE_INTEGER)||name;
 if(mode==='type')return lexical(a.type,b.type)||name;
 return compareDates(dateKey(a),dateKey(b),mode==='dateDesc')||name;
}
const isSeriesEntry=e=>/^tv:\d+(?::|$)/.test(e.key||'')||e.type==='Série'||e.type==='Épisode'||e.type==='Spécial';
function futureMediaType(e){return isSeriesEntry(e)?'Série':e.type==='Film'?'Film':e.type||'Autre';}
function seasonBuckets(items){
 const buckets=new Map();
 for(const e of items){const n=e.season??null;const bucket=buckets.get(n)||[];bucket.push(e);buckets.set(n,bucket);}
 return [...buckets].sort(([a],[b])=>(a===null?Infinity:a)-(b===null?Infinity:b)).map(([season,items])=>({season,items}));
}
function futureUnits(items,mode){
 const groups=new Map(),units=[];
 for(const e of items){
  const key=/^(tv:\d+):s\d+:e\d+$/.exec(e.key||'')?.[1];
  if(key&&e.season!=null){
   if(!groups.has(key))groups.set(key,{key,title:e.parentTitle||e.groups?.[0]||key,type:'Série',items:[],poster:e.poster});
   groups.get(key).items.push(e);
  }else units.push({key:e.key,title:e.title,type:futureMediaType(e),items:[e],poster:e.poster,single:true});
 }
 units.push(...groups.values());
 for(const u of units){const dates=u.items.map(dateKey).filter(Boolean).sort();u.firstDate=dates[0]||null;u.lastDate=dates.at(-1)||null;}
 return units.sort((a,b)=>{
  const name=lexical(a.title,b.title)||lexical(a.key,b.key);
  if(mode==='nameAsc')return name;if(mode==='nameDesc')return -name;
  if(mode==='type')return lexical(a.type,b.type)||name;
  return compareDates(mode==='dateDesc'?a.lastDate:a.firstDate,mode==='dateDesc'?b.lastDate:b.firstDate,mode==='dateDesc')||name;
 });
}
function sortSelect(options,current,change){
 const select=el('select');select.setAttribute('aria-label','Trier par');
 for(const [v,title] of options){const o=el('option',null,title);o.value=v;select.append(o);}
 select.value=current;select.onchange=()=>change(select.value);return select;
}
const seasonTitle=season=>season===null?'Autres œuvres':season===0?'Épisodes spéciaux':'Saison '+season;
function futureCard(u){
 if(u.single)return entryRow(u.items[0]);
 const card=el('section','cc-panel cc-future-series'),head=el('div','cc-future-head'),text=el('div','cc-grow');
 text.append(el('h3',null,u.title),el('div','cc-muted',u.items.length+' épisode(s) · '+(u.firstDate?'Prochaine date : '+formatDate(u.firstDate):'Date non annoncée')));
 head.append(art(u.poster),text);card.append(head);
 for(const {season,items} of seasonBuckets(u.items)){
  const d=el('details','cc-future-season'),summary=el('summary',null,seasonTitle(season)+' · '+items.length+' épisode(s)');
  const rows=el('div');d.append(summary,rows);card.append(d);
  let loaded=false;const renderRows=()=>{if(!loaded&&d.open){loaded=true;managePage(rows,[...items].sort((a,b)=>compareEntries(a,b,futureSort)),e=>entryRow(e,true));}};
  d.open=items.length<=8;d.addEventListener('toggle',renderRows);renderRows();
 }
 return card;
}
const filters=(withComplete=false)=>{
 const f=el('div','cc-filters'),input=el('input');input.placeholder='Rechercher…';input.value=search;input.oninput=()=>{search=input.value;offset=0;renderListOnly();};f.append(input);
 if(active==='future')body.append(el('p','cc-muted','Les films et séries à venir ou annoncés peuvent être ajoutés aux demandes Media Support en un clic. Les épisodes individuels ne sont pas pris en charge par son API.'));
 const source=groupTab()?groupList():entryList(),types=[...new Set(source.map(x=>active==='future'?futureMediaType(x):x.type))].sort();
 if(types.length>1){const t=el('select');for(const [v,n] of [['all','Tous les types'],...types.map(t=>[t,t])]){const o=el('option',null,n);o.value=v;t.append(o);}t.value=type;t.onchange=()=>{type=t.value;offset=0;renderListOnly();};f.append(t);}else type='all';
 if(active==='future'&&source.length>1)f.append(sortSelect(futureSortOptions,futureSort,v=>{futureSort=v;offset=0;renderListOnly();}));
 if(groupTab()&&source.length>1){const so=el('select');for(const [v,n] of [['completeness','Complétude'],['name','Nom'],['missing','Nombre de manquants']]){const o=el('option',null,n);o.value=v;so.append(o);}so.value=sort;so.onchange=()=>{sort=so.value;offset=0;renderListOnly();};f.append(so);}
 if(withComplete){const l=el('label'),c=el('input');c.type='checkbox';c.checked=showComplete;c.onchange=()=>{showComplete=c.checked;offset=0;renderListOnly();};l.append(c,' Afficher les complètes');f.append(l);}body.append(f,el('div','cc-list'));
};
const listTarget=()=>body.querySelector('.cc-list')||body;
function match(txt){return txt.toLocaleLowerCase('fr').includes(search.toLocaleLowerCase('fr'));}
function paginate(list,parent,renderItem){const pageSize=48;offset=Math.min(offset,Math.max(0,Math.floor((list.length-1)/pageSize)*pageSize));for(const item of list.slice(offset,offset+pageSize))renderItem(item);if(!list.length)parent.append(el('p','cc-muted','Aucun résultat.'));const nav=el('div','cc-pagination');if(list.length>pageSize){const prev=button('Précédent',()=>{offset-=pageSize;renderListOnly()});prev.disabled=offset===0;const next=button('Suivant',()=>{offset+=pageSize;renderListOnly()});next.disabled=offset+pageSize>=list.length;nav.append(prev,el('span',null,(offset+1)+'–'+Math.min(offset+pageSize,list.length)+' / '+list.length),next);parent.append(nav);}}
function renderListOnly(){const target=listTarget();target.replaceChildren();if(groupTab()){let list=groupList().filter(g=>(showComplete||score(g).pct!==100)&&(type==='all'||g.type===type)&&match(g.title));list.sort((a,b)=>sort==='name'?a.title.localeCompare(b.title,'fr'):sort==='missing'?score(b).missing-score(a).missing:(score(a).pct??101)-(score(b).pct??101));const grid=el('div','cc-grid');target.append(grid);paginate(list,grid,g=>grid.append(groupCard(g)));}else{let list=entryList().filter(e=>(type==='all'||(active==='future'?futureMediaType(e):e.type)===type)&&match(e.title+' '+e.groups.join(' ')+' '+(e.parentTitle||'')+(e.season!=null?' Saison '+e.season:'')));if(active==='future'){paginate(futureUnits(list,futureSort),target,u=>target.append(futureCard(u)));}else{list.sort((a,b)=>lexical(a.title,b.title));paginate(list,target,e=>target.append(entryRow(e)));}}}
const groupCard=g=>{const a=el('div','cc-group'),d=el('div','cc-grow'),s=score(g);a.append(art(g.poster),d);d.append(el('h3',null,g.title),el('div','cc-muted',g.type+(g.partial?' · Référence partielle':'')),el('strong',null,percent(s.pct)));const bar=el('div','cc-bar'),v=el('span');v.style.width=(s.pct||0)+'%';bar.append(v);d.append(bar,el('div',s.missing?'cc-bad':'cc-muted',s.owned+' / '+s.total+' · '+s.missing+' manquant(s)'),button('Détails',()=>{detail=g.key;render();}));return a;};
const entryRow=(e,compact=false)=>{const r=el('div','cc-line'),d=el('div','cc-grow');if(!compact)r.append(art(e.poster));r.append(d);let season=e.season!==null&&e.season!==undefined?(compact?'Épisode '+(e.episode??'?')+' · ':'Saison '+e.season+' - Épisode '+e.episode+' · '):'';d.append(el('strong',null,e.title),el('div','cc-muted',season+(!compact&&e.parentTitle?e.parentTitle+' · ':'')+(!compact?e.type:'')+(e.date?(compact?'':' · ')+formatDate(e.date):'')+(compact&&!e.date?'Date non annoncée':'')),el('div',e.localId?'cc-ok':'cc-bad',e.localId?'Possédé':e.status==='Sorti'?'Manquant':e.status));if(!compact&&e.groups)d.append(el('div','cc-muted',e.groups.join(' · ')));d.append(links(e));if(requestable(e))d.append(requestButton(e));r.append(button('Ignorer',()=>ignore(e.key,e.title)));return r;};
const details=g=>{
 body.append(button(active==='series'?'Retour aux séries':'Retour aux collections',()=>{detail=null;render()}),el('h2',null,g.title),button('Ignorer '+g.type.toLowerCase(),()=>ignore(g.key,g.title)));
 if(g.partial)body.append(el('p','cc-bad','Référence partielle : le catalogue peut ne pas être exhaustif.'));
 const all=entries(g),missing=all.filter(e=>e.status==='Sorti'&&!e.localId),toggle=el('input'),l=el('label'),target=el('div'),tools=el('div','cc-actions');
 let detailSort=g.type==='Série'?'episode':'dateAsc';
 toggle.type='checkbox';l.append(toggle,' Afficher uniquement les manquants ('+missing.length+')');tools.append(l);
 if(all.length>1)tools.append(sortSelect(g.type==='Série'?detailSortOptions:futureSortOptions.filter(x=>x[0]!=='type'),detailSort,v=>{detailSort=v;draw();}));body.append(tools,target);
 function draw(){
  target.replaceChildren();const buckets=seasonBuckets(toggle.checked?missing:all);
  for(const {season,items:es} of buckets){
   const d=el('details','cc-panel'),m=es.filter(e=>e.status==='Sorti'&&!e.localId).length,eligible=es.filter(e=>e.status==='Sorti');
   d.append(el('summary',null,seasonTitle(season)+' · '+m+' manquant(s)'+(!toggle.checked&&m&&eligible.every(e=>!e.localId)?' · entièrement manquant':'')));
   const rows=el('div');d.append(rows);target.append(d);
   let loaded=false;const addRows=()=>{if(!loaded&&d.open){loaded=true;managePage(rows,[...es].sort((a,b)=>compareEntries(a,b,detailSort)),e=>entryRow(e,season!==null));}};
   d.open=buckets.length===1||toggle.checked;d.addEventListener('toggle',addRows);addRows();
  }
  if(!buckets.length)target.append(el('p','cc-muted','Aucun contenu correspondant.'));
 }
 toggle.onchange=draw;draw();
};
const ignoredView=()=>{const entriesAll=(result?.groups||[]).flatMap(g=>g.entries);for(const key of settings.ignored){const n=(result?.groups||[]).find(g=>g.key===key)?.title||entriesAll.find(e=>e.key===key)?.title||key;const row=el('div','cc-line');row.append(el('div','cc-grow',n),button('Réintégrer',async()=>{settings.ignored=settings.ignored.filter(k=>k!==key);await persist();render();}));body.append(row);}if(!settings.ignored.length)body.append(el('p','cc-muted','Aucun élément ignoré.'));};
const review=()=>{for(const r of result?.reviews||[]){const row=el('div','cc-line'),d=el('div','cc-grow');d.append(el('strong',null,r.title),el('div','cc-muted',r.reason));row.append(d);if(r.localId){const inp=el('input');inp.placeholder='movie:123 ou tv:123';inp.value=settings.mapping[r.localId]||'';row.append(inp,button('Associer',async()=>{if(!/^(movie|tv):[1-9]\d*$/.test(inp.value))throw Error('Identifiant invalide.');settings.mapping[r.localId]=inp.value;await persist();}));}body.append(row);}filters();renderListOnly();};
const label=(parent,title,control)=>{const l=el('label');l.append(el('div',null,title),control);parent.append(l);};
function config(){const box=el('div','cc-panel');const token=el('input');token.type='password';token.placeholder=configured?'Jeton enregistré (laisser vide pour le conserver)':'Jeton de lecture API TMDb (Bearer)';token.oninput=()=>{settings.tmdbToken=token.value;configDirty=true;};label(box,'TMDb',token);box.append(button('Tester TMDb',async()=>msg((await api('Test','POST',{token:token.value})).message)),button('Effacer le jeton',async()=>{settings.tmdbToken='__CLEAR__';await persist();configured=false;render();}));const ani=el('input');ani.type='checkbox';ani.checked=settings.aniList;ani.onchange=()=>{settings.aniList=ani.checked;configDirty=true;};label(box,'Activer AniList (identifiants AniList ou MAL nécessaires)',ani);const sp=el('input');sp.type='checkbox';sp.checked=settings.includeSpecials;sp.onchange=()=>{settings.includeSpecials=sp.checked;configDirty=true;};label(box,'Inclure les épisodes spéciaux dans le pourcentage',sp);box.append(el('h3',null,'Collections officielles TMDb'));const auto=el('input');auto.type='checkbox';auto.checked=settings.autoDetectSagas;auto.onchange=()=>{settings.autoDetectSagas=auto.checked;configDirty=true;};label(box,'Détecter les nouveaux films en arrière-plan (analyse locale uniquement)',auto);const min=el('input');min.type='number';min.min=2;min.max=20;min.value=settings.minimumSagaMovies;min.onchange=()=>{settings.minimumSagaMovies=Math.min(20,Math.max(2,Number(min.value)||2));min.value=settings.minimumSagaMovies;configDirty=true;};label(box,'Nombre minimum de films distincts pour proposer une nouvelle saga',min);const strip=el('input');strip.type='checkbox';strip.checked=settings.stripCollectionKeywords;strip.onchange=()=>{settings.stripCollectionKeywords=strip.checked;configDirty=true;};label(box,'Retirer les suffixes Collection / Saga des nouveaux noms proposés',strip);box.append(el('h3',null,'Bibliothèques à analyser'));for(const l of libraries){const ch=el('input');ch.type='checkbox';ch.checked=!settings.excludedLibraries.includes(l.id);ch.onchange=()=>{settings.excludedLibraries=ch.checked?settings.excludedLibraries.filter(i=>i!==l.id):[...settings.excludedLibraries,l.id];configDirty=true;};label(box,l.name,ch);}box.append(button('Enregistrer',async()=>{await persist();await refresh()}));body.append(box);
const backup=el('div','cc-panel');backup.append(el('h3',null,'Import / export'),button('Exporter la configuration JSON',()=>download('collection-completer-config.json',JSON.stringify({...settings,tmdbToken:''},null,2),'application/json')),button('Exporter les manquants CSV',()=>{const csv=[['Titre','Type','Date','Statut','Collections'],...flat().filter(e=>!e.localId&&e.status==='Sorti').map(e=>[e.title,e.type,formatDate(e.date),e.status,e.groups.join(' | ')])].map(r=>r.map(v=>'"'+String(v??'').replace(/^[=+@-]/,"'$&").replaceAll('"','""')+'"').join(';')).join('\r\n');download('collection-completer-manquants.csv','\uFEFF'+csv,'text/csv');}));const file=el('input');file.type='file';file.accept='.json,application/json';backup.append(file,button('Importer',async()=>{if(!file.files[0])throw Error('Sélectionnez un fichier.');const data=JSON.parse(await file.files[0].text());if(!Array.isArray(data.universes)||!Array.isArray(data.ignored)||!Array.isArray(data.excludedLibraries))throw Error('Fichier invalide.');if(!confirm('Remplacer la configuration et les exclusions ?'))return;settings=readConfig({settings:{...data,universes:data.universes.filter(u=>!u.preset)}}).settings;await persist();await refresh();}));body.append(backup);};
function download(name,data,mime){const url=URL.createObjectURL(new Blob([data],{type:mime}));const a=el('a');a.href=url;a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(url),1500);}
const universeTypes=['Film','Série','Livre','Animé','Autre'];
const universeLabels={Film:'Films',Série:'Séries',Livre:'Livres',Animé:'Animés',Autre:'Autres'};
const universeState=w=>w.localId?'Possédé':w.status==='Sorti'?'Manquant':w.status==='À venir'||w.status==='Annoncé'?'À venir':w.status==='Annulé'?'Annulé':'À vérifier';
const universeCounts=works=>({owned:works.filter(w=>w.localId).length,missing:works.filter(w=>!w.localId&&w.status==='Sorti').length,other:works.filter(w=>!w.localId&&w.status!=='Sorti').length});
let universeEpoch=0;
function universes(){
 const epoch=++universeEpoch,target=el('div');body.append(target);
 const load=async()=>{target.replaceChildren(el('p','cc-muted','Chargement des univers…'));const data=await api('Universes');if(active!=='universes'||epoch!==universeEpoch)return;universeList(target,data);};
 load().catch(e=>{if(active==='universes'&&epoch===universeEpoch)target.replaceChildren(el('p','cc-bad',e.message),button('Réessayer',load));});
}
async function saveUniverses(next,dismissed=settings.dismissedUniverses){
 if(progress.running)throw Error('Attendez la fin de l’analyse.');
 const copy={...settings,universes:next,dismissedUniverses:dismissed};
 await api('Config','POST',copy);settings=readConfig(await api('Config')).settings;configDirty=false;msg('Univers enregistrés. Aucune modification dans Jellyfin.');
}
function universeList(target,data){
 target.replaceChildren();
 const actions=el('div','cc-actions');actions.append(button('Créer un univers',()=>universeEditor(target,{id:crypto.randomUUID(),name:'',enabled:true,preset:false,members:[],localCollectionIds:[],works:[],origin:null},[])));
 if(settings.dismissedUniverses.length)actions.append(button('Réafficher les propositions écartées',async()=>{await saveUniverses(settings.universes,[]);render();}));target.append(actions);
 if(!data.hasCatalogue)target.append(el('p','cc-muted','Lancez une nouvelle analyse pour détecter les univers et remplir le catalogue de médias. Aucun univers prédéfini n’est imposé.'));
 else target.append(el('p','cc-muted','Dernier catalogue : '+formatDate(data.date)+'. Les références sont éditables et non exhaustives.'));
 const filter=el('input');filter.placeholder='Rechercher un univers';const output=el('div');target.append(filter,output);
 function draw(){
  output.replaceChildren();const matchName=n=>n.toLocaleLowerCase().includes(filter.value.toLocaleLowerCase());
  const known=array(data.universes).filter(u=>matchName(u.definition.name)),suggestions=array(data.suggestions).filter(u=>matchName(u.name));
  output.append(el('h3',null,'Mes univers ('+known.length+')'));if(!known.length)output.append(el('p','cc-muted','Aucun univers validé.'));
  const grid=el('div','cc-grid');output.append(grid);
  managePage(grid,known,u=>universeCard(u.definition.name,u.works,u.definition.enabled?'':'Désactivé',()=>universeDetails(target,u),null,()=>generateUniverse(target,u)));
  output.append(el('h3',null,'Propositions à valider ('+suggestions.length+')'));
  if(!suggestions.length)output.append(el('p','cc-muted','Aucune proposition disponible.'));
  const proposed=el('div','cc-grid');output.append(proposed);
  managePage(proposed,suggestions,p=>universeCard(p.name,p.works,p.reason,()=>universeEditor(target,{id:crypto.randomUUID(),name:p.name,enabled:true,preset:false,members:[],localCollectionIds:[],works:[],origin:p.id},p.works),async()=>{
   if(!confirm('Écarter cette proposition ?'))return;await saveUniverses(settings.universes,[...settings.dismissedUniverses,p.id]);render();
  }));
 }filter.oninput=draw;draw();
}
function universeCard(name,works,note,open,discard,generate){
 const card=el('div','cc-group'),d=el('div','cc-grow'),c=universeCounts(works);
 card.append(art(works.find(w=>w.poster)?.poster),d);
 d.append(el('h3',null,name),el('div','cc-muted',[...new Set(works.map(w=>universeLabels[w.type]||w.type))].join(' · ')),el('div',null,c.owned+' possédé(s) · '+c.missing+' manquant(s)'+(c.other?' · '+c.other+' autre(s)':'')));
 if(note)d.append(el('div','cc-muted',note));
 d.append(button(discard?'Relire la proposition':'Ouvrir',open));if(discard)d.append(button('Écarter',discard));if(generate)d.append(button('Générer la collection',generate,'raised button-submit'));return card;
}
function universeWorkRow(w){
 const row=el('div','cc-line'),d=el('div','cc-grow');row.append(art(w.poster),d);d.append(el('strong',null,w.title),el('div',w.localId?'cc-ok':w.status==='Sorti'?'cc-bad':'cc-muted',universeState(w)+(w.date?' · '+formatDate(w.date):'')+(w.source?' · '+w.source:'')));
 d.append(links(w));if(w.localId)link(d,'Ouvrir dans Jellyfin','#/details?id='+encodeURIComponent(w.localId));else if(requestable(w))d.append(requestButton(w));return row;
}
async function generateUniverse(target,u){
 const definition=u.definition;
 if(!definition.enabled)throw Error('Activez cet univers dans Modifier.');
 if(universeCounts(u.works).owned<2)throw Error('Deux médias possédés sont nécessaires pour générer une collection.');
 const p=(await api('Manage/Proposals?view=proposals&key='+encodeURIComponent('universe:'+definition.id))).proposals.find(p=>p.key==='universe:'+definition.id);
 if(!p)throw Error('Proposition indisponible ou exclue.');
 if(p.action==='insufficient')throw Error('Deux médias locaux admissibles minimum.');
 // No native write: open the review, then preview and explicitly confirm.
 reviewCollection(target,p);
}
function universeDetails(target,u){
 const definition=u.definition,works=u.works,c=universeCounts(works);
 target.replaceChildren(button('Retour aux univers',()=>render()),el('h2',null,definition.name),el('p','cc-muted','Référence éditable et non exhaustive. Les séries sont comptées comme œuvres, pas comme épisodes.'));
 const stats=el('div','cc-kpis');stats.append(kpi('Possédés',c.owned),kpi('Manquants',c.missing),kpi('À venir / à vérifier',c.other));target.append(stats);
 const actions=el('div','cc-actions');actions.append(button('Modifier',()=>universeEditor(target,definition,works)));
 actions.append(button('Générer la collection',()=>generateUniverse(target,u),'raised button-submit'));
 actions.append(button('Retirer cet univers',async()=>{if(!confirm('Retirer uniquement la fiche de cet univers ? Les collections Jellyfin restent intactes.'))return;await saveUniverses(settings.universes.filter(x=>x.id!==definition.id),definition.origin?[...settings.dismissedUniverses,definition.origin]:settings.dismissedUniverses);render();}));target.append(actions);
 const filter=el('select');for(const [v,t] of [['all','Tous les contenus'],['Possédé','Possédés'],['Manquant','Manquants'],['other','À venir / à vérifier']]){const o=el('option',null,t);o.value=v;filter.append(o);}const list=el('div');target.append(filter,list);
 function draw(){list.replaceChildren();for(const type of universeTypes){const xs=works.filter(w=>w.type===type&&(filter.value==='all'||filter.value===universeState(w)||filter.value==='other'&&!['Possédé','Manquant'].includes(universeState(w))));if(!xs.length)continue;const d=el('details','cc-panel');d.open=true;d.append(el('summary',null,universeLabels[type]+' ('+xs.length+')'));const items=el('div');d.append(items);managePage(items,xs,universeWorkRow);list.append(d);}if(!list.children.length)list.append(el('p','cc-muted','Aucun contenu correspondant.'));}filter.onchange=draw;draw();
}
function universeEditor(target,definition,initial){
 const works=new Map(initial.map(w=>[w.key,{...w}]));
 target.replaceChildren(button('Annuler',()=>render()),el('h2',null,definition.origin?'Relire l’univers':'Modifier ou créer un univers'),el('p','cc-muted','Choisissez les œuvres de référence. Enregistrer cet univers ne crée ni ne modifie une collection Jellyfin.'));
 const name=el('input');name.value=definition.name;name.maxLength=120;label(target,'Nom',name);
 const enabled=el('input');enabled.type='checkbox';enabled.checked=definition.enabled;label(target,'Actif pour les propositions Jellyfin',enabled);
 const selected=el('div','cc-panel'),count=el('h3'),list=el('div'),selectionFilter=el('input');selectionFilter.placeholder='Filtrer les œuvres sélectionnées';selected.append(count,selectionFilter,list);target.append(selected);
 function draw(){
  count.textContent='Œuvres retenues ('+works.size+')';list.replaceChildren();
  const found=[...works.values()].filter(w=>w.title.toLowerCase().includes(selectionFilter.value.toLowerCase()));
  managePage(list,found,w=>{const r=el('div','cc-line');r.append(el('div','cc-grow',w.title+' · '+w.type+' · '+universeState(w)),button('Retirer',()=>{works.delete(w.key);draw();}));return r;});
 }selectionFilter.oninput=draw;draw();
 const panel=el('div','cc-panel'),search=el('input'),remote=el('input'),results=el('div');search.placeholder='Ex. Harry Potter';remote.type='checkbox';
 panel.append(el('h3',null,'Ajouter depuis le catalogue'));label(panel,'Titre',search);label(panel,'Rechercher aussi sur TMDb',remote);
 panel.append(button('Rechercher',async()=>{if(search.value.trim().length<2)throw Error('Deux caractères minimum.');results.replaceChildren(el('p','cc-muted','Recherche…'));try{
  const found=await api('Universes/Search?search='+encodeURIComponent(search.value.trim())+'&remote='+remote.checked);results.replaceChildren();if(!found.length)results.append(el('p','cc-muted','Aucun résultat.'));
  managePage(results,found,w=>{const r=el('div','cc-line'),add=button('Ajouter',()=>{if(works.size>=1000&&!works.has(w.key))throw Error('Limite de 1 000 œuvres.');works.set(w.key,w);draw();add.textContent='Ajouté';});r.append(el('div','cc-grow',w.title+' · '+w.type+' · '+universeState(w)),add);return r;});
 }catch(e){results.replaceChildren(el('p','cc-bad',e.message));throw e;}}),results);target.append(panel);
 const manual=el('details','cc-panel'),title=el('input'),type=el('select'),status=el('select');title.maxLength=500;
 for(const t of universeTypes){const o=el('option',null,t);o.value=t;type.append(o);}for(const t of ['Sorti','À venir','À vérifier']){const o=el('option',null,t);o.value=t;status.append(o);}
 manual.append(el('summary',null,'Ajouter une référence manuellement (livre, autre œuvre…)'));label(manual,'Titre',title);label(manual,'Type',type);label(manual,'Statut déclaré',status);
 manual.append(button('Ajouter la référence',()=>{if(!title.value.trim())throw Error('Titre requis.');if(works.size>=1000)throw Error('Limite de 1 000 œuvres.');const key='manual:'+crypto.randomUUID();works.set(key,{key,title:title.value.trim(),type:type.value,status:status.value,source:'Manuel'});title.value='';draw();}));target.append(manual);
 target.append(button('Enregistrer l’univers',async()=>{
   if(!name.value.trim()||!works.size)throw Error('Un nom et au moins une œuvre sont nécessaires.');
   if(!confirm('Enregistrer cet univers et les œuvres sélectionnées ? Aucune modification Jellyfin.'))return;
   const next={...definition,name:name.value.trim(),enabled:enabled.checked,preset:false,members:[],localCollectionIds:[],works:[...works.values()]};
   await saveUniverses([...settings.universes.filter(u=>u.id!==next.id),next]);render();
 },'raised button-submit'));
}
let managementData=null, managementMode='home', themeResult=null, manageEpoch=0;
const actionLabel={create:'Créer',update:'Compléter / corriger',same:'Conforme',choose:'Choisir la collection',insufficient:'Moins de 2 médias'};
const managementSections=[['proposals','À créer ou compléter','Sagas officielles, univers validés et thèmes enregistrés.'],['existing','Mes collections','Modifier les collections déjà présentes dans Jellyfin.'],['theme','Thèmes','Retrouver ou créer une collection par thème.'],['history','Historique','Consulter et annuler les modifications, gérer les exclusions.']];
function manage(){
 const epoch=++manageEpoch,target=el('div','cc-management');body.append(target);
 if(managementMode==='home'){
  target.append(el('h2',null,'Gestion des collections'));const grid=el('div','cc-manage-grid');
  for(const [id,title,desc] of managementSections){const b=button('',()=>{managementMode=id;render();},'cc-task');b.append(el('strong',null,title),el('span','cc-muted',desc),el('span','cc-task-open','Ouvrir'));grid.append(b);}
  target.append(grid,el('p','cc-muted','Les modifications sont toujours prévisualisées et confirmées avant application.'));return;
 }
 const current=managementSections.find(x=>x[0]===managementMode);
 target.append(button('‹ Gestion des collections',()=>{managementMode='home';render();}),el('h2',null,current?.[1]||'Gestion'));
 const content=el('div');target.append(content);
 if(managementMode==='proposals'){proposalsView(content);return;}
 if(managementMode==='existing'){existingView(content);return;}
 const reload=async()=>{content.replaceChildren(el('p','cc-muted','Chargement…'));const data=await api(managementMode==='theme'?'Manage/ThemeDashboard':'Manage/Proposals?view=history');if(active!=='manage'||epoch!==manageEpoch)return;managementData=data;content.replaceChildren();if(managementMode==='theme')themeView(content);else historyView(content);};
 reload().catch(e=>{if(epoch===manageEpoch)content.replaceChildren(el('p','cc-bad',e.message),button('Réessayer',reload));});
}
function managePage(target,items,renderRow){
 let count=0;const next=button('Afficher plus',()=>draw());
 function draw(){next.remove();for(const item of items.slice(count,count+40))target.append(renderRow(item));count+=40;if(count<items.length)target.append(next);}
 draw();
}
function paginationBar(info,offset,limit,total,load){
 info.replaceChildren();if(!total){info.append(el('span','cc-muted','0 résultat'));return;}
 info.append(el('span','cc-muted',(offset+1)+'–'+Math.min(offset+limit,total)+' sur '+total));
 if(offset>0)info.append(button('Précédent',()=>load(Math.max(0,offset-limit))));
 if(offset+limit<total)info.append(button('Suivant',()=>load(offset+limit)));
}
async function loadProposal(key){
 const data=await api('Manage/Proposals?view=proposals&key='+encodeURIComponent(key));
 const p=data.proposals.find(p=>p.key===key);if(!p)throw Error('Proposition indisponible. Actualisez la liste.');return p;
}
function collectionArt(p){
 if(p.poster)return art(p.poster);
 const id=p.artworkId||p.id;if(!id||!/^[-a-f0-9]{32,36}$/i.test(id))return art(null);
 const img=el('img','cc-art');img.alt='';img.loading='lazy';img.src=window.ApiClient.getUrl('Items/'+encodeURIComponent(id)+'/Images/Primary?maxWidth=160&quality=85');img.onerror=()=>img.replaceWith(art(null));return img;
}
function proposalsView(target){
 const controls=el('div','cc-actions'),filter=el('input'),filters=el('div','cc-filter-grid'),list=el('div','cc-results'),info=el('div','cc-pagination');
 filter.placeholder='Rechercher une collection';let category='action',offset=0,epoch=0,batchMode=false,countData=null;const selected=new Map(),limit=30;
 const batch=button('Relire la sélection',async()=>{
   const plans=[],errors=[];if(!selected.size)return;
   for(const [key,name] of selected){try{const p=await loadProposal(key);if(!['create','update'].includes(p.action))throw Error('Proposition modifiée ou à examiner individuellement.');
     plans.push(await api('Manage/Preview','POST',{key:p.key,name:p.name,selected:p.suggested.map(m=>m.id),removed:[],confirmRemoval:false,targetId:p.targetId??null}));}catch(e){errors.push(name+' : '+e.message);}}
   showBatch(target,plans,errors);
 },'raised button-submit');batch.hidden=true;
 const mode=button('Sélection groupée',()=>{batchMode=!batchMode;selected.clear();batch.hidden=!batchMode;mode.textContent=batchMode?'Quitter la sélection':'Sélection groupée';load(offset);});
 function updateBatch(){batch.disabled=!selected.size;batch.textContent='Relire la sélection ('+selected.size+')';}
 function drawFilters(){
  filters.replaceChildren();const c=countData||{};
  for(const [id,title,n] of [['action','À traiter',(c.create??0)+(c.complete??0)+(c.review??0)],['create','À créer',c.create],['complete','À compléter',c.complete],['review','À examiner',c.review],['other','Sans action',c.other]]){
   const b=button(title+(countData?' · '+(n??0):''),()=>{category=id;selected.clear();load(0);},'cc-filter'+(category===id?' active':''));filters.append(b);}
 }
 async function load(next=0,force=false){
  const e=++epoch;offset=next;list.replaceChildren(el('p','cc-muted','Chargement des suggestions…'));info.replaceChildren();drawFilters();
  try{
   const data=await api('Manage/Overview?category='+category+'&search='+encodeURIComponent(filter.value.trim())+'&offset='+offset+'&limit='+limit+'&refresh='+force);
   if(e!==epoch)return;countData=data.counts;drawFilters();list.replaceChildren();
   if(!data.items.length)list.append(el('div','cc-empty','Aucune suggestion dans cette catégorie.'));
   for(const p of data.items){
    const row=el('div','cc-result'),d=el('div','cc-grow'),label=p.category==='create'?'Créer':p.category==='complete'?'Compléter':p.category==='review'?'Examiner':'Ouvrir';
    if(batchMode&&['create','complete'].includes(p.category)){const c=el('input');c.type='checkbox';c.checked=selected.has(p.key);c.setAttribute('aria-label','Sélectionner '+p.name);c.onchange=()=>{if(c.checked&&selected.size>=20){c.checked=false;error(Error('20 propositions maximum.'));return;}c.checked?selected.set(p.key,p.name):selected.delete(p.key);updateBatch();};row.append(c);}
    d.append(el('strong',null,p.name),el('div','cc-source',p.source||'Référence'),el('div','cc-muted',p.owned+' média(s) possédé(s)'+(p.referenceTotal!=null?' · '+p.referenceTotal+' référence(s) sortie(s)':' · référence non exhaustive')),el('div','cc-diff',p.additions+' à ajouter à la collection · '+p.existing+' déjà dans la collection'));
    if(p.category==='review')d.append(el('div','cc-bad',[p.action==='choose'?'Collection cible à choisir':'',p.duplicates?p.duplicates+' correspondance(s) possible(s)':'',p.extras?p.extras+' média(s) à vérifier':''].filter(Boolean).join(' · ')));
    row.append(collectionArt(p),d,button(label,async()=>reviewCollection(target,await loadProposal(p.key)),'cc-primary'));list.append(row);
   }
   updateBatch();paginationBar(info,offset,limit,data.total,load);
  }catch(err){if(epoch===e)list.replaceChildren(el('p','cc-bad',err.message),button('Réessayer',()=>load(offset,true)));}
 }
 controls.append(filter,button('Rechercher',()=>load(0)),button('Actualiser',()=>load(0,true)),mode,batch);filter.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();load(0);}};target.append(el('p','cc-explainer','Les propositions comparent les films possédés des sagas officielles TMDb, les univers validés et les thèmes enregistrés aux collections Jellyfin. Un média manquant dans la médiathèque n’est jamais ajouté à une collection. Aucune modification sans validation.'),filters,controls,list,info);load();
}
function showBatch(target,plans,errors){
 target.replaceChildren(button('Annuler',()=>render()),el('h2',null,'Validation groupée'));
 errors.forEach(e=>target.append(el('div','cc-bad',e)));
 for(const p of plans){const before=new Set(p.before.map(x=>x.id)),adds=p.after.filter(x=>!before.has(x.id)),d=el('details','cc-panel');d.open=true;d.append(el('summary',null,p.name+' · '+(p.targetId?'Modifier':'Créer')+' · '+adds.length+' ajout(s)'));for(const m of adds)d.append(el('div','cc-line',m.name));target.append(d);}
 if(plans.length)target.append(button('Appliquer ces '+plans.length+' proposition(s)',async()=>{
   if(!confirm('Appliquer exactement les propositions affichées ? Aucun retrait de média.'))return;
   const outcomes=[];for(const p of plans){try{await api('Manage/Apply','POST',{token:p.token,confirm:true});outcomes.push([p.name,'Appliquée']);}catch(e){outcomes.push([p.name,e.message]);}}
   target.replaceChildren(el('h2',null,'Résultats'),button('Retour',()=>render()));for(const [name,status] of outcomes)target.append(el('div','cc-line',name+' · '+status));
 },'raised button-submit'));
}
function existingView(target){
 const filter=el('input'),only=el('input'),l=el('label'),media=el('select'),controls=el('div','cc-actions'),list=el('div','cc-results'),info=el('div','cc-pagination');
 for(const [v,t] of [['all','Toutes les collections'],['movie','Films'],['series','Séries'],['mixed','Mixtes'],['other','Autres']]){const o=el('option',null,t);o.value=v;media.append(o);}media.setAttribute('aria-label','Type de collection');let offset=0,epoch=0;const limit=30;
 filter.placeholder='Rechercher une collection';only.type='checkbox';l.append(only,' Anomalies seulement');
 async function load(next=0){
  const n=++epoch;offset=next;list.replaceChildren(el('p','cc-muted','Chargement…'));info.replaceChildren();
  try{const data=await api('Manage/ExistingPage?search='+encodeURIComponent(filter.value.trim())+'&anomalies='+only.checked+'&mediaType='+media.value+'&offset='+offset+'&limit='+limit);if(n!==epoch)return;
   list.replaceChildren();if(!data.items.length)list.append(el('div','cc-empty','Aucune collection correspondante.'));
   for(const b of data.items){const row=el('div','cc-result'),d=el('div','cc-grow');d.append(el('strong',null,b.name),el('div','cc-muted',b.members+' média(s) · '+({movie:'Films',series:'Séries',mixed:'Mixte',other:'Autres'}[b.mediaType]||'')));
    if(b.duplicate)d.append(el('div','cc-bad','Doublon possible'));
    const ops=el('div','cc-actions');link(ops,'Ouvrir','#/details?id='+encodeURIComponent(b.id));ops.append(button('Modifier',async()=>reviewCollection(target,await loadProposal('existing:'+b.id)),'cc-primary'));row.append(collectionArt(b),d,ops);list.append(row);
   }paginationBar(info,offset,limit,data.total,load);
  }catch(err){if(n===epoch)list.replaceChildren(el('p','cc-bad',err.message),button('Réessayer',()=>load(offset)));}
 }
 controls.append(filter,button('Rechercher',()=>load(0)),media,l);media.onchange=()=>load(0);only.onchange=()=>load(0);filter.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();load(0);}};target.append(controls,list,info);load();
}
function historyView(target){
 const statuses={applied:'Appliquée',undone:'Annulée',pending:'En attente', 'failed-review':'Échec à vérifier','undo-pending':'Annulation en cours','undo-failed-review':'Échec de l’annulation à vérifier'};
 target.append(el('h3',null,'Historique'));
 for(const h of managementData.history){const row=el('div','cc-line'),d=el('div','cc-grow');d.append(el('strong',null,h.name),el('div','cc-muted',formatDate(h.date)+' · '+(statuses[h.status]||h.status)+' · '+h.before.length+' → '+h.after.length+' médias'));row.append(d);if(h.status==='applied')row.append(button('Annuler',async()=>{if(!confirm('Annuler cette modification ? Seule la collection est modifiée, jamais les fichiers des médias.'))return;await api('Manage/Undo','POST',{token:h.id,confirm:true});msg('Modification annulée.');render();}));target.append(row);}
 if(!managementData.history.length)target.append(el('p','cc-muted','Aucune modification enregistrée.'));
 target.append(el('h3',null,'Exclusions'));for(const key of managementData.excluded){const r=el('div','cc-line');r.append(el('div','cc-grow',key),button('Réintégrer',async()=>{await api('Manage/Exclude','POST',{key,exclude:false});render();}));target.append(r);}
}
const themePresets=[
 {name:'Noël',terms:'Noël; Christmas; père Noël; Santa Claus; réveillon de Noël',field:'all'},
 {name:'Tim Burton',terms:'Tim Burton',field:'director'},
 {name:'Voyage',terms:'voyage; voyages; road trip; périple; voyageur; travel; journey',field:'all'},
 {name:'Voyage dans le temps',terms:'voyage dans le temps; time travel; boucle temporelle; time loop',field:'all'},
 {name:'Halloween',terms:'Halloween; maison hantée; haunted house; trick or treat',field:'all'},
 {name:'Espace',terms:'espace; vaisseau spatial; space travel; astronaute; astronaut',field:'all'},
 {name:'Pirates',terms:'pirate; pirates; piraterie; piracy',field:'all'},
 {name:'Magie',terms:'magie; magic; sorcellerie; witchcraft; sorcier; wizard',field:'all'}
];
function themeView(target){
 const dashboard=el('div','cc-panel'),savedList=el('div'),form=el('div','cc-panel'),output=el('div'),suggestions=el('div');
 const name=el('input'),terms=el('input'),exclude=el('input'),field=el('select'),mode=el('select'),scope=el('select'),remote=el('input');remote.type='checkbox';
 name.placeholder='Nom de la collection';terms.placeholder='Noël; Christmas';exclude.placeholder='Termes à exclure (séparés par ;)';
 for(const [v,t] of [['all','Tous les champs'],['director','Réalisateur'],['actor','Acteur'],['person','Toutes les personnes'],['tag','Tags'],['genre','Genres'],['studio','Studios'],['text','Titre et synopsis']]){const o=el('option',null,t);o.value=v;field.append(o);}
 for(const [v,t] of [['any','Au moins un critère (OU)'],['all','Tous les critères (ET)']]){const o=el('option',null,t);o.value=v;mode.append(o);}
 for(const [v,t] of [['audiovisual','Films et séries'],['movie','Films'],['tv','Séries'],['book','Livres'],['other','Autres'],['all','Tous les médias']]){const o=el('option',null,t);o.value=v;scope.append(o);}
 let themeKey=null,selectionEpoch=0;
 const set=(q,key=null)=>{form.hidden=false;selectionEpoch++;themeKey=key;name.value=q.name;terms.value=q.terms;field.value=q.field||'all';mode.value=q.matchAll?'all':'any';exclude.value=q.exclude||'';remote.checked=!!q.remote;scope.value=q.mediaType||'audiovisual';output.replaceChildren();};
 const blank={name:'',terms:'',field:'all',mediaType:'audiovisual'};
 function renderSaved(data){
  savedList.replaceChildren();
  if(!array(data.themes).length)savedList.append(el('p','cc-muted','Aucun thème enregistré.'));
  managePage(savedList,array(data.themes),t=>{
   const row=el('div','cc-line'),d=el('div','cc-grow');
   d.append(el('strong',null,t.query.name),el('div','cc-muted',t.count+' média(s)'+(t.date?' · '+formatDate(t.date):'')));
   if(t.newCount)d.append(el('div','cc-ok',t.newCount+' nouvelle(s) correspondance(s) à relire'));
   row.append(d,button('Ouvrir',async()=>{
    set(t.query,t.key);const epoch=selectionEpoch;output.replaceChildren(el('p','cc-muted','Chargement…'));
    try{const r=await api('Manage/ThemeResult?key='+encodeURIComponent(t.key));if(epoch===selectionEpoch)renderResult(r);}catch(e){if(epoch===selectionEpoch)output.replaceChildren(el('p','cc-muted',e.message));}
   }));return row;
  });
 }
 dashboard.append(el('h3',null,'Mes thèmes'),button('Nouveau thème',()=>set(blank)),button('Actualiser les correspondances',async()=>{
  const data=await api('Manage/ThemeRefresh','POST');renderSaved(data);if(themeKey){try{renderResult(await api('Manage/ThemeResult?key='+encodeURIComponent(themeKey)));}catch(e){error(e);}}
 }),savedList);
 renderSaved(managementData);
 dashboard.append(el('h3',null,'Suggestions'),button('Détecter des thèmes dans ma médiathèque',async()=>{
  suggestions.replaceChildren(el('p','cc-muted','Recherche…'));
  try{const found=await api('Manage/ThemeSuggestions');suggestions.replaceChildren();if(!found.length)suggestions.append(el('p','cc-muted','Aucune suggestion.'));
   managePage(suggestions,found,p=>{const r=el('div','cc-line');r.append(el('div','cc-grow',p.query.name+' · '+p.reason+' · '+p.count+' média(s)'),button('Utiliser',()=>set(p.query)));return r;});
  }catch(e){suggestions.replaceChildren(el('p','cc-bad',e.message));throw e;}
 }),suggestions);target.append(dashboard);
 form.append(el('h3',null,'Créer ou modifier un thème'));
 const presets=el('div','cc-actions');for(const q of themePresets)presets.append(button(q.name,()=>set(q)));dashboard.append(presets);
 label(form,'Nom',name);label(form,'Critères (séparer par ;)',terms);label(form,'Champ de recherche',field);label(form,'Type de média',scope);label(form,'Combinaison',mode);label(form,'Exclusions',exclude);label(form,'Rechercher aussi sur TMDb (films/séries, non exhaustif)',remote);
 function renderResult(r){
  const fresh=new Set(array(r.newIds));output.replaceChildren(el('p','cc-muted',r.note),el('h3',null,r.local.length+' médias locaux'+(fresh.size?' · '+fresh.size+' nouveaux':'')));
  output.append(button('Générer la collection',async()=>{
   const p=(await api('Manage/Proposals?view=proposals&key='+encodeURIComponent(r.key))).proposals.find(p=>p.key===r.key);
   if(!p)throw Error('Proposition indisponible ou exclue.');
   reviewCollection(target,p);
  },'raised button-submit'));
  const search=el('input'),only=el('input'),l=el('label'),list=el('div');search.placeholder='Filtrer les résultats';only.type='checkbox';l.append(only,' Nouveaux seulement');output.append(search);if(fresh.size)output.append(l);output.append(list);
  function draw(){list.replaceChildren();const found=r.local.filter(m=>(!only.checked||fresh.has(m.id))&&m.name.toLowerCase().includes(search.value.toLowerCase()));if(!found.length)list.append(el('p','cc-muted','Aucun résultat.'));
  managePage(list,found,m=>{const row=el('div','cc-line'),d=el('div','cc-grow');d.append(el('strong',null,m.name),el('div','cc-muted',m.type+' · Score '+m.score+'/100 · '+m.reason));if(fresh.has(m.id))d.append(el('div','cc-ok','Nouveau'));row.append(d);return row;});}
  search.oninput=draw;only.onchange=draw;draw();
  if(r.missing.length){output.append(el('h3',null,'Suggestions TMDb non trouvées localement'));const missing=el('div');output.append(missing);managePage(missing,r.missing,e=>{const row=el('div','cc-line');row.append(el('div','cc-grow',e.title+' · '+e.type),links(e));if(requestable(e))row.append(requestButton(e));return row;});}
 }
 form.append(button('Rechercher et enregistrer le thème',async()=>{
  if(!name.value.trim()||!terms.value.trim())throw Error('Renseignez le nom et les critères.');
  const epoch=++selectionEpoch;output.replaceChildren(el('p','cc-muted','Recherche en cours…'));
  try{const q={name:name.value,terms:terms.value,field:field.value,mediaType:scope.value,matchAll:mode.value==='all',exclude:exclude.value,remote:remote.checked};
   const r=await api('Manage/Theme'+(themeKey?'?key='+encodeURIComponent(themeKey):''),'POST',q);if(epoch!==selectionEpoch)return;themeKey=r.key;renderResult(r);const d=await api('Manage/ThemeDashboard');if(epoch===selectionEpoch)renderSaved(d);
  }catch(e){if(epoch===selectionEpoch)output.replaceChildren(el('p','cc-bad',e.message));throw e;}
 },'raised button-submit'));target.append(form,output);set(blank);form.hidden=true;
}
function reviewCollection(target,p,createDistinct=false){
 if(p.action==='choose'&&!createDistinct){
  target.replaceChildren(button('Retour',()=>render()),el('h2',null,p.name),el('p','cc-muted',p.note));
  for(const candidate of p.targets||[])target.append(button('Modifier : '+candidate.name,async()=>{
   const q=(await api('Manage/Proposals?view=proposals&key='+encodeURIComponent(p.key)+'&targetId='+encodeURIComponent(candidate.id))).proposals[0];
   if(!q)throw Error('Collection cible indisponible.');reviewCollection(target,q);
  }));
  target.append(button('Créer une autre collection',()=>reviewCollection(target,p,true)),button('Exclure cette proposition',async()=>{if(!confirm('Exclure cette proposition ?'))return;await api('Manage/Exclude','POST',{key:p.key,exclude:true});render();}));return;
 }
 target.replaceChildren(button(active==='universes'?'Retour aux univers':'Retour aux propositions',()=>render()),el('h2',null,(p.targetId?'Modifier : ':'Créer : ')+p.name),el('p','cc-muted','1. Choisir les médias · 2. Vérifier la simulation · 3. Confirmer'));if(p.source)target.append(el('p','cc-source',p.source));
 const panel=el('div','cc-panel'),name=el('input');name.value=p.name;name.disabled=!!p.targetId;label(panel,'Nom de collection',name);
 const chosen=new Set(p.suggested.map(x=>x.id));const removed=new Set();const before=new Map(p.before.map(x=>[x.id,x]));const all=new Map([...p.before,...p.suggested].map(x=>[x.id,x]));
 const list=el('div');let query='';const input=el('input');input.placeholder='Filtrer les médias';input.oninput=()=>{query=input.value.toLowerCase();draw();};
 const count=el('p','cc-muted');const selection=el('div','cc-actions');selection.append(button('Tout sélectionner',()=>{for(const id of all.keys()){chosen.add(id);removed.delete(id);}draw();}),button('Tout désélectionner (ajouts)',()=>{for(const id of all.keys())if(!before.has(id))chosen.delete(id);draw();}));panel.append(input,selection,count,list);
 function updateReviewCount(){count.textContent=[...chosen].filter(id=>!before.has(id)).length+' ajout(s) · '+removed.size+' retrait(s) · '+(before.size-removed.size)+' conservé(s)';}
 function draw(){
  list.replaceChildren();updateReviewCount();
  const matched=[...all.values()].filter(m=>m.name.toLowerCase().includes(query));
  for(const [title,items,open] of [['À ajouter',matched.filter(m=>!before.has(m.id)),true],['Déjà présents',matched.filter(m=>before.has(m.id)),before.size<=8||removed.size>0||!!query]]){
   if(!items.length)continue;const block=el('details','cc-panel');block.open=open;block.append(el('summary',null,title+' ('+items.length+')'));const inner=el('div');block.append(inner);
   managePage(inner,items,m=>{const r=el('label','cc-line'),c=el('input');c.type='checkbox';const held=before.has(m.id);c.checked=held?!removed.has(m.id):chosen.has(m.id);c.onchange=()=>{if(held){if(c.checked)removed.delete(m.id);else removed.add(m.id);}else if(c.checked)chosen.add(m.id);else chosen.delete(m.id);updateReviewCount();};r.append(c,el('span',null,m.name+' · '+m.type+(m.reason?' · '+m.reason:'')));return r;});list.append(block);
  }
 }
 const extra=el('details','cc-panel');extra.append(el('summary',null,'Ajouter un autre média'));const manual=el('input');manual.placeholder='Rechercher un média local à ajouter';const found=el('div');extra.append(manual,button('Rechercher',async()=>{const items=await api('Manage/Find?search='+encodeURIComponent(manual.value));found.replaceChildren();for(const m of items)found.append(button(m.name+' · '+m.type,()=>{all.set(m.id,m);chosen.add(m.id);draw();}));}),found);panel.append(extra);draw();
 panel.append(button('Prévisualiser la modification',async()=>{if(removed.size&&!confirm('Confirmer la proposition de retrait de '+removed.size+' média(s) de la collection ? Aucun fichier ne sera supprimé.'))return;const plan=await api('Manage/Preview','POST',{key:p.key,name:name.value,selected:[...chosen],removed:[...removed],confirmRemoval:removed.size>0,targetId:p.targetId??null});showPlan(target,plan);},'raised button-submit'));target.append(panel);
 if(!p.key.startsWith('existing:')){const options=el('details','cc-panel');options.append(el('summary',null,'Autres actions'));for(const source of p.mergeSources||[])options.append(button('Regrouper : '+source.name,async()=>{const plan=await api('Manage/MergePreview','POST',{key:p.key,sourceId:source.id});showPlan(target,plan,'La collection source est conservée.');}));options.append(button('Exclure cette proposition',async()=>{if(!confirm('Exclure cette proposition ?'))return;await api('Manage/Exclude','POST',{key:p.key,exclude:true});render();}));target.append(options);}
}
function showPlan(target,p,note){
 target.replaceChildren(button('Annuler la simulation',()=>render()),el('h2',null,'Validation : '+p.name));const before=new Set(p.before.map(m=>m.id)),after=new Set(p.after.map(m=>m.id));target.append(el('p',null,p.targetId?'Modifier la collection existante':'Créer une nouvelle collection'));
 if(note)target.append(el('p','cc-muted',note));
 const adds=p.after.filter(m=>!before.has(m.id)),removals=p.before.filter(m=>!after.has(m.id));
 for(const [title,items] of [['Ajouts ('+adds.length+')',adds],['Retraits ('+removals.length+')',removals],['Conservés',p.after.filter(m=>before.has(m.id))]]){const block=el('details','cc-panel');block.open=title.startsWith('Ajouts')||title.startsWith('Retraits');block.append(el('summary',null,title));for(const m of items)block.append(el('div',null,m.name));target.append(block);}
 target.append(button('Appliquer les modifications',async()=>{if(!confirm('Appliquer exactement ces modifications à Jellyfin ?'))return;await api('Manage/Apply','POST',{token:p.token,confirm:true});msg('Collection enregistrée.');render();},'raised button-submit'));
}

function nativeConfig(){
 const box=el('div','cc-panel');box.append(el('h3',null,'Intégration Jellyfin Web'),el('p','cc-muted','Facultative, via Injector. Copiez ce script dans votre configuration Injector. Les liens et références sur les fiches sont accessibles aux administrateurs uniquement. Aucun changement de métadonnée.'));
 const input=el('textarea');input.readOnly=true;input.value="(function(){const s=document.createElement('script');s.src=window.ApiClient.getUrl('CollectionCompleter/NativeScript');document.head.appendChild(s);})();";box.append(input,button('Copier le script',async()=>{await navigator.clipboard.writeText(input.value);msg('Script copié.');}));body.append(box);
}
function render(){if(!settings)return;for(const b of tabs.children)b.classList.toggle('active',b.dataset.tab===active);body.replaceChildren();if(active==='dashboard')dashboard();else if(groupTab()&&detail){const g=groups().find(g=>g.key===detail);if(g)details(g);else{detail=null;render();}}else if(['collections','series','future'].includes(active)){filters(groupTab());renderListOnly();}else if(active==='ignored')ignoredView();else if(active==='review')review();else if(active==='config'){config();nativeConfig();}else if(active==='universes')universes();else if(active==='manage')manage();}
for(const [id,title] of Object.entries(names)){const b=button(title,()=>{active=id;if(id==='manage')managementMode='home';search='';type='all';sort='completeness';offset=0;detail=null;render();},'');b.dataset.tab=id;tabs.append(b);}
let loading=false,visible=true;
async function activate(){
    if(loading)return;
    loading=true;if(timer)clearInterval(timer);timer=null;
    q('#ccAnalyze').disabled=true;q('#ccRetry').hidden=true;
    try{await refresh();if(visible)timer=setInterval(poll,2200);}
    catch(e){error(e);q('#ccAnalyze').disabled=true;q('#ccRetry').hidden=false;}
    finally{loading=false;}
}
q('#ccRetry').onclick=activate;
page.addEventListener('pageshow',()=>{visible=true;activate();});page.addEventListener('pagehide',()=>{visible=false;clearInterval(timer);timer=null;});activate();
})();



