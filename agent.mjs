import {spawn} from 'node:child_process'
const url='http://127.0.0.1:'+(process.env.KANBAN_PORT||4326)+'/api'
const [cmd='list',...args]=process.argv.slice(2)
const print=x=>console.log(JSON.stringify(x,null,2))
async function call(op){
 const response=await fetch(op?url:url+'/refresh',op?{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(op)}:{})
 const b=await response.json()
 if(!response.ok||b.offline)throw Error(JSON.stringify(b.offline?'Git недоступен, свежесть данных не подтверждена':b))
 return b
}
function inbox(b,sid){return b.events.filter(e=>e.to===sid&&!b.events.some(reply=>reply.replyTo===e.key))}
async function main(){
 if(cmd==='list'||cmd==='get'||cmd==='inbox'){
   const b=await call()
   if(cmd==='inbox')return print(inbox(b,args[0]))
   if(cmd==='get')return print({task:b.tasks.find(t=>t.id===args[0]),events:b.events.filter(e=>e.id===args[0]),sessions:b.sessions.filter(s=>s.id===args[0])})
   return print({tasks:b.tasks.map(({id,title,status,owner,rev})=>({id,title,status,owner,rev})),sessions:b.sessions})
 }
 if(cmd==='json'){
   let text='';process.stdin.setEncoding('utf8');for await(const part of process.stdin)text+=part
   const op=JSON.parse(text),b=await call(op)
   return print({event:op.action==='renew'?undefined:b.events.at(-1),sessions:b.sessions})
 }
 const [actor,id,sid,...rest]=args
 if(cmd==='start'||cmd==='run'){
   const sep=rest.indexOf('--')
   if(cmd==='run'&&(sep<1||!rest[sep+1]))throw Error('run NAME TASK AGENT RESOURCE... -- executable args...')
   const b=await call({action:'start',actor,id,agent:sid,resources:cmd==='run'?rest.slice(0,sep):rest})
   const session=b.sessions.at(-1)
   print(session)
   if(cmd==='start')return
   const op={actor,id,sid:session.sid}
   let child,busy=false
   const seen=new Set()
   const tick=setInterval(async()=>{
     if(busy)return
     busy=true
     try{
       let snapshot=await call()
       const self=snapshot.sessions.find(s=>s.sid===op.sid)
       if(!self){clearInterval(tick);console.error('Сеанс завершён');return}
       if(self.until-Date.now()<6*60000)snapshot=await call({...op,action:'renew'})
       for(const e of inbox(snapshot,op.sid))if(!seen.has(e.key)){print(e);seen.add(e.key)}
     }catch(e){console.error(e.message)}
     finally{busy=false}
   },60000)
   const stop=()=>child?.kill()
   process.on('SIGINT',stop);process.on('SIGTERM',stop)
   try{
     child=spawn(rest[sep+1],rest.slice(sep+2),{stdio:'inherit',shell:false})
     process.exitCode=await new Promise((ok,fail)=>{child.once('error',fail);child.once('close',code=>ok(code??1))})
   }finally{clearInterval(tick);await call({...op,action:'stop'})}
   return
 }
 if(!['renew','stop','release','ask','reply'].includes(cmd))throw Error('См. README.md')
 const message=cmd==='ask'||cmd==='reply'
 const b=await call(message?{actor,id,action:'comment',text:rest.join(' '),[cmd==='ask'?'to':'replyTo']:sid}:{actor,id,sid,action:cmd,resource:rest[0]})
 print(message?b.events.at(-1):b.sessions)
}
main().catch(e=>{console.error(e.cause?.code==='ECONNREFUSED'?'Запустите start.cmd':e.message);process.exitCode=1})
