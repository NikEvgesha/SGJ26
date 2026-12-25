import {test} from 'node:test'
import assert from 'node:assert/strict'
import {mkdtemp,copyFile,readFile,writeFile} from 'node:fs/promises'
import {tmpdir} from 'node:os'
import {join} from 'node:path'
import {execFileSync} from 'node:child_process'
import {repository} from './store.mjs'
import {change,ttl,people} from './model.mjs'
const base=JSON.parse(await readFile(new URL('board.json',import.meta.url)))
base.tasks=[];base.events=[];base.sessions=[]
const create={action:'save',actor:people[0],title:'Test'}
const id='T1',actor=people[1]
test('Parallel work, explicit override, request, partial release, stop, TTL and stale edits',()=>{
 const b=change(base,create)
 const start={action:'start',actor,id,resources:['Ship#mesh','Gun'],agent:'A'}
 const a=change(b,start,0),sid=a.sessions[0].sid
 const c=change(a,{...start,resources:['Ship#balance']},1)
 assert.equal(c.sessions.length,2)
 const overlap={...start,actor:people[2],resources:['GUN#scope']}
 assert.throws(()=>change(c,overlap,2),e=>e.signature===sid)
 assert.equal(change(c,{...overlap,confirm:sid},3).sessions.length,3)
 const d=change(c,{action:'comment',id,actor,to:sid,text:'please release'},4)
 assert.equal(d.events.at(-1).to,sid)
 const f=change(d,{action:'release',id,sid,actor,resource:'Gun'},5)
 assert.equal(change(f,overlap,6).sessions.length,3)
 assert.equal(change(f,{action:'stop',id,sid,actor},7).sessions.length,1)
 assert.equal(change(f,overlap,ttl+2).sessions.length,1)
 assert.throws(()=>change(f,{...create,id,rev:0}),{status:409})
})
test('Concurrent clones publish and converge, stale writes rejected',async()=>{
 const path=await mkdtemp(join(tmpdir(),'tm-board-'))
 const git=(dir,...args)=>execFileSync('git',['-C',dir,...args],{encoding:'utf8',stdio:['ignore','pipe','pipe']})
 git(path,'init','--bare','-b','kanban','remote')
 const a=join(path,'one'),b=join(path,'two')
 function clone(name){
   git(path,'clone','remote',name)
   git(join(path,name),'config','user.name','Test');git(join(path,name),'config','user.email','test@example.org')
 }
 clone('one')
 await writeFile(join(a,'board.json'),JSON.stringify(base,null,2)+'\n')
 for(const f of ['index.html','app.js','model.mjs','store.mjs','server.mjs','style.css','Station.png','StationProgressNear.png','Cave.png','ThirdPerson.png'])await copyFile(new URL(f,import.meta.url),join(a,f))
 git(a,'add','.');git(a,'commit','-m','seed');git(a,'push','origin','kanban')
 clone('two')
 const x=repository(a),y=repository(b)
 await Promise.all([x.update(create),y.update({...create,title:'Second'})])
 const left=(await x.sync()).data,right=(await y.sync()).data
 assert.deepEqual(left,right)
 assert.equal(left.tasks.length,2)
 await x.update({action:'move',actor,id,rev:1,status:'В работе'})
 await assert.rejects(y.update({...create,id,rev:1}),{status:409})
 assert.equal((await y.sync()).data.tasks[0].owner,actor)
 console.log('Test copy',a)
})
