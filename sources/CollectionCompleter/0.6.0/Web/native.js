/* Optional Jellyfin Web integration, deliberately read-only and administrator-only. */
(function(){
'use strict';
if(window.__dragonCollectionCompleterNative)return;window.__dragonCollectionCompleterNative=true;
const client=()=>window.ApiClient;
const get=path=>client().ajax({type:'GET',dataType:'json',url:client().getUrl('CollectionCompleter/'+path)});
const el=(tag,text)=>{const n=document.createElement(tag);if(text!==undefined)n.textContent=text;return n;};
const link=(text,id)=>{const a=el('a',text);a.href='#/details?id='+encodeURIComponent(id);a.style.display='block';a.style.margin='.4em 0';return a;};
const button=(text,action)=>{const b=el('button',text);b.type='button';b.className='raised button-alt';b.onclick=action;return b;};
const visible=n=>!!n&&n.getClientRects().length>0;
let lastRoute='',checkedRoute='',epoch=0,timer=null,loading=false;
function clear(){document.querySelectorAll('[data-cc-native]').forEach(x=>x.remove());}
function panel(root){const n=el('section');n.dataset.ccNative='1';n.style.cssText='padding:1em;margin:1em 0;border:1px solid rgba(128,128,128,.4);border-radius:8px;';root.prepend(n);return n;}
async function authorized(){
 const c=client();if(!c?.accessToken?.()||typeof c.getCurrentUser!=='function')return false;
 try{const u=await c.getCurrentUser();return u?.Policy?.IsAdministrator===true;}catch{return false;}
}
function route(){return location.hash||'';}
function adminLink(){const a=el('a','Ouvrir Collection Completer');a.href='#/configurationpage?name=CollectionCompleter';return a;}
function format(e){return (e.parentTitle?e.parentTitle+' · ':'')+(e.season!=null?'S'+e.season+' E'+e.episode+' · ':'')+e.title+(e.date?' · '+e.date.slice(0,10).split('-').reverse().join('/'):'');}
async function render(){
 if(loading)return;const hash=route();
 if(hash!==lastRoute){epoch++;clear();lastRoute=hash;checkedRoute='';}
 if(checkedRoute===hash)return;
 if(document.querySelector('[data-cc-native]'))return;
 const detail=/^#\/details(?:\.html)?\?/i.test(hash),list=/^#\/(movies|tv|series)(?:\.html)?(?:\?|$)/i.test(hash);
 if(!detail&&!list)return;
 const root=[...document.querySelectorAll(detail?'.itemDetailPage .detailPageContent,.itemDetailPage .detailPagePrimaryContainer':'.libraryPage .pageTabContent,.libraryPage .content-primary,.libraryPage')].find(visible);
 if(!root)return;
 const thisEpoch=epoch;loading=true;
 try{
 if(!await authorized()||thisEpoch!==epoch||route()!==hash){if(route()===hash)checkedRoute=hash;return;}
 if(detail){
  const id=new URLSearchParams(hash.split('?')[1]).get('id');if(!id||!/^([a-f0-9]{32}|[a-f0-9-]{36})$/i.test(id))return;
  const data=await get('Native/Details?id='+encodeURIComponent(id));if(thisEpoch!==epoch||route()!==hash||!visible(root))return;
  if(!data.hasReference&&!data.collections.length){checkedRoute=hash;return;}
  const n=panel(root);n.append(el('h3','Collection Completer'));
  if(data.collections.length){n.append(el('strong','Collections'));for(const c of data.collections)n.append(link(c.name,c.id));}
  else n.append(el('p','Aucune collection associée.'));
  for(const [title,entries,count] of [['Manquants',data.missing,data.missingCount],['À venir',data.future,data.futureCount]]){
   if(!count)continue;const d=el('details');d.append(el('summary',title+' ('+count+')'));for(const e of entries)d.append(el('div',format(e)));if(count>entries.length)d.append(el('p','Liste partielle. Consultez Collection Completer.'));n.append(d);
  }n.append(adminLink());
 }else{
  const n=panel(root),out=el('div');n.append(button('Sans collection',async()=>{
    const type=/^#\/movies/i.test(hash)?'movie':'tv';let offset=0;const content=el('div'),input=el('input');input.placeholder='Rechercher';const draw=async()=>{
      content.replaceChildren(el('p','Chargement…'));try{const d=await get('Native/WithoutCollection?type='+type+'&search='+encodeURIComponent(input.value)+'&offset='+offset+'&limit=40');
      content.replaceChildren(el('strong',d.total+' média(s) sans collection'));if(d.newCount)content.append(el('p',d.newCount+' média(s) à réanalyser dans la médiathèque.'));
      for(const m of d.items)content.append(link(m.name,m.id));if(offset>0)content.append(button('Précédent',()=>{offset-=40;draw();}));if(offset+40<d.total)content.append(button('Suivant',()=>{offset+=40;draw();}));
      }catch(e){content.replaceChildren(el('p','Liste indisponible.'));}};
    out.replaceChildren(input,button('Rechercher',()=>{offset=0;draw();}),button('Fermer',()=>out.replaceChildren()),content);await draw();
  }),out);
 }
 }catch{checkedRoute=hash;}finally{loading=false;if(route()!==hash)schedule();}
}
function schedule(){clearTimeout(timer);timer=setTimeout(render,300);}
window.addEventListener('hashchange',schedule);new MutationObserver(schedule).observe(document.documentElement,{childList:true,subtree:true});schedule();
})();
