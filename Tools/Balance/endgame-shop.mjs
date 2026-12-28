// node Tools/Balance/endgame-shop.mjs
// Reconstruct the recorded wallet, then count board offers assuming each is affordable.
// These are earliest returns for this policy, not simulated harvests or victory dates.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8')
const lab=read('Assets/Scripts/Surface/CrewResearch.cs').replace(/\/\/[^\n]*/g,'')
const board=read('Assets/Scripts/Surface/StationProgress.cs')
const keys=/enum Research\s*:\s*byte\s*{([^}]+)}/.exec(lab)[1].trim().split(/\s*,\s*/)
const prices=/int\[\] Prices\s*=\s*{([^}]+)}/.exec(lab)[1].trim().split(/\s*,\s*/).map(Number)
assert.equal(keys.length,prices.length)
assert.match(lab,/Prices\[\(int\)item\]\s*<<\s*Level\(item\)/)
export const base=Object.fromEntries(keys.map((k,i)=>[k,prices[i]]))
export const ranks={}
for(const entry of /int Limit\(Research item\) => item switch\s*{([^}]+)}/.exec(lab)[1].trim().split(',')){
  const [names,value]=entry.trim().split(/\s*=>\s*/)
  for(const key of names==='_'?keys:names.replaceAll('Research.','').split(' or ')) ranks[key]??=Number(value)
}
// The archived 0.0.10 campaigns predate the climate tab. The research
// enum is append-only for save compatibility, so keep its original prefix.
const legacy=keys.slice(0,keys.indexOf('GreenRate')+1)
const offers=[.../Suggestions\s*=\s*{([^}]+)}/.exec(board)[1].matchAll(/Research\.(\w+)/g)]
  .map(m=>m[1]).filter(k=>legacy.includes(k)&&k!=='BurnerRadius')
assert.match(board,/entry.item==Research.BurnerRadius/)
assert.match(board,/price>=cost/)
const total=legacy.reduce((sum,k)=>sum+base[k]*(2**ranks[k]-1),0)
const count=legacy.reduce((sum,k)=>sum+ranks[k],0)
const [header,...lines]=read('DocsForCodex/Research/OceanTrials.csv').trim().split(/\r?\n/)
const fields=header.split(',')
const rows=lines.map(line=>{
  const data=line.split(',')
  assert.equal(data.length,fields.length)
  return Object.fromEntries(fields.map((k,i)=>[k,k==='order'?data[i]:Number(data[i])]))
})

export function endgameShop(crew,route=0){
  const trace=rows.filter(r=>r.crew===crew && r.route===route && r.target_pct===.18)
  const sea=trace.find(r=>r.water)
  assert.equal(sea?.order,'Scanner')
  const levels=Object.fromEntries(keys.map(k=>[k,0]))
  const price=k=>base[k]*2**levels[k]
  const purchases=[]
  let spent=0,cash=0
  function buy(item,shift){
    assert.ok(levels[item]<ranks[item],item)
    const cost=price(item)
    spent+=cost
    purchases.push({shift,item,rank:++levels[item],cost,spent})
    return cost
  }
  for(const [i,row] of trace.entries()){
    assert.equal(row.shift,i+1)
    cash+=row.science
    if(row.order) cash-=buy(row.order,row.shift)
    assert.equal(cash,row.balance)
  }
  // Recorded shifts include deferred Duration I and Sprint I. On this map
  // all offer prerequisites are now met. Equal prices keep the board order.
  for(const k of ['Lance','Water','Duo','Scanner','Transfer','Duration','Sprint']) assert.ok(levels[k],k)
  const earnedAtSea=purchases.find(p=>p.item==='Scanner').spent+sea.balance
  for(let shift=trace.length+1;;shift++){
    const next=offers.filter(k=>levels[k]<ranks[k]).sort((a,b)=>price(a)-price(b))[0]
    if(!next) break
    buy(next,shift)
  }
  const last=item=>purchases.find(p=>p.item===item && p.rank===ranks[item]).shift
  const end=purchases.at(-1).shift
  const shortfall=spent-earnedAtSea
  return {crew,sea:sea.shift,site4:last('Navigation'),sprint5:last('Sprint'),duration5:last('Duration'),
    duo5:last('DuoPower'),end,after_sea:end-sea.shift,board_ranks:purchases.length,board_cost:spent,
    science_needed_after_sea:shortfall,all_ranks:count,all_cost:total,purchases}
}

if(process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href){
  const results=[1,2,4].map(n=>endgameShop(n))
  for(const r of results) assert.deepEqual([r.board_ranks,r.board_cost,r.all_ranks,r.all_cost],[86,23413,100,24149])
  assert.deepEqual(results.map(r=>[r.sea,r.site4,r.sprint5,r.duration5,r.duo5,r.end]),
    [[22,60,70,83,89,89],[14,58,68,81,87,87],[9,57,67,80,86,86]])
  const r=results[0]
  console.log(`Всего ${r.all_ranks} покупок за ${r.all_cost} науки. По доске ${r.board_ranks} за ${r.board_cost}.`)
  console.log('Маршрут 0. Одна покупка по совету за возврат, после журнала всегда хватает науки.')
  console.table(results.map(({crew,sea,site4,sprint5,duration5,duo5,after_sea,science_needed_after_sea})=>
    ({crew,sea,site4,sprint5,duration5,duo5,after_sea,science_needed_after_sea})))
}
