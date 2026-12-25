import {randomUUID} from 'node:crypto'
export const ttl=15*60*1000
export const columns=['Бэклог','Готово к работе','В работе','На проверке','Готово']
export const people=['Меломанер','Терабития','Евгеша']
function check(ok,message,status=400,extra={}) {
  if(!ok) throw Object.assign(new Error(message),{status,...extra})
}
const clean=(x,n=5000)=>{check(typeof x==='string'&&x.length<=n,'Проверьте текст и длину поля');return x.trim()}
const required=(x,n)=>{let v=clean(x,n);check(v,'Заполните обязательное поле');return v}
const path=x=>x.replaceAll('\\','/').replace(/^\.\//,'').replace(/\/+$/,'').toLowerCase()
function overlaps(x,y){
  let a=path(x),b=path(y)
  return a===b || ['#','/'].some(c=>a.startsWith(b+c)||b.startsWith(a+c))
}
export function change(prev,op,now=Date.now()){
  const b=structuredClone(prev),{action,id,actor}=op
  check(people.includes(actor),'Выберите участника')
  b.sessions=b.sessions.filter(s=>s.until>now)
  let task=b.tasks.find(t=>t.id===id),s=b.sessions.find(t=>t.sid===op.sid)
  const e={key:randomUUID(),at:now,actor,action}
  const fresh=item=>check(item.rev===op.rev,'Запись уже изменилась. Скопируйте правки и откройте её заново.',409)
  if(['note','stage','episode'].includes(action)){
    let list=action==='episode'?(b.episodes??=[]):action==='note'?b.notes:b.road
    let item=list.find(t=>t.id===id)
    if(id){check(item,'Запись не найдена');fresh(item)}
    else{item={id:randomUUID(),rev:0};list.push(item)}
    item.title=required(op.title,150); item.body=clean(op.body,20000)
    if(action==='episode'){
      check(['Черновик','К съёмке','В монтаже','Опубликован'].includes(op.state),'Проверьте состояние выпуска')
      check(Array.isArray(op.sources)&&op.sources.length<=100,'Выберите до 100 материалов')
      const keys=new Set()
      item.sources=op.sources.map(x=>{
        check(x&&typeof x.key==='string'&&/^(T[1-9]\d*|[a-f0-9]{40})$/.test(x.key)&&!keys.has(x.key),'Некорректный материал')
        check(Number.isSafeInteger(x.at)&&Number.isFinite(new Date(x.at).getTime()),'Некорректная дата')
        keys.add(x.key)
        return {key:x.key,at:x.at,title:required(x.title,600),author:required(x.author,160)}
      })
      item.updated=now;item.author=actor;item.state=op.state
    }
    if(action==='stage'){
      check(['Сейчас','Далее','Готово','Позже'].includes(op.state),'Проверьте этап')
      item.state=op.state;item.date=clean(op.date||'',10)
    }
    item.rev++;e.text='Обновлено · '+item.title
  }else{
    if(action==='save'&&!id){
      task={id:'T'+(b.tasks.length+1),rev:0,created:now,creator:actor}
      b.tasks.push(task)
    }
    check(task,'Задача не найдена')
    e.id=task.id
    if(action==='save'||action==='move'){
      if(id)fresh(task)
      const before=task.status
      if(action==='save'){
        const old=task.owner
        task.title=required(op.title,160)
        for(const key of ['owner','area','version','due','priority','body','criteria','deps','stage'])
          task[key]=clean(op[key]??task[key]??(key==='priority'?'P2':''))
        check(!task.owner||people.includes(task.owner),'Неизвестный участник')
        check(/^P[0-3]$/.test(task.priority),'Приоритет P0–P3')
        if(old!==task.owner)task.assigned=task.owner?now:null
        e.text=(id?'Изменено · ':'Создано · ')+task.title
        if(old!==task.owner)e.text+=' · '+(task.owner||'Без исполнителя')
      }else e.text='Перемещение'
      const status=op.status||before||columns[0]
      check(columns.includes(status),'Неизвестный статус')
      if(status!==before){
        e.text+=' · '+(before?before+' → ':'')+status
        if(status===columns[2]){
          task.started=now
          if(!task.owner){task.owner=actor;task.assigned=now}
          e.text+=' · '+task.owner
        }
        task.done=status===columns[4]?now:null
      }
      task.status=status;task.updated=now;task.rev++
    }else if(action==='start'){
      const resources=[...new Set((op.resources||[]).map(r=>required(r,320)))]
      check(resources.length>0&&resources.length<=50,'Укажите от 1 до 50 объектов')
      const conflicts=b.sessions.filter(a=>a.resources.some(r=>resources.some(x=>overlaps(x,r))))
      const signature=conflicts.map(a=>a.sid).sort().join(',')
      check(!conflicts.length||op.confirm===signature,'Есть пересечение объектов. Продолжить совместно?',409,{conflicts,signature})
      s={id,actor,sid:randomUUID(),agent:required(op.agent,80),resources,started:now,until:now+ttl}
      b.sessions.push(s)
      e.text=s.agent+' начал работу · '+resources.join(', ')+(signature?' · совместно':'')
      e.sid=s.sid
    }else if(action==='comment'){
      if(op.to)check(b.sessions.some(a=>a.sid===op.to&&a.id===id),'Сеанс уже завершён. Обновите доску.',409)
      e.text=required(op.text,2500); e.to=op.to||'';e.replyTo=op.replyTo||''
      if(e.replyTo)check(b.events.some(x=>x.key===e.replyTo&&x.id===id&&x.action==='comment'),'Сообщение не найдено')
    }else{
      check(s&&s.id===id&&s.actor===actor,'Сеанс не найден, истёк или принадлежит другому участнику.',409)
      e.sid=s.sid
      if(action==='renew'){s.until=now+ttl;return b}
      check(action==='release'||action==='stop','Неизвестное действие')
      if(action==='release')check(s.resources.includes(op.resource),'Объект уже свободен')
      e.text=s.agent+' освободил · '+(action==='stop'?s.resources.join(', '):op.resource)
      s.resources=action==='stop'?[]:s.resources.filter(r=>r!==op.resource)
      if(!s.resources.length)b.sessions=b.sessions.filter(x=>x!==s)
    }
  }
  b.events.push(e)
  return b
}
