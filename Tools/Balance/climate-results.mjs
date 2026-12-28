// node Tools/Balance/climate-results.mjs [--active] [--collect Builds/ClimateLab] [--check]
// Row zero in each climate trace records additional purchases after the
// scanner. OceanTrials already counts that day, its income and its time.
import assert from 'node:assert/strict'
import {readFileSync,writeFileSync} from 'node:fs'
import {join} from 'node:path'
import {base,ranks} from './endgame-shop.mjs'

const read=p=>readFileSync(p,'utf8').replaceAll('\r\n','\n').trimEnd()
const research=name=>new URL('../../DocsForCodex/Research/'+name+'.csv',import.meta.url)
const route=process.argv.includes('--active')?'ClimateActive':'Climate'
const crews=[1,2,4]
const at=process.argv.indexOf('--collect')
const folder=at<0 ? null : process.argv[at+1]
if(at>=0) assert.ok(folder&&!folder.startsWith('--'),'--collect requires a Unity output directory')
const header='crew,day,site,seconds,heat_s,water_s,manual_m3,manual_kg,auto_m3,auto_kg,total_m3,dry_kg,melt,green,temp,work_science,auto_science,balance,orders,clear,planted'
function table(text){
  const [first,...rows]=text.split('\n')
  const keys=first.split(',')
  return rows.map(row=>{
    const data=row.split(',')
    assert.equal(data.length,keys.length,row)
    return Object.fromEntries(keys.map((key,i)=>{
      const x=data[i]
      if(key==='order'||key==='orders') return [key,x]
      assert.ok(x!==''&&Number.isFinite(+x),row)
      return [key,+x]
    }))
  })
}
function collect(){
  const all=[header]
  for(const crew of crews){
    const [head,...rows]=read(join(folder,route,'climate-'+crew+'.csv')).split('\n')
    assert.equal(head,header)
    assert.ok(rows.length && rows.every(x=>x.startsWith(crew+',')))
    all.push(...rows)
  }
  return all.join('\n')
}
const raw=folder ? collect() : read(research(route+'Trials'))
assert.equal(raw.split('\n')[0],header)
const trials=table(raw)
assert.ok(trials.every(r=>crews.includes(r.crew)))
// Each physics run can settle loose ice on slightly different frames. Use
// the actual pre-scanner logs for the active route, too.
function collectStart(){
  const start=['route,crew,shift,site,seconds,ice_m3,growth_kg,science,balance,order,total_m3,biomass_kg,melt_pct,water,first_water_s']
  for(const crew of crews){
    const [head,...rows]=read(join(folder,'Sea','sea0-'+crew+'.csv')).split('\n')
    assert.equal(head,start[0])
    assert.ok(rows.length && rows.every(x=>x.startsWith('0,'+crew+',')))
    start.push(...rows)
  }
  return start.join('\n')
}
const activeRoute=route==='ClimateActive'
const startLog=activeRoute && folder ? collectStart() : read(research(activeRoute?'ClimateActiveStart':'OceanTrials'))
const ocean=table(startLog)
const [map]=table(read(research('EndgameCensus')))
const capacity=map.land_m2*4
const sum=(rows,key)=>rows.reduce((s,x)=>s+x[key],0)
const near=(a,b,eps,where)=>assert.ok(Math.abs(a-b)<=eps,where+' '+a+' vs '+b)
// Mathf.RoundToInt uses ties to even.
function round(n){
  const k=Math.floor(n)
  return n-k===.5 ? k+(k%2) : Math.round(n)
}
function income(ice,kg,levels){
  const rated=(amount,factor,rank)=>amount>0 ?
    round(Math.max(1,round(factor*Math.sqrt(amount)))*(100+rank*15)/100) : 0
  const work=rated(ice,16,levels.IceRate)+rated(kg,14,levels.GreenRate)
  return work+round(work*levels.Bonus*.2)+(work>0 ? levels.ShipIncome*5 : 0)
}
function audit(crew){
  const rows=trials.filter(t=>t.crew===crew)
  assert.ok(rows.length>1,'missing climate route for crew '+crew)
  const early=ocean.filter(t=>t.crew===crew&&(activeRoute||t.target_pct===.18)&&t.route===0&&t.shift<=rows[0].day)
  const sea=early.at(-1)
  assert.equal(sea?.order,'Scanner')
  assert.equal(sea.water,1)
  assert.equal(sea.shift,rows[0].day)
  assert.equal(sea.site,rows[0].site)
  near(sea.total_m3,rows[0].total_m3,.001,'ocean handover')
  assert.ok(rows[0].dry_kg<=sea.biomass_kg+.001)
  const levels=Object.fromEntries(Object.keys(base).map(k=>[k,0]))
  const first={}
  let balance=0,spent=0,eligible=0
  function buy(item,day,r){
    assert.ok(levels[item]<ranks[item],item+' rank, shift '+day)
    switch(item){
      case 'ThermalFleet':
        assert.ok(levels.Duo&&levels.Scanner&&r.melt>=[.0018,.006,.025,.08,.22][levels[item]])
        break
      case 'SeederFleet': assert.ok(levels.ThermalFleet>levels[item]); break
      case 'Climate': assert.ok(levels.SeederFleet>levels[item]); break
      case 'Poles': assert.ok(levels.Navigation===3&&levels.Climate&&r.melt>=.1&&r.green>=.05); break
    }
    const cost=base[item]*2**levels[item]
    levels[item]++
    balance-=cost
    spent+=cost
    assert.ok(balance>=0,item+' price, shift '+day)
    first[item]??=day
  }
  for(const [i,r] of early.entries()){
    assert.equal(r.shift,i+1)
    assert.equal(r.seconds,30+10*levels.Duration)
    assert.equal(r.science,income(r.ice_m3,r.growth_kg,levels),'ocean crew '+crew+' shift '+r.shift)
    balance+=r.science
    if(r.order) buy(r.order,r.shift)
    assert.equal(balance,r.balance)
  }
  let heatReserve=0,seedReserve=0
  for(const [i,r] of rows.entries()){
    const where='crew '+crew+' shift '+r.day
    const last=rows[i-1]
    assert.equal(r.day,sea.shift+i,where)
    assert.equal(r.seconds,i ? 30+10*levels.Duration : 0,where)
    assert.ok(Number.isInteger(r.site)&&r.site>=0&&r.site<=(levels.Poles ? 5 : levels.Navigation),where)
    assert.ok(r.heat_s>=0&&r.water_s>=0&&r.heat_s+r.water_s<=crew*r.seconds+.001,where)
    assert.ok(r.manual_m3>=0&&r.manual_kg>=0&&r.auto_m3>=0&&r.auto_kg>=0,where)
    assert.ok(Number.isInteger(r.clear)&&Number.isInteger(r.planted),where)
    assert.ok(r.clear>=r.planted&&r.clear<=2562&&r.planted>=0,where)
    assert.ok(r.melt>=0&&r.melt<=1&&r.green>=0&&r.green<=1,where)
    assert.equal(r.green===1,r.planted===2562,where)
    near(r.melt,r.total_m3/map.total_m3,2e-7,where)
    near(r.green,r.dry_kg/capacity,2e-7,where)
    near(r.temp,-60+45*Math.sqrt(r.melt)+30*Math.sqrt(r.green),.0006,where)
    if(i){
      near(r.total_m3-last.total_m3,r.manual_m3+r.auto_m3,.002,where)
      // Growth on land that will flood is credited to science but not to the goal.
      const kept=r.dry_kg-last.dry_kg-r.auto_kg
      // CrewResearch subtracts two world masses stored as float. Once
      // terraforming reaches 524288 kg, their spacing becomes 0.0625 kg.
      const massStep=2**(Math.floor(Math.log2(Math.max(1,r.dry_kg+100)))-23)
      assert.ok(kept>=-.01&&kept<=r.manual_kg+massStep+.01,where)
      assert.ok(last.clear<=r.clear&&last.planted<=r.planted&&last.green<=r.green&&last.melt<=r.melt,where)
      assert.ok(last.green<1||last.melt<1,where)
      if(!r.heat_s)assert.equal(r.manual_m3,0,where)
      if(!r.water_s)assert.equal(r.manual_kg,0,where)
      const active=levels.ThermalFleet>0&&(r.manual_m3>=40||r.manual_kg>=80)
      if(active)eligible++
      if(r.auto_m3) assert.ok(levels.ThermalFleet&&r.clear>last.clear,where)
      if(r.auto_kg) assert.ok(levels.SeederFleet&&r.planted>last.planted,where)
      // Drones spend a budget by whole tiles. Capped unspent capacity rolls
      // over, so one shift's output can exceed that shift's advertised rate.
      const boost=(1+.48*Math.log2(crew))*(active?1.2:1)*(1+.2*levels.Climate)*(1+.5*Math.sqrt(last.green))
      const heat=levels.ThermalFleet ? boost*(160+290*levels.ThermalFleet) : 0
      const seeds=levels.SeederFleet ? boost*(310+540*levels.SeederFleet) : 0
      heatReserve=Math.min(heatReserve+heat-r.auto_m3,Math.max(heat,1000))
      seedReserve=Math.min(seedReserve+seeds-r.auto_kg,Math.max(seeds,2000))
      assert.ok(heatReserve>-.1&&seedReserve>-.1,'fleet capacity '+where)
    }else assert.equal(r.manual_m3+r.manual_kg+r.auto_m3+r.auto_kg+r.clear+r.planted,0,where)
    assert.equal(r.work_science,income(r.manual_m3,r.manual_kg,levels),where)
    assert.equal(r.auto_science,levels.ThermalFleet ? 25+round(2*Math.sqrt(r.auto_m3+.5*r.auto_kg)) : 0,where)
    balance+=r.work_science+r.auto_science
    if(r.orders) for(const item of r.orders.split('+')) buy(item,r.day,r)
    assert.equal(r.balance,balance,where)
  }
  const end=rows.at(-1)
  assert.deepEqual([end.melt,end.green,end.clear,end.planted,end.temp],[1,1,2562,2562,15])
  assert.equal(spent+balance,sum(early,'science')+sum(rows,'work_science')+sum(rows,'auto_science'))
  const shift=fn=>rows.find(fn).day
  const north=shift(r=>r.site===4),south=shift(r=>r.site===5)
  assert.ok(north>first.Poles&&south>first.Poles)
  return {
    crew,sea:sea.shift,thermal:first.ThermalFleet,seeder:first.SeederFleet,climate:first.Climate,
    poles:first.Poles,north,south,half_green:shift(r=>r.green>=.5),all_ice:shift(r=>r.melt===1),
    complete:end.day,after_sea:end.day-sea.shift,manual_shifts_after_sea:rows.filter(r=>r.heat_s+r.water_s>0).length,
    productive_shifts_after_sea:rows.filter(r=>r.work_science>0).length,
    bonus_eligible:eligible,after_sea_s:sum(rows,'seconds'),surface_s:sum(early,'seconds')+sum(rows,'seconds'),
    work_science:sum(early,'science')+sum(rows,'work_science'),auto_science:sum(rows,'auto_science'),spent,balance
  }
}
const results=crews.map(audit)
const summary=[Object.keys(results[0]).join(','),...results.map(r=>Object.values(r).join(','))].join('\n')
const outputs=[['ClimateTrials',raw],['ClimateResults',summary]]
if(activeRoute)outputs.push(['ClimateStart',startLog])
for(const [name,data] of outputs){
  const path=research(name.replace('Climate',route))
  if(process.argv.includes('--check')) assert.ok(read(path)===data,name+'.csv differs from reconstructed data')
  else if(folder||name==='ClimateResults')writeFileSync(path,data+'\n')
}
console.log(sum(results,'complete'),'shifts,',sum(results,'after_sea'),'after sea')
console.table(results.map(({crew,sea,poles,all_ice,complete,after_sea,surface_s})=>
  ({crew,sea,poles,all_ice,complete,after_sea,surface_s})))
