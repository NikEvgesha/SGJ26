import {createRequire} from 'node:module'
import {spawn} from 'node:child_process'
import {once} from 'node:events'
import assert from 'node:assert/strict'
const {chromium}=createRequire(import.meta.url)('playwright')
const path=process.argv[2]
if(!path?.includes('tm-board-'))throw Error('Provide a disposable test clone')
const server=spawn(process.execPath,['server.mjs'],{cwd:path,env:{...process.env,KANBAN_PORT:14326},stdio:['ignore','pipe','inherit']})
let browser
try{
 await once(server.stdout,'data')
 browser=await chromium.launch({channel:'chrome',headless:true})
 const p=await browser.newPage({viewport:{width:1400,height:850}})
 p.setDefaultTimeout(12000)
 const errors=[]
 p.on('pageerror',e=>errors.push(e.message))
 await p.goto('http://127.0.0.1:14326')
 await p.waitForSelector('.card')
 await p.selectOption('#actor',{index:1})
 await p.click('#add');await p.fill('#f-title','Тестовая задача');await p.click('#editor button')
 await p.waitForSelector('[data-task="T3"]')
 await p.dragAndDrop('[data-task="T3"]','[data-col="2"]')
 await p.waitForSelector('[data-col="2"] [data-task="T3"]')
 await p.click('[data-task="T3"]')
 await p.fill('#f-agent','Alpha')
 await p.fill('#f-resources','Ship#seat\nShip#mesh')
 await p.click('#claim button')
 await p.waitForSelector('[data-stop]')
 await p.selectOption('#to',{index:1})
 await p.fill('#f-text','Нужно сиденье')
 await p.click('#message button')
 await p.waitForSelector('#messages p')
 await p.click('[data-release]')
 await p.waitForFunction(()=>document.querySelectorAll('[data-release]').length===1)
 await p.click('[data-stop]');await p.waitForSelector('[data-stop]',{state:'detached'})
 await p.click('#close')
 await p.click('a[href="#concept"]')
 await p.click('[data-edit="0"]')
 await p.fill('#f-body','Проверка концепции')
 await p.click('#editor button')
 await p.getByText('Проверка концепции').waitFor()
 await p.click('a[href="#road"]')
 await p.waitForSelector('.road')
 await p.reload();await p.waitForSelector('.road')
 assert.deepEqual(errors,[])
 console.log('Browser OK')
}finally{await browser?.close();server.kill()}
