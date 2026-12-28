// node Tools/Balance/ship-routes.mjs
// Replay the recorded harvests, without simulating new routes, tool radii or travel time.
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'

const file=new URL('../../DocsForCodex/Research/ProgressionTrials.csv',import.meta.url)
const [header,...lines]=readFileSync(file,'utf8').trim().split(/\r?\n/)
const columns=header.split(',')
const rows=lines.map(line=>{
  const values=line.split(',')
  assert.equal(values.length,columns.length)
  return Object.fromEntries(columns.map((key,i)=>[key,key==='order'?values[i]:Number(values[i])]))
}).filter(row=>row.scenario>=0 && row.scenario<=3)

// Match Mathf.RoundToInt (ties to even) and float arithmetic in CrewResearch.
const f=Math.fround
const round=x=>x%1===.5 ? Math.round(x/2)*2 : Math.round(x)
const samples=(n,scale)=>n>0 ? Math.max(1,round(f(scale*f(Math.sqrt(f(n)))))) : 0
function income(row,bonus,water){
  const work=samples(row.ice_m3,16)+(water?samples(row.growth_kg,14):0)
  return work+round(f(work*f(.2*bonus)))
}

// Keep every recorded purchase up to and including Bonus I. Spend the surplus
// immediately. Each new purchase applies to work starting on the following shift.
const prices={site2:60,water:300,site3:120,transfer:180,site4:240}
function replay(route,start,order){
  let cash=route[start].balance, next=0
  const bought={}
  for(const row of route.slice(start)){
    if(row!==route[start]) cash+=income(row,1,!!bought.water)
    while(next<order.length){
      const item=order[next]
      if(cash<prices[item] || (item==='water' && row.total_m3<40)) break
      cash-=prices[item]
      bought[item]=row.shift
      next++
    }
    if(next===order.length) break
  }
  assert.equal(next,order.length,'Insufficient recorded shifts for '+order[next])
  return bought
}

// Independent comparison: buy ship income I alongside the recorded Bonus I.
// All other historical purchases must remain affordable on their original days.
function payback(route,start){
  let net=-25, shifts
  for(const row of route.slice(start)){
    if(row!==route[start] && row.science>0) net+=5
    assert.ok(row.balance+net>=0,'Ship income would displace an existing purchase')
    if(net>=0 && shifts===undefined) shifts=row.shift-route[start].shift
  }
  assert.ok(shifts>0)
  return shifts
}

const recommended=[],navigationFirst=[]
for(const crew of [1,2,4]){
  const runs=[0,1,2,3].map(scenario=>{
    const route=rows.filter(r=>r.crew===crew && r.scenario===scenario)
    let bonus=0, water=false
    for(const [i,row] of route.entries()){
      assert.equal(row.shift,i+1)
      assert.equal(income(row,bonus,water),row.science,'Recorded income changed at '+[crew,scenario,row.shift])
      if(row.order==='Bonus') bonus++
      if(row.order==='Water') water=true
    }
    const start=route.findIndex(row=>row.order==='Bonus')
    assert.ok(route.slice(0,start).some(row=>row.order==='Lance') && start>0)
    return {
      original:route.find(row=>row.order==='Water').shift,
      ...replay(route,start,['site2','water','site3','transfer','site4']),
      rush:replay(route,start,['site2','site3','transfer','site4']),
      payback:payback(route,start)
    }
  })
  function range(key,list=runs){
    const values=list.map(r=>r[key]), lo=Math.min(...values), hi=Math.max(...values)
    return lo===hi ? lo : lo+'–'+hi
  }
  const sites=list=>({'Игроки':crew,'2-я':range('site2',list),'3-я':range('site3',list),
    'Перелёт':range('transfer',list),'4-я':range('site4',list)})
  recommended.push({...sites(runs),'Водоплюй':range('water'),
    'Без задержки':runs.filter(r=>r.water===r.original).length+'/4','Окупаемость +5':range('payback')})
  navigationFirst.push(sites(runs.map(r=>r.rush)))
}
console.log('Проверены начисления за '+rows.length+' смен. Номера смен означают возврат в ангар.')
console.log('Водоплюй после второй точки. Окупаемость за 25 науки рассчитана отдельно в сменах после покупки.')
console.table(recommended)
console.log('Все точки до Водоплюя. Учтён только лёд.')
console.table(navigationFirst)
