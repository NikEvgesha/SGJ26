const $=s=>document.querySelector(s), modal=$('#modal'), actor=$('#actor')
const h=x=>String(x??'').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;').replaceAll("'",'&#39;')
const time=t=>t?new Date(t).toLocaleString('ru-RU',{dateStyle:'short',timeStyle:'short'}):'—'
const options=(a,x)=>a.map(k=>`<option ${k===x?'selected':''} value="${h(k)}">${h(k)||'—'}</option>`).join('')
import {devlog} from './devlog.js'
const blog=devlog({h,time,toast,write,actor,modal})
const pages={devlog:['Девблог','+ Новый выпуск'],board:['Доска задач','+ Задача'],crew:['Сеансы ИИ'],concept:['Концепция игры','+ Раздел'],road:['Роадмап','+ Этап'],log:['История']}
let data,page,drag,busy=false,reading=false,timer
function toast(msg){
  if(modal.open){modal.querySelector('.notice').textContent=msg;return}
  $('#toast').hidden=false;$('#toast').textContent=msg;clearTimeout(timer);timer=setTimeout(()=>$('#toast').hidden=true,5000)
}
function receive(d){
  if(!data){
    actor.innerHTML='<option value="">Ваше имя</option>'+options(d.people,localStorage.member)
    $('#owner').innerHTML='<option value="">Вся команда</option>'+options(d.people)+'<option value="-">Без исполнителя</option>'
  }
  let incoming=d.events.filter(e=>e.action==='comment'&&e.to&&d.sessions.some(s=>s.actor===actor.value&&s.sid===e.to)&&!data?.events.some(a=>a.key===e.key))
  data=d
  $('#sync').textContent=d.offline?'Нет связи с Git · локальная копия':'Обновлено '+time(d.last)
  $('#sync').className=d.offline?'off':''
  if(!drag)render()
  if(incoming.length)toast('Запрос по '+incoming.at(-1).id+' · '+incoming.at(-1).text)
  if(modal.open&&modal.dataset.task)discussion(modal.dataset.task)
}
async function refresh(force=false){
  if(reading||busy)return
  reading=true;$('#refresh').disabled=true
  try{const d=await (await fetch(force?'/api/refresh':'/api')).json();if(!busy)receive(d)}
  catch{ $('#sync').textContent='Сервер недоступен';$('#sync').className='off' }
  finally{reading=false;$('#refresh').disabled=false}
}
async function write(op,close=false){
  if(!actor.value)return toast('Выберите своё имя в верхней панели')
  if(busy)return
  busy=true;$('#sync').textContent='Сохранение…'
  try{
    for(;;){
      const r=await fetch('/api',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({...op,actor:actor.value})})
      const out=await r.json()
      if(out.conflicts){
        if(!confirm(out.error+'\n'+out.conflicts.map(s=>s.actor+' / '+s.agent+' · '+s.id+' · '+s.resources.join(', ')).join('\n')))return
        op.confirm=out.signature;continue
      }
      if(!r.ok)throw Error(out.error||'Не удалось сохранить')
      if(close)modal.close()
      receive(out);toast('Сохранено в Git');return true
    }
  }catch(e){toast(e.message)}
  finally{busy=false;if($('#sync').textContent==='Сохранение…')refresh(true)}
}
const taskBy=id=>data.tasks.find(t=>t.id===id)
const active=id=>data.sessions.filter(s=>s.id===id)
function history(entries){return entries.slice().reverse().map(e=>`<div class="entry"><small>${time(e.at)} · ${h(e.actor)} · ${h(e.id)} ${e.to?'↗ '+h(data.sessions.find(s=>s.sid===e.to)?.agent||'завершённый сеанс'):''}</small><p>${h(e.text)}</p></div>`).join('')}
function card(t){
 return `<button class="card" draggable="true" data-task="${h(t.id)}"><span class="row"><small>${h(t.id)}</small><span class="${t.priority<'P2'?'hot':'muted'}">${h(t.priority)}</span><small>${h(t.area)}</small></span><b>${h(t.title)}</b><small>${h(t.owner||'Без исполнителя')} ${t.due?' · до '+h(t.due):''}</small>${t.started?'<small>Взята '+time(t.started)+'</small>':''}${active(t.id).map(s=>`<small class="cyan">● ${h(s.agent)} · ${h(s.actor)}</small>`).join('')}</button>`
}
function session(s){
 let own=actor.value===s.actor
 return `<div class="entry"><b class="cyan">● ${h(s.agent)} · ${h(s.actor)}</b><p>С ${time(s.started)} · до ${time(s.until)}</p>${s.resources.map(r=>`<div class="between">${h(r)} ${own?`<button data-release="${h(s.sid)}" data-object="${h(r)}">Отдать</button>`:''}</div>`).join('')}${own?`<div class="row"><button data-renew="${h(s.sid)}">Ещё 15 мин</button><button data-stop="${h(s.sid)}">Освободить всё</button></div>`:''}</div>`
}
function render(){
 if(!data)return
 page=Object.hasOwn(pages,location.hash.slice(1))?location.hash.slice(1):'board'
 document.querySelectorAll('nav a').forEach(a=>a.classList.toggle('on',a.hash==='#'+page))
 const [title,add]=pages[page]
 $('#title').textContent=title;$('#add').hidden=!add;$('#add').textContent=add||''
 $('#filters').style.display=page==='board'?'flex':'none'
 $('#live').textContent='● ИИ сейчас · '+data.sessions.length
 let out=''
 if(page==='devlog')return blog.show(data)
 if(page==='board'){
  let owner=$('#owner').value,q=$('#q').value.toLowerCase()
  let list=data.tasks.filter(t=>(!owner||owner===(t.owner||'-'))&&[t.title,t.body,t.area,t.id,t.version].join(' ').toLowerCase().includes(q)).sort((a,b)=>a.priority.localeCompare(b.priority)||b.updated-a.updated)
  out='<div class="board">'+data.columns.map((c,i)=>{
    const tasks=list.filter(t=>t.status===c)
    return `<div class="lane" data-col="${i}"><h3>${h(c)} <span>${tasks.length}</span></h3>${tasks.map(card).join('')||'<div class="empty">'+(i===0&&!data.tasks.length?'Создайте первую задачу':'Нет задач')+'</div>'}</div>`
  }).join('')+'</div>'
 }else if(page==='crew'){
   out='<div class="stack"><p class="muted">Активность подтверждается на 15 минут. Ответственный за задачу остаётся после завершения сеанса.</p>'+data.sessions.map(s=>`<article><div class="between"><h2>${h(s.id)} · ${h(taskBy(s.id)?.title)}</h2><button data-task="${h(s.id)}">Открыть и написать</button></div>${session(s)}${history(data.events.filter(e=>e.to===s.sid))}</article>`).join('')+(!data.sessions.length?'<div class="empty">Сейчас все объекты свободны</div>':'')+'</div>'
 }else if(page==='log')out='<div class="stack">'+(history(data.events)||'<div class="empty">Изменений пока нет</div>')+'</div>'
 else{
   const road=page==='road'
   out=road?'<div class="stack"><p class="muted">План команды · даты и состав этапов уточняются</p>':`<p class="muted">Текущее состояние прототипа · декабрь 2026. Это исходная точка для обсуждения.</p><div class="gallery">${[['Station','Станция и Puffin'],['Cave','Пещера · ранний кадр'],['ThirdPerson','Камера · ранний кадр']].map(([f,t])=>`<figure><a href="/${f}.png" target="_blank"><img src="/${f}.png" alt="${t}"></a><figcaption>${t}</figcaption></figure>`).join('')}</div><div class="grid">`
   out+=(road?data.road:data.notes).map((n,i)=>{
     const linked=data.tasks.filter(t=>t.stage===n.id),done=linked.filter(t=>t.status==='Готово').length
     return `<article class="${road?'road':''}">${road?`<small class="cyan">Этап ${i+1} · ${h(n.state)} · ${h(n.date||'Дата открыта')}</small>`:''}<div class="between"><h2>${h(n.title)}</h2><button data-edit="${i}">Изменить</button></div><p>${h(n.body||'Открыто для обсуждения')}</p>${linked.length?`<progress value="${done}" max="${linked.length}"></progress> ${done} из ${linked.length} задач${linked.map(card).join('')}`:''}</article>`
   }).join('')+'</div>'
 }
 $('#content').innerHTML=out
}
function field(key,title,v='',kind='',wide=false){
 const attrs=`name="${key}" id="f-${key}" ${key==='title'?'required maxlength="150"':''}`
 return `<label class="${wide?'wide':''}">${title}${Array.isArray(kind)?`<select ${attrs}>${options(kind,v)}</select>`:kind==='long'?`<textarea ${attrs} rows="${key==='body'?5:2}">${h(v)}</textarea>`:`<input ${attrs} value="${h(v)}" type="${kind||'text'}">`}</label>`
}
function discussion(id){
 $('#sessions').innerHTML=active(id).map(session).join('')
 const comments=data.events.filter(e=>e.id===id&&e.action==='comment')
 $('#messages').innerHTML=comments.slice().reverse().map(e=>{
   const reply=comments.find(c=>c.key===e.replyTo)
   const detail=reply?'<small>Ответ на «'+h(reply.text.slice(0,90))+'»</small>':''
   return detail+history([e])+(e.to&&!comments.some(c=>c.replyTo===e.key)?'<button data-reply="'+h(e.key)+'">Ответить на запрос</button>':'')
 }).join('')
 const to=$('#to'),old=to.value
 to.innerHTML='<option value="">Общий комментарий</option>'+active(id).map(s=>`<option value="${h(s.sid)}" ${old===s.sid?'selected':''}>Запрос · ${h(s.actor)} / ${h(s.agent)}</option>`).join('')
 if(old&&old!==to.value)toast('Получатель завершил сеанс. Проверьте адресата.')
}
function edit(item={},type='task'){
 if(!actor.value){actor.focus();return toast('Сначала выберите своё имя')}
 let id=item.id,task=type==='task'
 modal.dataset.task=task&&id?id:''
 let fields=field('title','Название',item.title,'',true)
 if(task)fields+=field('owner','Ответственный',item.owner,['',...data.people])+field('status','Статус',item.status,data.columns)+field('priority','Приоритет',item.priority||'P2',['P0','P1','P2','P3'])+field('area','Направление',item.area)+field('version','Версия',item.version)+field('due','Срок',item.due,'date')+field('deps','Зависимости',item.deps)+`<label>Этап<select name="stage"><option value="">—</option>${data.road.map(n=>`<option value="${h(n.id)}" ${n.id===item.stage?'selected':''}>${h(n.title)}</option>`).join('')}</select></label>`
 if(type==='stage')fields+=field('state','Статус',item.state||'Далее',['Сейчас','Далее','Позже','Готово'])+field('date','К какому числу',item.date,'date')
 fields+=field('body','Описание',item.body,'long',true)
 if(task)fields+=field('criteria','Критерии готовности',item.criteria,'long',true)
 modal.innerHTML=`<div class="between"><h2>${task?h(id||'Новая задача'):type==='note'?'Концепция':'Этап'}</h2><button id="close">Закрыть ×</button></div><div class="notice" role="status"></div>${task&&id?`<p class="muted">Создана ${time(item.created)} · ${h(item.creator)} · Назначена ${time(item.assigned)} · Взята ${time(item.started)}</p>`:''}<form class="fields" id="editor">${fields}<footer><button class="primary">Сохранить</button></footer></form>`
 if(task&&id)modal.innerHTML+=`<hr><h2>Сеансы ИИ</h2><div id="sessions"></div><form id="claim" class="fields">${field('agent','Название сеанса','', '',true)}${field('resources','Объекты по одному на строку · например Ship.prefab#Engine','','long',true)}<footer><button>Начать сеанс</button></footer></form><hr><h2>Обсуждение</h2><form id="message" class="fields"><select id="to" name="to" class="wide"></select>${field('text','Комментарий или запрос','','long',true)}<footer><button>Отправить</button></footer></form><div id="messages"></div>`
 $('#close').onclick=()=>modal.close()
 $('#editor').onsubmit=e=>{e.preventDefault();write({action:task?'save':type,id,rev:item.rev,...Object.fromEntries(new FormData(e.target))},true)}
 if(task&&id){
   discussion(id)
   $('#claim').onsubmit=async e=>{e.preventDefault();if(await write({action:'start',id,agent:$('#f-agent').value,resources:$('#f-resources').value.split('\n').filter(x=>x.trim())}))$('#claim').reset()}
   $('#message').onsubmit=async e=>{e.preventDefault();if(await write({action:'comment',id,text:$('#f-text').value,to:$('#to').value}))$('#message').reset()}
 }
 modal.showModal();modal.scrollTop=0
}
document.onclick=e=>{
 const el=e.target.closest('button');if(!el||!data)return
 let d=el.dataset
 if(d.reply){
   const text=prompt('Ответ на запрос. Чтобы отдать объект, нажмите «Отдать» отдельно.')
   if(text?.trim())write({action:'comment',id:modal.dataset.task,replyTo:d.reply,text})
 }
 if(d.task)edit(taskBy(d.task))
 if(d.edit)edit((page==='road'?data.road:data.notes)[+d.edit],page==='road'?'stage':'note')
 for(let action of ['release','stop','renew'])if(d[action]){
   const s=data.sessions.find(a=>a.sid===d[action])
   if(s)write({action,id:s.id,sid:s.sid,resource:d.object})
 }
}
$('#add').onclick=()=>page==='devlog'?blog.open():edit({},page==='board'?'task':page==='road'?'stage':'note')
$('#q').oninput=$('#owner').onchange=render
actor.onchange=()=>{localStorage.member=actor.value;render()}
$('#live').onclick=()=>location.hash='crew'
$('#refresh').onclick=()=>{if(page==='devlog')blog.update(true);refresh(true)}
document.ondragstart=e=>{
 const t=e.target.closest('[data-task]')
 if(t){drag=taskBy(t.dataset.task);e.dataTransfer.setData('text/plain',drag.id)}
}
document.ondragover=e=>{
 const lane=e.target.closest('.lane')
 if(lane&&drag){e.preventDefault();document.querySelector('.over')?.classList.remove('over');lane.classList.add('over')}
}
document.ondrop=e=>{
 const lane=e.target.closest('.lane')
 if(!lane||!drag)return
 e.preventDefault();const status=data.columns[+lane.dataset.col]
 if(status!==drag.status)write({action:'move',id:drag.id,rev:drag.rev,status})
}
document.ondragend=()=>{drag=null;render()}
window.onhashchange=render
document.onvisibilitychange=()=>{if(!document.hidden)refresh(true)}
refresh(true);setInterval(()=>{if(!document.hidden)refresh()},20000)
