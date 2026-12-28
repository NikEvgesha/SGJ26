// Run from repository root, node Tools/Balance/ocean-results.mjs [--collect directory] [--check]
// The three folders hold independent OceanReview runs with the same map, controls,
// recommendation policy and tools. Only IceOcean.UnlockFraction is varied.
import {readFileSync, writeFileSync} from 'node:fs'
import {join} from 'node:path'
import assert from 'node:assert/strict'

const docs=new URL('../../DocsForCodex/Research/',import.meta.url)
const read=f=>readFileSync(f,'utf8').replaceAll('\r\n','\n').trimEnd()
const names=[[.18,'Final'],[.20,'Current'],[.25,'Original']]
const header='route,crew,shift,site,seconds,ice_m3,growth_kg,science,balance,order,total_m3,biomass_kg,melt_pct,water,first_water_s'
const trials=new URL('OceanTrials.csv',docs)
const summary=new URL('OceanResults.csv',docs)
const collect=process.argv.indexOf('--collect')
const check=process.argv.includes('--check')
const code=read(new URL('../../Assets/Scripts/Planet/IceOcean.cs',import.meta.url))
const fraction=Number(/UnlockFraction\s*=\s*([.\d]+)f/.exec(code)?.[1])
assert.ok(Math.abs(fraction*100-names[0][0])<1e-6,'Review current ocean target')
const runs=[0,1,2], crews=[1,2,4]
let lines=['target_pct,'+header]
if(collect>=0){
  const folder=process.argv[collect+1]
  for(const [pct,trial] of names) for(const route of runs) for(const n of crews){
    const [first,...data]=read(join(folder,trial,'sea'+route+'-'+n+'.csv')).split('\n')
    assert.equal(first,header)
    assert.ok(data.length && data.every(r=>r.startsWith(route+','+n+',')))
    lines.push(...data.map(row=>pct+','+row))
  }
}else lines=read(trials).split('\n')
const fields=lines[0].split(',')
const rows=lines.slice(1).map(line=>{
  const vals=line.split(',')
  assert.equal(vals.length,fields.length)
  return Object.fromEntries(fields.map((key,i)=>{
    if(key==='order')return [key,vals[i]]
    assert.ok(vals[i] && Number.isFinite(+vals[i]))
    return [key,+vals[i]]
  }))
})
const results=[]
let checked=0
for(const [target] of names) for(const route of runs) for(const crew of crews){
  const shifts=rows.filter(t=>t.target_pct===target && t.route===route && t.crew===crew)
  assert.ok(shifts.length)
  const unlock=item=>shifts.find(t=>t.order===item)?.shift
  const sea=shifts.find(t=>t.water)
  assert.ok(sea && sea.first_water_s>0 && sea.first_water_s<=sea.seconds)
  assert.ok(unlock('Scanner')>=sea.shift)
  assert.ok(unlock('Transfer')>unlock('Navigation') && unlock('Duo')>unlock('Water'))
  let sites=1,total=0,volume=0,kg=0,checkedInCampaign=0
  for(const day of shifts){
    assert.equal(day.shift,++checkedInCampaign)
    assert.ok(day.site<sites && (day.site===0 || route!==1))
    if(day.order==='Navigation')sites++
    assert.equal(day.seconds,day.shift>unlock('Duration')?40:30)
    assert.equal(day.water,Number(day.melt_pct>=target))
    assert.equal(day.first_water_s>0,day===sea)
    assert.ok(day.balance>=0 && day.science>=0)
    assert.ok(Math.abs(day.total_m3-volume-day.ice_m3)<.002)
    assert.ok(Math.abs(day.biomass_kg-kg-day.growth_kg)<.002)
    assert.ok(Math.abs(day.total_m3-day.melt_pct*424092.126/100)<.002)
    volume=day.total_m3
    kg=day.biomass_kg
    if(day.shift<sea.shift)total+=day.seconds
    checked++
  }
  if(target===names[0][0]){
    assert.ok(unlock('Duration')>unlock('Transfer') && unlock('Sprint')>unlock('Transfer'))
    assert.ok(sea.shift>unlock('Duo'),'Inspect simultaneous milestones')
  }
  results.push({target_pct:target,route,crew,duo:unlock('Duo'),shore_buy:unlock('Navigation'),
    transfer_buy:unlock('Transfer'),duration_buy:unlock('Duration'),sprint_buy:unlock('Sprint'),
    sea_shift:sea.shift,sea_in_shift_s:sea.first_water_s,sea_surface_s:+(total+sea.first_water_s).toFixed(3),
    scanner_buy:unlock('Scanner'),total_by_return_m3:sea.total_m3})
}
assert.equal(checked,rows.length)
const csv=[Object.keys(results[0]),...results.map(Object.values)].map(row=>row.join(',')).join('\n')
if(check) {
  assert.equal(read(summary),csv)
  if(collect>=0) assert.equal(read(trials),lines.join('\n'))
} else {
  if(collect>=0)writeFileSync(trials,lines.join('\n')+'\n')
  writeFileSync(summary,csv+'\n')
}
console.log(rows.length,'shifts,',results.length,'campaigns')
console.table(results.filter(r=>r.target_pct===names[0][0]))
