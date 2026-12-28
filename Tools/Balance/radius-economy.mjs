// node Tools/Balance/radius-economy.mjs
// A budget replay of archived harvests, not a terrain or human play simulation.
// Empty cells mean the recorded route ended before the event. No tail extrapolation.
import assert from 'node:assert/strict'
import {readFileSync,writeFileSync} from 'node:fs'

const research=new URL('../../DocsForCodex/Research/',import.meta.url)
function read(name){
  const [header,...lines]=readFileSync(new URL(name+'.csv',research),'utf8').trim().split(/\r?\n/)
  const columns=header.split(',')
  return lines.map(line=>{
    const cells=line.split(',')
    assert.equal(cells.length,columns.length)
    return Object.fromEntries(columns.map((key,i)=>[key,key==='order'?cells[i]:Number(cells[i])]))
  })
}
const radii=read('PlanetRadius').filter(r=>[90,105,120,150].includes(r.radius))
const shifts=read('ProgressionTrials').filter(r=>r.scenario<=3)
const f=Math.fround
const round=x=>x%1===.5 ? Math.round(x/2)*2 : Math.round(x)
const samples=(n,scale)=>n>0 ? Math.max(1,round(f(scale*f(Math.sqrt(f(n)))))) : 0
function income(ice,grown,bonus){
  const work=samples(ice,16)+samples(grown,14)
  return work+round(f(work*f(.2*bonus)))
}

// The old 120 m runs used one upgrade per visit. Verify their earnings and
// balances before using the same rows for any counterfactual calculations.
const costs={BurnerRadius:8,Lance:100,Bonus:50,LanceRadius:32,Water:300,WaterRadius:30,
  Duo:900,DuoRadius:100,Duration:48,LancePower:36,DuoReach:85,Sprint:22,LanceReach:24,
  DuoPower:120,Scanner:90,Navigation:60,Transfer:180}
const price=(ranks,key)=>costs[key]*2**(ranks[key]??0)
function validate(route){
  const levels={}
  let cash=0
  for(const [i,r] of route.entries()){
    assert.equal(r.shift,i+1)
    assert.equal(r.science,income(r.ice_m3,r.growth_kg,levels.Bonus??0))
    cash+=r.science
    if(r.order){
      cash-=price(levels,r.order)
      levels[r.order]=(levels[r.order]??0)+1
    }
    assert.equal(cash,r.balance)
  }
}

// Manual = task 027, followed by Bonus II and Duo. Board = one suggestion
// per return (StationProgress.SuggestedUpgrade). Both then follow SurveyUpgrade.
const manual=['Navigation','Water','Navigation','Transfer','Navigation','Bonus','Duo']
const surveyKit=['DuoRadius','Duration','LancePower','DuoReach','Sprint','LanceReach']
const surveyRanks=['LanceRadius','DuoPower','LanceReach','LancePower','DuoReach','DuoRadius']
function replay(route,threshold,board,afterShore=1,earlyMobility=false){
  const level={Navigation:0,Bonus:0}, event={}
  let ice=0,kg=0,cash=0,seconds=0,next=0
  const can=key=>cash>=price(level,key)
  function suggested(){
    if(level.Duo){
      if(event.sea) return 'Scanner'
      for(const key of surveyKit) if(!level[key] && can(key)) return key
      for(let rank=0;rank<5;rank++) for(const key of surveyRanks)
        if((level[key]??0)===rank && price(level,key)<=cash-costs.Scanner) return key
      return
    }
    if(!level.Lance) return can('Lance')?'Lance':!level.BurnerRadius?'BurnerRadius':null
    if(!level.Water){
      if(ice>=40 && can('Water')) return 'Water'
      if(level.Bonus && !level.Navigation && can('Navigation')) return 'Navigation'
      if(level.Navigation) return
      if(!level.Bonus && can('Bonus')) return 'Bonus'
      if(!level.LanceRadius) return 'LanceRadius'
      return
    }
    if(kg>=48 && can('Duo')) return 'Duo'
    if(level.Navigation>=2 && !level.Transfer && can('Transfer')) return 'Transfer'
    if(level.Navigation<2 && can('Navigation')) return 'Navigation'
    // Optional experiment. Offer the two low-cost mobility upgrades after
    // transfer, without overriding an affordable Duo or changing game code.
    if(earlyMobility && level.Transfer){
      for(const key of ['Duration','Sprint']) if(!level[key] && can(key)) return key
    }
    if(!level.WaterRadius) return 'WaterRadius'
    if(level.Bonus<2) return 'Bonus'
  }
  for(const row of route){
    // Approximate changed shift lengths using the observed rate for that row.
    // Vary only melting productivity from the first possible shore departure.
    const duration=level.Duration?40:30
    const melt=row.ice_m3*(duration/row.seconds)*(event.shore?afterShore:1)
    const growth=level.Water?row.growth_kg*(duration/row.seconds):0
    ice+=melt
    kg+=growth
    seconds+=duration
    cash+=income(melt,growth,level.Bonus)
    if(ice>=threshold && !event.sea){
      event.sea=row.shift
      event.seaSeconds=seconds
    }
    if(event.sea && can('Scanner')) event.scannerAffordable??=row.shift
    // Before Bonus I, take the same purchases on both paths.
    const followPlan=!board && !level.Duo
    do {
      const planned=followPlan && level.Bonus>0
      const key=planned ? manual[next] : suggested()
      if(!key || !can(key) || (key==='Water' && ice<40) || (key==='Duo' && kg<48)) break
      if(planned) next++
      cash-=price(level,key)
      level[key]=(level[key]??0)+1
      if(key==='Navigation' && level.Navigation===1){
        event.shore=row.shift
        event.shoreIce=ice
      }
      if(key==='Duration') event.duration=row.shift
      if(key==='Sprint') event.sprint=row.shift
      if(key==='Navigation' && level.Navigation===3) event.plain=row.shift
      if(key==='Water') event.waterTool=row.shift
      if(key==='Transfer') event.transfer=row.shift
      if(key==='Duo') event.duo=row.shift
      if(key==='Scanner') event.scanner=row.shift
    } while(followPlan && level.Bonus && !level.Duo)
    if(event.scanner) break
  }
  return {...event,missing:+Math.max(0,threshold-ice).toFixed(2)}
}

