// node Tools/Balance/planet-routes.mjs <PlanetSizeReview Travel directory>
import {readFileSync,writeFileSync} from 'node:fs'
import {join} from 'node:path'
import assert from 'node:assert/strict'
const dir=process.argv[2]
function rows(name){
  const [headers,...data]=readFileSync(join(dir,name+'.csv'),'utf8').trim().split(/\r?\n/)
  const cols=headers.split(',')
  return data.map(line=>{
    const values=line.split(',')
    assert.equal(values.length,cols.length)
    return Object.fromEntries(cols.map((key,i)=>[key,key==='route'?values[i]:Number(values[i])]))
  })
}
const summary=[],team=[]
const mean=values=>values.reduce((a,b)=>a+b,0)/values.length
const round=n=>Math.round(100*n)/100
const deck=rows("grid")
assert.equal(deck.length,2562)
const belt=Math.sin(15*Math.PI/180)
for(const r of [60,90,105,120,150]){
  const [land]=rows("land"+r),runs=rows("runs"+r),tracks=rows("tracks"+r)
  const sprint=runs.filter(t=>t.route==='sprint')
  const run=(mode,angle=0)=>runs.find(t=>t.route===mode && t.heading===angle)
  assert.equal(sprint.length,24)
  assert.ok(land.shoreTime>0 && land.lance>0 && land.burner>0)
  assert.ok(tracks.every(t=>t.cell>=0 && t.cell<deck.length))
  summary.push({...land,walk:round(run("walk").distance),sprint:round(run("sprint").distance),
    workingSeconds:round(mean(sprint.map(t=>t.work))),southExit:run("sprint",270).firstExit,
    fullRoutes:sprint.filter(t=>t.firstExit<0).length,stalled:round(Math.max(...sprint.map(t=>t.stalled)))})
  for(const route of ["lanes","group","fan"])for(const seconds of [15,20,30])for(const size of [1,2,3,4,8]){
    const samples=tracks.filter(t=>t.route===route && t.slot<size && t.t<=seconds)
    assert.equal(samples.length,(seconds*5+1)*size)
    const seen=new Set(),visits=new Set()
    const end=samples.filter(t=>t.t===seconds)
    for(const t of samples)if(Math.abs(t.y)<=belt){
      seen.add(t.cell)
      visits.add(t.slot+":"+t.cell)
    }
    const outside=round(size*seconds-end.reduce((n,t)=>n+t.work,0))
    if(route==="lanes")assert.ok(outside<.1)
    team.push({r,route,seconds,size,tiles:seen.size,teamMetres:round(end.reduce((n,t)=>n+t.m,0)),
      repeatPct:round(100*(1-seen.size/visits.size)),outsidePlayerSeconds:outside})
  }
}
for(const [name,table] of [["radius",summary],["crew",team]]){
  const csv=[Object.keys(table[0]),...table.map(v=>Object.values(v))].map(row=>row.join(',')).join('\n')+'\n'
  writeFileSync(join(dir,name+'.csv'),csv)
}
console.table(summary)
console.table(team.filter(t=>t.seconds===30 && t.route==="lanes"))
