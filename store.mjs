import {randomUUID} from 'node:crypto'
import {spawn} from 'node:child_process'
import {readFile} from 'node:fs/promises'
import {change} from './model.mjs'

export function repository(cwd){
  function git(args,input){
    return new Promise((ok,fail)=>{
      const p=spawn('git',args,{cwd,windowsHide:true,env:{...process.env,GIT_TERMINAL_PROMPT:'0',GCM_INTERACTIVE:'Never'},timeout:25000})
      let out='',err=''
      p.stdout.setEncoding('utf8');p.stderr.setEncoding('utf8')
      p.stdout.on('data',d=>out+=d);p.stderr.on('data',d=>err+=d)
      p.on('error',fail);p.stdin.on('error',()=>{});p.stdin.end(input)
      p.on('close',code=>code?fail(new Error(args[0]+' · '+err.slice(-400))):ok(out.trimEnd()))
    })
  }
  const run=(...a)=>git(a)
  async function sync(){
    if(await run('branch','--show-current')!=='kanban')throw Error('Нужна ветка kanban')
    await run('fetch','--quiet','--no-tags','origin','refs/heads/kanban:refs/remotes/origin/kanban')
    let hash=await run('rev-parse','origin/kanban')
    if(await run('status','--porcelain','--untracked-files=no'))throw Error('Есть ручные изменения. Сохраните их через Git.')
    if((await run('rev-parse','HEAD'))!==hash){
      await run('merge-base','--is-ancestor','HEAD',hash)
      await run('merge','--quiet','--ff-only',hash)
    }
    return {hash,data:JSON.parse(await run('show',hash+':board.json'))}
  }
  async function update(op){
    const marker=randomUUID()
    let committed
    for(let i=0;i<4;i++){
      const {hash,data}=await sync()
      if(committed&&await run('log','-1','--format=%H','--grep='+marker,hash))return data
      const next=change(data,op)
      const blob=await git(['hash-object','-w','--stdin'],JSON.stringify(next,null,2)+'\n')
      const entries=await run('ls-tree','-z',hash)
      const board=/100644 blob [a-f0-9]+\tboard\.json\0/
      if(!board.test(entries))throw Error('Не найден board.json')
      const tree=await git(['mktree','-z'],entries.replace(board,'100644 blob '+blob+'\tboard.json\0'))
      committed=await run('commit-tree',tree,'-p',hash,'-m','Board '+op.action+' '+marker)
      try{await run('push','--quiet','origin',committed+':refs/heads/kanban')}
      catch(err){if(i===3)throw err;continue}
      await run('merge','--quiet','--ff-only',committed).catch(()=>{})
      return next
    }
  }
  async function devlog(){
    let offline=false
    try{await run('fetch','--quiet','--no-tags','--no-write-fetch-head','origin','refs/heads/master:refs/remotes/origin/master')}
    catch{offline=true}
    const output=await run('log','-z','--format=%H%x00%ct%x00%an%x00%s','origin/master','--')
    const fields=output.split('\0'),commits=[]
    for(let i=0;i+3<fields.length;i+=4){
      const [key,ts,author,title]=fields.slice(i,i+4)
      commits.push({key,at:Number(ts)*1000,author:author.slice(0,160)||'Git',title:title.slice(0,600)||'Без описания'})
    }
    return {offline,commits}
  }
  return {devlog,sync,update,local:async()=>JSON.parse(await readFile(cwd+'/board.json','utf8'))}
}
