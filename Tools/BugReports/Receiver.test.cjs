// Run with Node. No account, outgoing requests or real reports are used.
const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const storage=new Map(),rows=[],notes=new Map();
let busy=false;
const sheet={
  getLastRow:()=>2+rows.length,getMaxRows:()=>1000,
  getRange(row,col){return {
    setValues:values=>{ rows[row-3]=values[0]; },
    setNote:value=>notes.set(row,value),getNote:()=>notes.get(row),
    createTextFinder:id=>({
      matchEntireCell(){return this;}, matchCase(){return this;},
      findNext(){const i=rows.findIndex(r=>r[0]===id);return i<0?null:{getRow:()=>i+3};}
    })
  }}
};
const mocks={
  LockService:{getScriptLock:()=>({tryLock:()=>!busy,hasLock:()=>!busy,releaseLock(){}})},
  PropertiesService:{getScriptProperties:()=>({getProperty:k=>storage.get(k),setProperty:(k,v)=>storage.set(k,v)})},
  SpreadsheetApp:{openById:()=>({getSheetByName:()=>sheet}),flush(){}},
  Utilities:{formatDate:d=>d.toISOString()},
  ContentService:{MimeType:{JSON:1},createTextOutput:t=>({setMimeType:()=>JSON.parse(t)})},
  console
};
const send=vm.runInNewContext(fs.readFileSync(__dirname+'/Receiver.gs','utf8')+'\ndoPost',mocks);
const payload={id:'TM-0123456789abcdef',description:'=1+1',log:'player moved',stage:'Хаб',role:'Гость',version:'0.0.2',shift:0,players:2};
function post(data) {
  const contents=JSON.stringify({...payload,...data});
  return send({postData:{contents,length:Buffer.byteLength(contents)}});
}
assert.equal(post().id,payload.id);
assert.equal(rows[0][1],"'=1+1");
assert.equal(notes.get(3),payload.log);
assert.ok(post({log:'duplicate'}).ok);
assert.equal(rows.length,1);
assert.equal(notes.get(3),payload.log);
for(const data of [{description:'  '},{description:'x'.repeat(601)},{players:9},{stage:'x'},{log:'x'.repeat(24001)},{log:''},{version:'=1'},{id:'invalid'}])assert.equal(post(data).ok,false);
busy=true;
assert.equal(post().ok,false);
busy=false;
for(let i=0;i<18;i++)assert.ok(post({id:'TM-'+i.toString(16).padStart(16,'0')}).ok);
assert.equal(post().ok,false);
assert.equal(rows.length,19);
console.log('PASS attachment, retries, validation, literal text, locking, rate limit');
