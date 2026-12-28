// node Tools/Balance/sea-balance.mjs [--check]
// Fixed global thresholds, 120 m, one purchase per return, earlyMobility (028).
// first8_* are observed end-of-shift totals across routes 0–3. Only route 0
// continued past the old Duo purchase. Blank events fall beyond the trace.
// slow/fast vary ice by ±20% after Navigation I. late_* describe the baseline
// 40-second shifts after the new Duo date. No new speed or landing-site gains.
import {readFileSync,writeFileSync} from 'node:fs'
import assert from 'node:assert/strict'
const dir=new URL('../../DocsForCodex/Research/',import.meta.url)
function read(name){
  const [header,...rows]=readFileSync(new URL(name+'.csv',dir),'utf8').trim().split(/\r?\n/)
  const keys=header.split(',')
  return rows.map(line=>{
    const cells=line.split(',')
    assert.equal(cells.length,keys.length)
    return Object.fromEntries(keys.map((k,i)=>[k,k==='order'?cells[i]:Number(cells[i])]))
  })
}
const archive=read('ProgressionTrials').filter(r=>r.scenario<=3)
const reference=read('RadiusEconomy').filter(r=>r.radius_m===120)
const original=read('PlanetRadius').find(r=>r.radius===120).threshold // 0.25%, rounded to 0.01 m³
const percentages=[.15,.18,.1875,.19,.196,.20,.21,.225,.25]
const f=Math.fround, round=x=>x%1===.5 ? Math.round(x/2)*2 : Math.round(x)
const samples=(v,k)=>v>0 ? Math.max(1,round(f(k*f(Math.sqrt(f(v)))))) : 0
const prices={burner:8,lance:100,bonus:50,radius:32,shore:60,water:300,plateau:120,
  transfer:180,duration:48,sprint:22,spray:30,secondBonus:100,duo:900}

function replay(route,factor){
  let cash=0,ice=0,kg=0,seconds=0
  const bought={}
  const can=key=>!bought[key] && cash>=prices[key]
  function choose(){
    if(!bought.lance) return can('lance')?'lance':'burner'
    if(!bought.water){
      if(ice>=40 && can('water')) return 'water'
      if(bought.shore) return
      if(bought.bonus && can('shore')) return 'shore'
      return can('bonus')?'bonus':'radius'
    }
    if(kg>=48 && can('duo')) return 'duo'
    if(can('shore')) return 'shore'
    if(bought.shore && can('plateau')) return 'plateau'
    if(bought.plateau && can('transfer')) return 'transfer'
    if(bought.transfer && can('duration')) return 'duration'
    if(bought.transfer && can('sprint')) return 'sprint'
    return bought.spray?'secondBonus':'spray'
  }
  const days=route.map((r,i)=>{
    assert.equal(r.shift,i+1)
    const duration=bought.duration?40:30
    const melt=r.ice_m3*(duration/r.seconds)*(bought.shore?factor:1)
    const growth=bought.water?r.growth_kg*(duration/r.seconds):0
    const work=samples(melt,16)+samples(growth,14)
    const bonus=bought.secondBonus ? .4 : bought.bonus ? .2 : 0
    cash+=work+round(f(work*f(bonus)))
    seconds+=duration
    ice+=melt
    kg+=growth
    // Duration was bought before Duo on these runs. Subsequent spending
    // cannot change the recorded melt rates in this fixed-harvest model.
    const buy=bought.duo?null:choose()
    if(buy && can(buy)){
      cash-=prices[buy]
      bought[buy]=r.shift
      if(buy==='duo') assert.ok(bought.duration)
    }
    return {shift:r.shift,ice,melt,seconds}
  })
  return {...bought,days}
}
const crossing=(run,target)=>run.days.find(x=>x.ice>=target)
const fixed=x=>+x.toFixed(2)
const out=[],all=[]
for(const crew of [1,2,4]){
  const traces=[0,1,2,3].map(s=>archive.filter(r=>r.crew===crew && r.scenario===s))
  const first8=traces.map(t=>t[7].total_m3)
  const [slow,base,fast]=[.8,1,1.2].map(k=>replay(traces[0],k))
  all.push(slow,base,fast)
  const ref=reference.find(r=>r.crew===crew)
  assert.deepEqual([base.duration,base.duo,crossing(base,original).shift],
    [ref.early_duration_buy,ref.early_duo,ref.early_sea])
  const after=base.days.slice(base.duo).map(d=>d.melt).sort((a,b)=>a-b)
  const mid=Math.floor(after.length/2), median=(after[mid]+after[after.length-1-mid])/2
  const duoIce=base.days[base.duo-1].ice
  for(const percent of percentages){
    const target=original*percent/.25
    const hit=crossing(base,target)
    // Bounds from changing the order of post-Duo yields, holding their sum
    // and the path to Duo fixed. No probabilities implied by either extreme.
    function reordered(volumes){
      if(duoIce>=target) return hit.shift
      let amount=duoIce
      for(const [i,v] of volumes.entries()) if((amount+=v)>=target) return base.duo+i+1
    }
    out.push({
      crew,percent,target_m3:fixed(target),trace_end:base.days.length,
      first8_min_m3:Math.min(...first8),first8_max_m3:Math.max(...first8),
      duo:base.duo,duo_m3:fixed(duoIce),sea:hit.shift,after_duo:hit.shift-base.duo,surface_s:hit.seconds,
      slow_duo:slow.duo,slow_sea:crossing(slow,target)?.shift,
      fast_duo:fast.duo,fast_sea:crossing(fast,target)?.shift,
      late_min_m3:+after[0].toFixed(3),late_median_m3:fixed(median),late_max_m3:+after.at(-1).toFixed(3),
      large_first_sea:reordered([...after].reverse()),small_first_sea:reordered(after)
    })
  }
}
const csv=[Object.keys(out[0]),...out.map(r=>Object.values(r))].map(r=>r.join(',')).join('\n')+'\n'
const dest=new URL('SeaBalance.csv',dir)
if(process.argv.includes('--check')) assert.equal(readFileSync(dest,'utf8').replaceAll('\r\n','\n'),csv)
else writeFileSync(dest,csv)
console.table(out.map(({crew,percent,duo,sea,after_duo,slow_sea,fast_sea})=>
  ({crew,percent,duo,sea,after_duo,slow_sea:slow_sea??'—',fast_sea})))
// The lower end excludes a crossing before the first allowed return.
for(const first of [1,2]){
  const lo=Math.max(...all.map(r=>r.days[r.duo+first-2].ice))
  const hi=Math.min(...all.map(r=>r.days[r.duo+7].ice))
  console.log(`После Дуэта от ${first} до 8 смен во всех девяти вариантах — ${fixed(lo)} < м³ ≤ ${fixed(hi)}`,
    lo<hi?'':'(нет общего порога)')
}