const result=[]
for(const crew of [1,2,4]){
  const routes=[0,1,2,3].map(s=>shifts.filter(r=>r.crew===crew && r.scenario===s))
  routes.forEach(validate)
  const primary=routes[0] // The other three traces end at the old Duo purchase.
  for(const {radius,threshold,shoreTime} of radii){
    const crossed=primary.find(r=>r.total_m3>=threshold)
    const originalSeconds=crossed && primary.slice(0,crossed.shift).reduce((t,r)=>t+r.seconds,0)
    const manualRuns=routes.map(route=>replay(route,threshold,false))
    const boardRuns=routes.map(route=>replay(route,threshold,true))
    const range=(runs,key)=>{
      const vals=runs.map(r=>r[key])
      assert.ok(vals.every(Number.isFinite))
      const min=Math.min(...vals), max=Math.max(...vals)
      return min===max ? min : min+'..'+max
    }
    const plan=manualRuns[0], advice=boardRuns[0]
    const early=replay(primary,threshold,true,1,true)
    assert.equal(early.transfer,advice.transfer)
    result.push({
      radius_m:radius,crew,threshold_m3:threshold,base_run_s:shoreTime,
      base_work_after_2s: +(28-shoreTime).toFixed(2),
      plan_shore_buy:range(manualRuns,'shore'),board_shore_buy:range(boardRuns,'shore'),
      board_max_m3_at_shore_buy:+Math.max(...boardRuns.map(r=>r.shoreIce)).toFixed(3),
      plan_water_tool:range(manualRuns,'waterTool'),board_water_tool:range(boardRuns,'waterTool'),
      plan_transfer:range(manualRuns,'transfer'),board_transfer:range(boardRuns,'transfer'),
      trace_end:primary.at(-1).shift,trace_sea:crossed?.shift,trace_sea_s:originalSeconds,
      plan_duo:plan.duo,plan_sea:plan.sea,plan_sea_s:plan.seaSeconds,
      board_duo:advice.duo,board_sea:advice.sea,board_sea_s:advice.seaSeconds,
      board_shortfall_m3:advice.missing,
      board_scanner_affordable:advice.scannerAffordable,board_scanner:advice.scanner,
      board_sea_80pct:replay(primary,threshold,true,.8).sea,
      board_sea_120pct:replay(primary,threshold,true,1.2).sea,
      plan_plain_buy:range(manualRuns,'plain'),
      board_duration_buy:advice.duration,board_sprint_buy:advice.sprint,
      early_duration_buy:early.duration,early_sprint_buy:early.sprint,
      early_duo:early.duo,early_sea:early.sea,early_sea_s:early.seaSeconds
    })
  }
}
const csv=[Object.keys(result[0]),...result.map(r=>Object.values(r))].map(r=>r.join(',')).join('\n')
const output=new URL('RadiusEconomy.csv',research)
if(process.argv.includes('--check')) assert.equal(readFileSync(output,'utf8').replaceAll('\r\n','\n'),csv+'\n')
else writeFileSync(output,csv+'\n')
console.log('До берега и Водоплюя учтены четыре направления. После них доступна только длинная запись 0.')
console.log('Пустые ячейки означают конец записи. Изменение скорости добычи после навигации I — сценарий для проверки чувствительности.')
console.log(csv)
