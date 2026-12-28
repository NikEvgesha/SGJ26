// node Tools/Balance/endgame-results.mjs [--collect <directory>] [--check]
// The census and per-shift logs are measurements. The final column groups
// of EndgameResults are work equivalents at sampled rates, not win dates.
import {readFileSync,writeFileSync} from 'node:fs'
import {join} from 'node:path'
import assert from 'node:assert/strict'
import {endgameShop} from './endgame-shop.mjs'

const docs=new URL('../../DocsForCodex/Research/',import.meta.url)
const read=p=>readFileSync(p,'utf8').replaceAll('\r\n','\n').trimEnd()
const at=process.argv.indexOf('--collect')
const folder=at<0 ? null : process.argv[at+1]
const teams=[1,2,4]
const check=process.argv.includes('--check')
const tables=new Map()
function table(raw){
  const [head,...lines]=raw.split('\n')
  const keys=head.split(',')
  return lines.map(row=>{
    const values=row.split(',')
    assert.equal(keys.length,values.length)
    return Object.fromEntries(keys.map((key,i)=>{
      if (key==='orders'||key==='order') return [key,values[i]]
      assert.ok(values[i]!=='' && Number.isFinite(+values[i]),key)
      return [key,+values[i]]
    }))
  })
}
function collect(name,path){
  let data
  if(!folder) data=read(new URL(name,docs))
  else if(!path.includes('#')) data=read(join(folder,path))
  else {
    const concat=[]
    for(const n of teams){
      const [head,...lines]=read(join(folder,path.replace('#',n))).split('\n')
      if(!concat.length)concat.push(head)
      assert.equal(concat[0],head)
      assert.ok(lines.every(row=>row.startsWith(n+',')))
      concat.push(...lines)
    }
    data=concat.join('\n')
  }
  tables.set(name,data)
  return table(data)
}
const sum=(rows,key)=>rows.reduce((s,x)=>s+x[key],0)
const near=(a,b,eps=.02)=>assert.ok(Math.abs(a-b)<=eps,`${a} != ${b}`)
const [map]=collect('EndgameCensus.csv','Endgame/census.csv')
const runs=collect('EndgameTrials.csv','Endgame/after-#.csv')
const samples=collect('EndgamePasses.csv','Passes/strip-#.csv')
const early=table(read(new URL('OceanTrials.csv',docs)))
near(map.belt_m2*2.1,map.belt_m3,10)
near(map.high_dry_kg,4*map.high_dry_m2)
assert.ok(map.high_dry_m2<map.low_dry_m2 && map.low_dry_m2<map.belt_m2)
assert.ok(map.belt_m3>map.datum_m3 && map.belt_m3<map.total_m3*.27)
if(folder){
  const terrain=table(read(join(folder,'Endgame/terrain.csv')))
  assert.equal(new Set(terrain.map(t=>t.quad)).size,terrain.length)
  for(const [key,col] of Object.entries({belt_m3:'ice_m3',belt_m2:'soil_m2',
      high_dry_cells:'cells',high_dry_m2:'dry_m2',border_cells:'edge_cells'}))
    near(sum(terrain,col),map[key],.001)
  const avg=terrain.reduce((n,q)=>n+q.ice_m3*q.nearest_m,0)/map.belt_m3
  console.log('Mean arc to closest pad, ice weighted (m)',avg.toFixed(1))
}
const results=[]
for(const crew of teams){
  const shop=endgameShop(crew)
  const first=early.filter(x=>x.target_pct===.18 && x.route===0 && x.crew===crew && x.shift<=shop.sea)
  const ms=runs.filter(r=>r.crew===crew)
  const sea=first.at(-1), cap=ms.find(x=>x.finished)
  assert.ok(cap)
  const levels={}
  let balance=0
  const buy=item=>{
    const rank=levels[item]=(levels[item]??0)+1
    const order=shop.purchases.find(o=>o.item===item && o.rank===rank)
    assert.ok(order,item+' '+rank)
    balance-=order.cost
    assert.ok(balance>=0)
  }
  for(const row of first){
    balance+=row.science
    if(row.order)buy(row.order)
    assert.equal(balance,row.balance)
  }
  assert.equal(sea.order,'Scanner')
  near(ms[0].total_m3,sea.total_m3)
  near(ms[0].total_kg,sea.biomass_kg)
  for (const [i,r] of ms.entries()){
    const prev=ms[i-1]
    assert.equal(r.shift,sea.shift+i)
    assert.equal(r.finished,+(r.shift>=cap.shift))
    assert.ok(r.site>=0 && r.site<=levels.Navigation)
    assert.equal(r.seconds,i ? 30+10*(levels.Duration??0) : 0)
    assert.ok(r.heat_s+r.water_s<=r.seconds*crew && r.dry_kg<=r.total_kg+.01)
    if(i){
      near(prev.total_m3+r.ice_m3,r.total_m3)
      near(prev.total_kg+r.growth_kg,r.total_kg)
      near(prev.dry_kg+r.dry_gain_kg,r.dry_kg)
      near(r.heat_r,.81+.1*(levels.LanceRadius??0)+.08*(levels.DuoRadius??0))
      near(r.water_r,.7+.1*(levels.WaterRadius??0)+.08*(levels.DuoRadius??0))
    }
    balance+=r.science
    if(r.orders)r.orders.split('+').forEach(buy)
    assert.equal(balance,r.balance)
  }
  assert.equal(Object.values(levels).reduce((s,k)=>s+k,0),shop.board_ranks)
  assert.equal(sum(ms,'science')+sum(first,'science')-balance,shop.board_cost)
  const probe=samples.filter(s=>s.crew===crew)
  const group=mode=>probe.filter(s=>s.pass===mode)
  const cuts=group(1),wets=group(2),mix=ms.filter(x=>x.shift>cap.shift).concat(group(0))
  assert.equal(probe.length,12)
  for(const rows of [cuts,wets,group(0),mix.slice(0,4)]){
    assert.equal(rows.length,4)
    assert.equal(new Set(rows.map(r=>r.site)).size,4)
    assert.ok(rows.every(x=>x.seconds===80 && x.water_s+x.heat_s<=80*crew))
  }
  for(let i=0;i<4;i++){
    assert.equal(cuts[i].visit,wets[i].visit)
    assert.equal(cuts[i].site,wets[i].site)
    assert.equal(cuts[i].water_s+wets[i].heat_s+cuts[i].growth_kg+wets[i].ice_m3,0)
  }
  const rate=(group,key)=>sum(group,key)/group.length
  // Split a mixed shift according to player-seconds holding each trigger.
  // The count includes misses. The same second cannot do both jobs.
  const share=sum(mix,'heat_s')/(sum(mix,'heat_s')+sum(mix,'water_s'))
  const rates=[
    ['mixed',rate(mix,'ice_m3')/share,rate(mix,'dry_gain_kg')/(1-share)],
    ['passes',rate(cuts,'ice_m3'),rate(wets,'dry_gain_kg')]
  ]
  for(const [mode,heat,water] of rates){
    assert.ok(heat>0 && water>0)
    const ramp=cap.shift-sea.shift
    const thaw=(map.belt_m3-cap.total_m3)/heat
    const grow=(map.high_dry_kg-cap.dry_kg)/water
    // Work equivalent only. No assumption that every last cell is aimable.
    const combine=(a,b)=>mode==='passes' ? Math.ceil(a)+Math.ceil(b) : Math.ceil(a+b)
    const extra=ramp+combine(thaw,grow)
    // If an unchanged mixed cycle keeps the same duty split even when
    // one task runs out, it can only finish at the rate of the slower task.
    const fixed=mode==='mixed' ? ramp+Math.ceil(Math.max(thaw/share,grow/(1-share))) : ''
    if(mode==='mixed')assert.ok(fixed>=extra)
    const globalWork=ramp+combine((map.total_m3-cap.total_m3)/heat,(4*map.land_m2-cap.dry_kg)/water)
    const surface=sum(ms.slice(1,1+ramp),'seconds')+80*(extra-ramp)
    const f=n=>+n.toFixed(2)
    results.push({
      crew,mode,sea:sea.shift,cap:cap.shift,ramp,
      one_pct:ms.find(x=>x.total_m3>=.01*map.total_m3)?.shift,
      ice_pct_at_cap:f(100*cap.total_m3/map.belt_m3),dry_pct_at_cap:f(100*cap.dry_kg/map.high_dry_kg),
      heat_m3_per_shift:f(heat),water_kg_per_shift:f(water),
      thaw_equiv:f(thaw),irrigate_equiv:f(grow),
      belt_after_sea:extra,belt_from_start:extra+sea.shift,surface_h_after_sea:f(surface/3600),
      same_cycle_after_sea:fixed,hypothetical_unrestricted_after_sea:globalWork
    })
  }
}
assert.equal(samples.length,36)
assert.equal(runs.length,results.filter(r=>r.mode==='mixed').reduce((n,r)=>n+r.ramp+5,0))
const keys=Object.keys(results[0])
tables.set('EndgameResults.csv',[keys.join(','),...results.map(r=>keys.map(k=>r[k]).join(','))].join('\n'))
for(const [name,data] of tables){
  const path=new URL(name,docs)
  if(check) assert.equal(read(path),data,name)
  else if(folder || name==='EndgameResults.csv')writeFileSync(path,data+'\n')
}
console.log(runs.length-teams.length,'post-scanner shifts +',samples.length,'tool tests')
console.table(results.map(({crew,mode,cap,ramp,thaw_equiv,irrigate_equiv,belt_after_sea,belt_from_start})=>
  ({crew,mode,cap,ramp,thaw_equiv,irrigate_equiv,belt_after_sea,belt_from_start})))
