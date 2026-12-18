'use strict'
let lang=localStorage.getItem('desk-lang')||(navigator.language.startsWith('fr')?'fr':'en')
const $=id=>document.getElementById(id),root=$('app'),t=(fr,en)=>lang==='fr'?fr:en
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))
const unknown=()=>t('Non renseigné','Unknown'),str=v=>typeof v==='string'&&v.trim()?v:unknown(),fmt=v=>v?new Date(v).toLocaleString(lang,{dateStyle:'medium',timeStyle:'short'}):'—'
let devices=[],users=[],me,page='home',selected='',query='',site='',status='',editing=null,updated,toastTimer,expiryTimer,epoch=0
const icons={home:'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',pc:'M3 4h18v13H3z M12 17v4 M7 21h10',print:'M6 8V3h12v5 M6 18H3V8h18v10h-3 M6 14h12v7H6z M17 11h1',apps:'M3 7l9-5 9 5v10l-9 5-9-5z M3 7l9 5 9-5 M12 12v10',users:'M15 20v-2a6 6 0 00-12 0v2 M13 7a4 4 0 11-8 0 4 4 0 018 0 M17 4q6 3 0 7 M18 14q4 1 4 6',sync:'M20 5v6h-6 M4 19v-6h6 M20 11A8 8 0 006 6 M4 13a8 8 0 0014 5',out:'M11 3H4v18h7 M10 12h11 M16 7l5 5-5 5',clock:'M21 12a9 9 0 11-18 0 9 9 0 0118 0 M12 7v5l3 2',alert:'M12 3L2 21h20z M12 10v4 M12 17v.1'}
const icon=k=>`<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${icons[k]}"/></svg>`
const brand=()=>`<div class="brand"><img src="/favicon.ico" alt="">DeskRelay</div>`
const button=(key,label,cls='')=>`<button type="button" class="${cls}" data-action="${esc(key)}">${label}</button>`
const language=()=>button('lang',t('EN','FR'))
const labels=()=>({home:t('Tableau de bord','Dashboard'),pc:t('Postes','Computers'),print:t('Imprimantes','Printers'),apps:t('Logiciels','Software'),users:t('Utilisateurs','Users'),detail:t('Fiche du poste','Device details')})
const roles=()=>({view:t('Consultation','Viewer'),tech:t('Technicien','Technician'),admin:t('Administrateur','Administrator')})
function toast(s){$('toast').hidden=false;$('toast').textContent=s;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,5000)}
function reset(){clearTimeout(expiryTimer);me=null;devices=[];users=[];page='home';selected=site=query=status='';editing=null;epoch++;render()}
async function api(path,body){
 const r=await fetch('/api/'+path,{method:body?'POST':'GET',headers:{'X-DeskRelay':'1','Content-Type':'application/json'},body:body?JSON.stringify(body):undefined,cache:'no-store'})
 if(!r.ok){
  if(r.status===401&&path!=='login')reset()
  throw Error(({401:path==='login'?t('Identifiants incorrects','Invalid credentials'):t('Session expirée','Session expired'),403:t('Accès refusé','Access denied'),400:t('Vérifiez les champs ou le nom du compte.','Check fields or account name.'),429:t('Réessayez dans une minute.','Try again in one minute.')})[r.status]||t('Serveur indisponible','Server unavailable'))
 }
 if(!body)return await r.json()
}
async function load(){
 let token=++epoch
 const result=await api('fleet')
 if(token!==epoch)return
 clearTimeout(expiryTimer);expiryTimer=setTimeout(reset,Math.max(1,result.expiresIn)*1000);me=result.user;devices=result.devices.sort((a,b)=>(b.seen||'').localeCompare(a.seen||''));updated=new Date()
 if(page==='users'&&me.role==='admin')users=await api('users')
 if(token===epoch)render()
}
function login(){return `<div class="login"><div><div class="row">${brand()}${language()}</div><div class="panel"><div class="caption">DeskRelay Server · 0.6</div><h1>${t('Console locale','Local console')}</h1><form id="login"><label>${t('Identifiant','Username')}<input name="name" autocomplete="username" required maxlength="48"></label><label>${t('Mot de passe','Password')}<input name="password" type="password" autocomplete="current-password" maxlength="128" required></label><button class="primary">${t('Se connecter','Sign in')}</button></form></div></div></div>`}
const issues=d=>Array.isArray(d.machine?.Issues)?d.machine.Issues:[]
const state=d=>!d.active?'off':!d.seen?'unknown':Date.now()-Date.parse(d.seen)>86400000?'late':'recent'
const states=()=>({recent:t('Moins de 24 h','Within 24h'),late:t('Plus de 24 h','Over 24h'),unknown:t('En attente','Pending'),off:t('Révoqué','Revoked')})
const pill=d=>`<span class="pill ${{recent:'ok',late:'warn',off:'off'}[state(d)]||''}">${states()[state(d)]}</span>`
const name=d=>d.machine?.Name||d.id.slice(0,8)
const link=d=>button('open:'+d.id,esc(name(d)),'link')
const info=(a,b)=>`<div class="info"><span class="muted">${esc(a)}</span><strong>${esc(b)}</strong></div>`
const array=a=>Array.isArray(a)?a.filter(Array.isArray):[]
const empty=()=>`<div class="empty">${t('Aucun résultat','No results')}</div>`
function table(headers,rows){return rows.length?`<div class="scroll"><table><thead><tr>${headers.map(h=>`<th>${esc(h)}</th>`).join('')}</tr></thead><tbody>${rows.map(row=>`<tr>${row.map(c=>`<td>${c}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`:empty()}
function options(pairs,value){return pairs.map(([key,title])=>`<option value="${esc(key)}" ${key===value?'selected':''}>${esc(title)}</option>`).join('')}
function stats(){
 const data=[['pc',t('Postes inscrits','Registered devices'),devices.length,t('Tous les sites','All sites')],['clock',t('Contacts récents','Recent contacts'),devices.filter(d=>state(d)==='recent').length,t('Dernières 24 heures','Last 24 hours')],['alert',t('Relevés partiels','Partial records'),devices.filter(d=>issues(d).length).length,t('Limites de collecte','Collection issues')],['print',t('Files d’impression','Print queues'),devices.reduce((n,d)=>n+array(d.printers).length,0),t('Déclarées par poste','Reported per device')]]
 return `<div class="stats">${data.map(([k,a,n,b])=>`<div class="stat"><div class="statHead"><span class="glyph">${icon(k)}</span>${a}</div><b>${n}</b><small>${b}</small></div>`).join('')}</div>`
}
function summary(){
 const counts=Object.entries(states()).map(([k,title])=>[title,devices.filter(d=>state(d)===k).length])
 const os=new Map()
 for(const d of devices){const key=str(d.machine?.Hardware?.OS);os.set(key,(os.get(key)||0)+1)}
 return `<div class="grid"><section class="panel"><h2>${t('Dernier contact','Last contact')}</h2><div class="bar">${counts.map(([,n])=>`<span data-weight="${n}"></span>`).join('')}</div>${counts.map(x=>info(...x)).join('')}</section><section class="panel"><h2>${t('Systèmes détectés','Operating systems')}</h2>${[...os].sort((a,b)=>b[1]-a[1]).slice(0,6).map(x=>info(...x)).join('')||empty()}</section></div>`
}
function filterBar(){
 const sites=[...new Set(devices.map(d=>d.machine?.Site).filter(Boolean))].sort()
 if(!sites.includes(site))site=''
 return `<div class="tools"><input id="q" type="search" aria-label="${t('Rechercher','Search')}" placeholder="${t('Rechercher dans cet inventaire…','Search this inventory…')}" value="${esc(query)}"><select id="site" aria-label="Site">${options([['',t('Tous les sites','All sites')],...sites.map(x=>[x,x])],site)}</select><select id="status" aria-label="Contact">${options([['',t('Tous les contacts','All contacts')],...Object.entries(states())],status)}</select></div>`
}
function inventory(){
 const match=x=>x.join(' ').toLocaleLowerCase().includes(query.trim().toLocaleLowerCase())
 let rows=[],head=[],pc=t('Poste','Device'),missing=t('Non collecté','Not collected')
 let list=devices.filter(d=>(!site||d.machine?.Site===site)&&(!status||state(d)===status))
 if(page==='apps'||page==='print'){
  let apps=page==='apps'
  head=[pc,'Site',...(apps?[t('Logiciel','Application'),'Version']:[t('File','Queue'),t('Pilote','Driver'),'Port'])]
  for(let d of list){
   let items=apps?array(d.machine?.Software):array(d.printers)
   const siteName=str(d.machine?.Site)
   if(!items.length)items=[[(apps?d.software===true:Array.isArray(d.printers))&&!issues(d).length?t('Aucun élément','No items'):missing]]
   for(let item of items)if(match([name(d),siteName,...item]))rows.push([link(d),esc(siteName),...Array.from({length:head.length-2},(_,i)=>esc(item[i]||'—'))])
  }
 }else{
  head=[pc,'Site',t('Système','System'),t('Dernier contact','Last contact'),t('Réception','Contact'),t('Collecte','Inventory')]
  for(let d of list){
   const m=d.machine||{},h=m.Hardware||{}
   if(match([name(d),d.id,m.Site,m.Group,h.OS,h.Model]))rows.push([link(d)+`<small>${esc(str(h.Model))}</small>`,esc(str(m.Site)),esc(str(h.OS)),fmt(d.seen),pill(d),!d.seen?'—':issues(d).length?`<span class="pill warn">${t('Partielle','Partial')}</span>`:t('Reçue','Received')])
  }
 }
 return `<small>${rows.length} ${t('ligne(s)','row(s)')}</small>`+table(head,rows)
}
function detail(){
 const d=devices.find(x=>x.id===selected)
 if(!d)return empty()
 const m=d.machine||{},h=m.Hardware||{}
 function items(title,headers,values,collected){
  return `<section class="panel"><h2>${title}</h2>${collected?table(headers,array(values).map(r=>r.map(esc))):`<p class="muted">${t('Non collecté','Not collected')}</p>`}</section>`
 }
 return `<div class="row"><h1 class="break">${esc(name(d))}</h1>${pill(d)}${button('pc',t('Retour au parc','Back to fleet'))}</div>
 ${issues(d).length?`<div class="warnbox">${issues(d).map(esc).join('<br>')}</div>`:''}
 <div class="grid"><section class="panel"><h2>${t('Identité du poste','Device identity')}</h2>${info('ID',d.id)+info(t('Groupe','Group'),str(m.Group))+info('Site',str(m.Site))+info('Agent',str(d.agent))+info(t('Dernier contact','Last contact'),fmt(d.seen))+info(t('Dernier relevé','Last capture'),fmt(d.captured))}</section>
 <section class="panel"><h2>${t('Configuration matérielle','Hardware')}</h2>${info(t('Modèle','Model'),str(h.Model))+info(t('Système','System'),str(h.OS))+info('CPU',str(h.CPU))+info('RAM',str(h.RAM))+info(t('Stockage','Storage'),str(h.Disk).replace(/(\d+)\/(\d+) B free/g,(_,free,total)=>`${(+free/2**30).toFixed(1)} / ${(+total/2**30).toFixed(1)} GiB ${t('libres','free')}`))}</section></div>
 ${items(t('Imprimantes','Printers'),[t('File','Queue'),t('Pilote','Driver'),'Port'],d.printers,Array.isArray(d.printers))}
 ${items(t('Logiciels installés','Installed software'),[t('Logiciel','Application'),'Version'],m.Software,d.software||array(m.Software).length)}
 <section class="panel"><h2>${t('Note technique','Technical note')}</h2><small>${esc(d.author||'')} · ${fmt(d.updated)}</small>
 ${me.role==='view'?`<p class="break">${esc(d.note||'—')}</p>`:`<form id="note"><textarea name="text" aria-label="Note" maxlength="2000" rows="4">${esc(d.note)}</textarea><button class="primary">${t('Enregistrer','Save')}</button></form>`}</section>`
}
function accounts(){
 const list=users.map(u=>[esc(u.name),roles()[u.role],u.enabled?t('Actif','Active'):t('Désactivé','Disabled'),u.name===me.name?'—':button('edit:'+u.name,t('Modifier','Edit'))])
 const e=editing||{}
 return `<section class="panel"><div class="row"><h2>${t('Comptes locaux','Local accounts')}</h2>${button('new',t('Nouveau compte','New account'),'primary')}</div>${table([t('Identifiant','Username'),t('Rôle','Role'),t('État','Status'),''],list)}</section>
 ${editing?`<section class="panel"><h2>${e.name?t('Modifier un compte','Edit account'):t('Créer un compte','Create account')}</h2><form id="user" class="edit">
 <label>${t('Identifiant','Username')}<input name="name" required minlength="2" maxlength="48" pattern="[a-zA-Z0-9._\\-]+" value="${esc(e.name)}" ${e.name?'readonly':''}></label>
 <label>${t('Rôle','Role')}<select name="role">${options(Object.entries(roles()),e.role)}</select></label>
 <label>${t('Mot de passe','Password')}<input type="password" autocomplete="new-password" name="password" minlength="14" maxlength="128" ${e.name?'':'required'} placeholder="${e.name?t('Vide pour conserver','Blank to keep'):t('14 caractères minimum','At least 14 characters')}"></label>
 <label>${t('Accès','Access')}<select name="enabled">${options([['yes',t('Autorisé','Enabled')],['no',t('Suspendu','Disabled')]],e.enabled===false?'no':'yes')}</select></label>
 <div class="row">${button('cancel',t('Annuler','Cancel'))}<button class="primary">${t('Enregistrer','Save')}</button></div></form></section>`:''}`
}
function render(){
 document.documentElement.lang=lang
 if(!me){root.innerHTML=login();return}
 const l=labels()
 const nav=['home','pc','print','apps',...(me.role==='admin'?['users']:[])]
 const title=page==='detail'?'':`<div><div class="caption">${t('Parc informatique','Device fleet')}</div><h1>${l[page]}</h1></div>`
 root.innerHTML=`<aside>${brand()}<nav><div class="caption">Console · 0.6</div>${nav.map(k=>button(k,icon(k)+l[k],page===k||page==='detail'&&k==='pc'?'active':'')).join('')}</nav><div class="account"><strong>${esc(me.name)}</strong><small>${roles()[me.role]}</small>${button('logout',icon('out')+t('Déconnexion','Sign out'))}</div></aside>
 <main><header><span class="pill ok">${t('Serveur local','Local server')}</span><span class="muted grow">${t('Actualisé','Updated')} · ${fmt(updated)}</span>${button('reload',icon('sync')+t('Actualiser','Refresh'))}${language()}</header><div class="content">
 ${title}${page==='home'?stats():''}
 ${page==='users'?accounts():page==='detail'?detail():`<section class="panel"><h2>${page==='home'?t('Postes du parc','Fleet devices'):t('Inventaire','Inventory')}</h2>${filterBar()}<div id="results">${inventory()}</div></section>`}
 ${page==='home'?summary():''}</div></main>`
 document.querySelectorAll('[data-weight]').forEach(x=>x.style.flexGrow=x.dataset.weight)
 if(editing&&$('user'))$('user').scrollIntoView({block:'nearest'})
}
function problem(e){toast(e.message||t('Erreur','Error'))}
root.onclick=async e=>{
 const action=e.target.closest('button')?.dataset.action
 if(!action)return
 const [k,v]=action.split(':')
 try{
  if(k==='lang'){lang=lang==='fr'?'en':'fr';localStorage.setItem('desk-lang',lang);render();return}
  if(k==='logout'){await api('logout',{});reset();return}
  if(k==='reload'){await load();return}
  if(['edit','cancel','new'].includes(k)){editing=k==='new'?{}:k==='cancel'?null:users.find(u=>u.name===v);render();return}
  editing=null;query=status=site=''
  if(k==='open'){selected=v;page='detail'}else page=k
  if(k==='users')await load();else render()
  window.scrollTo(0,0)
 }catch(e){problem(e)}
}
root.oninput=e=>{
 if(!['q','site','status'].includes(e.target.id))return
 query=$('q').value;site=$('site').value;status=$('status').value;$('results').innerHTML=inventory()
}
root.onsubmit=async e=>{
 e.preventDefault()
 let f=e.target,data=Object.fromEntries(new FormData(f))
 try{
  if(f.id==='login')await api('login',data)
  else if(f.id==='note')await api('notes',{device:selected,text:data.text})
  else if(f.id==='user'){await api('users',{...data,enabled:data.enabled==='yes',create:!editing.name});editing=null}
  await load()
  if(f.id!=='login')toast(t('Enregistré','Saved'))
 }catch(e){problem(e)}
}
setInterval(()=>{if(me&&!editing&&page!=='detail'&&!document.hidden&&!root.querySelector('input:focus,select:focus'))load().catch(problem)},60000)
load().catch(()=>reset())
