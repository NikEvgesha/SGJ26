import http from 'node:http'
import {readFile} from 'node:fs/promises'
import {fileURLToPath} from 'node:url'
import {repository} from './store.mjs'
import {people,columns,ttl} from './model.mjs'
const repo=repository(fileURLToPath(new URL('.',import.meta.url)))
const port=Number(process.env.KANBAN_PORT||4326),host='127.0.0.1:'+port
let data=await repo.local(),queue=Promise.resolve(),last=0
function serial(fn){
  const p=queue.then(fn)
  queue=p.catch(()=>{})
  return p
}
const files={'/devlog.js':'devlog.js','/':'index.html','/app.js':'app.js','/style.css':'style.css','/Cave.png':'Cave.png','/Station.png':'Station.png','/ThirdPerson.png':'ThirdPerson.png','/StationProgressNear.png':'StationProgressNear.png'}
http.createServer(async(req,res)=>{
  const json=(o,status=200)=>{res.writeHead(status,{'Content-Type':'application/json; charset=utf-8'});res.end(JSON.stringify(o))}
  res.setHeader('Cache-Control','no-store')
  res.setHeader('Content-Security-Policy',"default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'")
  res.setHeader('X-Content-Type-Options','nosniff')
  if(req.headers.host!==host||req.headers.origin&&req.headers.origin!=='http://'+host)return json({},403)
  const snapshot=()=>({...data,sessions:data.sessions.filter(s=>s.until>Date.now()),last,people,columns,ttl})
  try{
    if(req.method==='GET'&&Object.hasOwn(files,req.url)){
      const f=files[req.url]
      res.setHeader('Content-Type',f.endsWith('png')?'image/png':f.endsWith('css')?'text/css':f.endsWith('js')?'text/javascript':'text/html; charset=utf-8')
      return res.end(await readFile(new URL(f,import.meta.url)))
    }
    if(req.method==='GET'&&req.url==='/api/devlog'){
      return json(await repo.devlog())
    }
    if(req.method==='GET'&&['/api','/api/refresh'].includes(req.url)){
      return await serial(async()=>{
        if(req.url==='/api/refresh'||Date.now()-last>10000){
          try{data=(await repo.sync()).data;last=Date.now()}
          catch{ return json({...snapshot(),offline:true}) }
        }
        json(snapshot())
      })
    }
    if(req.method!=='POST'||req.url!=='/api'||req.headers['content-type']!=='application/json')return json({},404)
    let buf=''
    req.setEncoding('utf8')
    for await(const part of req){buf+=part;if(buf.length>200000)return json({},413)}
    const op=JSON.parse(buf)
    return await serial(async()=>{data=await repo.update(op);last=Date.now();json(snapshot())})
  }catch(err){
    if(!err.status)console.error(err.message)
    json({error:err.status?err.message:'Не удалось подтвердить запись в Git. Обновите доску перед повтором.',conflicts:err.conflicts,signature:err.signature},err.status||503)
  }
}).listen(port,'127.0.0.1',()=>console.log('http://'+host))
