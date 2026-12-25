const $=s=>document.querySelector(s)
const day=at=>{
 const d=new Date(at)
 return [d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-')
}
const dateAgo=n=>{let d=new Date();d.setDate(d.getDate()-n);return day(d)}
const link=id=>'https://github.com/NikEvgesha/SGJ26/commit/'+id
const script=`Первый кадр и вопрос зрителю

Что изменилось в игре
• Было → действие игрока → результат

Как мы это сделали
• Что попробовали и что пошло не по плану

Что покажем в следующий раз

Кадры и ссылки
`
export function devlog({h,time,toast,write,actor,modal}){
 let data,commits=[],loading=false,warning='',checked=0
 const selection=new Map()
 function feed(){
   const done=data.tasks.filter(t=>t.status==='Готово'&&t.done).map(t=>({
     key:t.id,at:t.done,title:t.title,author:t.owner||data.events.findLast(e=>e.id===t.id&&e.at===t.done)?.actor||'Команда'
   }))
   return [...done,...commits].sort((a,b)=>b.at-a.at)
 }
 function source(x){
   const commit=!x.key.startsWith('T')
   const label=commit?`<a target="_blank" rel="noopener" href="${link(h(x.key))}">master · ${h(x.key.slice(0,7))} ↗</a>`:`<button type="button" data-task="${h(x.key)}">Готово · ${h(x.key)}</button>`
   return `<div class="source"><input type="checkbox" aria-label="Добавить в выпуск" id="pick-${h(x.key)}" data-key="${h(x.key)}" ${selection.has(x.key)?'checked':''}><div><div class="row"><small>${time(x.at)} · ${h(x.author)}</small>${label}</div><label for="pick-${h(x.key)}">${h(x.title)}</label></div></div>`
 }
 function draw(){
   if(!$('#sources'))return
   const start=$('#from').value,end=$('#until').value,mode=$('#kind').value,q=$('#find').value.trim().toLowerCase()
   const entries=feed().filter(x=>(!start||day(x.at)>=start)&&(!end||day(x.at)<=end)&&
     (!mode||mode===(x.key.startsWith('T')?'tasks':'git'))&&[x.title,x.key,x.author].join(' ').toLowerCase().includes(q))
   const n=entries.filter(x=>x.key.startsWith('T')).length
   $('#gitInfo').textContent=warning||(loading?'Читаем master…':'master · '+time(checked))
   $('#numbers').textContent='Задачи · '+n+'     Коммиты · '+(entries.length-n)
   $('#sources').innerHTML=entries.map(source).join('')||'<div class="empty">'+(loading?'Проверяем историю…':start&&end&&start>end?'Проверьте даты':'За этот период материалов нет')+'</div>'
   $('#picked').textContent='Выбрано · '+selection.size
   $('#clearPicks').disabled=!selection.size
   $('#episodes').innerHTML=(data.episodes||[]).slice().sort((a,b)=>b.updated-a.updated).map(x=>`<article><small class="cyan">${h(x.state)} · ${time(x.updated)}</small><h3>${h(x.title)}</h3><small>${h(x.author)} · материалов ${x.sources.length}</small><p>${h(x.body.slice(0,115))}${x.body.length>115?'…':''}</p><div class="row"><button data-open="${h(x.id)}">Открыть</button><button data-md="${h(x.id)}">Скачать .md</button></div></article>`).join('')||'<div class="empty">Отметьте материалы слева и нажмите «Новый выпуск». Черновик будет доступен всей команде.</div>'
 }
 async function update(force=false){
   if(loading||(!force&&Date.now()-checked<15000))return
   loading=true;draw()
   try{
     const r=await fetch('/api/devlog')
     if(!r.ok)throw Error()
     const payload=await r.json()
     commits=payload.commits;warning=payload.offline?'master недоступна · локальная история':''
     checked=Date.now()
   }catch{warning='Не удалось обновить master. Задачи доступны отдельно.'}
   finally{loading=false;draw()}
 }
 function download(x){
   const lines=x.sources.map(s=>'- '+day(s.at)+' · '+(s.key.startsWith('T')?s.key:'['+s.key.slice(0,7)+']('+link(s.key)+')')+' · '+s.title+' — '+s.author)
   const blob=new Blob(['# '+x.title+'\n\n'+x.body+'\n\n## Материалы\n\n'+lines.join('\n')+'\n'],{type:'text/markdown;charset=utf-8'})
   const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download='devlog-'+x.id+'.md';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),10000)
 }
 function open(item={}){
   if(!actor.value){actor.focus();return toast('Сначала выберите своё имя')}
   modal.dataset.task=''
   const list=new Map((item.sources||[]).map(x=>[x.key,x]))
   if(!item.id)for(const [key,x] of selection)list.set(key,x)
   const states=['Черновик','К съёмке','В монтаже','Опубликован']
   const title=item.title??('Выпуск '+((data.episodes||[]).length+1))
   modal.innerHTML=`<div class="between"><h2>Сценарий выпуска</h2><button id="close">Закрыть ×</button></div>
   <div class="notice" role="status"></div><form id="episode" class="fields">
   <label>Название<input maxlength="150" required name="title" value="${h(title)}"></label>
   <label>Состояние<select name="state">${states.map(v=>`<option ${v===item.state?'selected':''}>${v}</option>`).join('')}</select></label>
   <div class="wide"><div class="between"><b id="count"></b><button id="append" type="button">Добавить выбранные (${selection.size})</button></div><div id="refs"></div></div>
   <label class="wide">Текст сценария<textarea name="body" maxlength="20000" rows="13">${h(item.body??script)}</textarea></label>
   <footer><button type="button" id="outline">Вставить список в текст</button><button class="primary">Сохранить выпуск</button></footer></form>`
   function refs(){
     $('#count').textContent='Материалы · '+list.size
     $('#refs').innerHTML=[...list.values()].map(x=>`<div class="between"><span><small>${day(x.at)} · ${h(x.key.slice(0,7))} · ${h(x.author)}</small><br>${h(x.title)}</span><button type="button" data-remove="${h(x.key)}">Убрать</button></div>`).join('')
     $('#outline').disabled=!list.size
   }
   refs()
   $('#refs').onclick=e=>{let k=e.target.dataset.remove;if(k){list.delete(k);refs()}}
   $('#append').disabled=!selection.size
   $('#append').onclick=()=>{for(const [key,x] of selection)list.set(key,x);refs()}
   const form=$('#episode'),body=form.elements.body
   $('#outline').onclick=()=>{
     const text=[...list.values()].map(x=>'• '+x.key.slice(0,7)+' · '+x.title).join('\n')
     body.setRangeText('\n'+text+'\n',body.selectionStart,body.selectionStart,'end');body.focus()
   }
   const initial=()=>JSON.stringify([Object.fromEntries(new FormData(form)),[...list.keys()]])
   const saved=initial()
   const discard=()=>saved===initial()||confirm('Закрыть без сохранения изменений?')
   $('#close').onclick=()=>{if(discard())modal.close()}
   modal.oncancel=e=>{if(!discard())e.preventDefault()}
   modal.addEventListener('close',()=>{modal.oncancel=null},{once:true})
   form.onsubmit=async e=>{
     e.preventDefault()
     if(await write({action:'episode',id:item.id,rev:item.rev,...Object.fromEntries(new FormData(form)),sources:[...list.values()]},true)){
       for(const key of list.keys())selection.delete(key)
       draw()
     }
   }
   modal.showModal();modal.scrollTop=0
 }
 function show(next){
   data=next
   if(!$('#sources')){
     $('#content').innerHTML=`<div class="journal"><section>
     <div class="between"><h2>Материалы</h2><small id="gitInfo"></small></div>
     <div class="row"><label>С<input type="date" id="from" value="${dateAgo(29)}"></label><label>По<input type="date" id="until"></label>
     <label>Показать<select id="kind"><option value="">Всё</option><option value="tasks">Только задачи</option><option value="git">Только коммиты</option></select></label>
     <button id="allTime">За всё время</button></div>
     <input id="find" placeholder="Поиск по названию, автору или номеру" aria-label="Поиск материалов">
     <div class="between"><small id="numbers"></small><button id="clearPicks">Снять выбор</button></div>
     <div id="sources"></div></section><aside><div class="between"><h2>Выпуски</h2><b id="picked" class="cyan"></b></div><div id="episodes"></div></aside></div>`
     for(const k of ['from','until','find','kind'])$('#'+k).oninput=draw
     $('#allTime').onclick=()=>{$('#from').value='';$('#until').value='';draw()}
     $('#clearPicks').onclick=()=>{selection.clear();draw()}
     $('#sources').onchange=e=>{
       const key=e.target.dataset.key
       if(e.target.checked)selection.set(key,feed().find(x=>x.key===key))
       else selection.delete(key)
       $('#picked').textContent='Выбрано · '+selection.size;$('#clearPicks').disabled=!selection.size
     }
     $('#episodes').onclick=e=>{
       const d=e.target.dataset
       const item=data.episodes?.find(x=>x.id===(d.open||d.md))
       if(item)d.md?download(item):open(item)
     }
     update(true)
   }
   draw();update()
 }
 return {show,open,update}
}
