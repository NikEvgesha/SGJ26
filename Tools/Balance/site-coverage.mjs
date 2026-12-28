// node Tools/Balance/site-coverage.mjs [--candidates] [--check] [--convergence]
// Independent estimate on the shipped, uncut ice. No Unity or npm packages.
//
// Area is a fraction of the spherical +/-15 degree belt (equal solid angle).
// Each sample is a possible goal of a different shift. Every crew member must
// use the same launch site for that goal. This is not land cleared in a shift.
// "all" lets the host minimise the last arrival; "any" uses the first arrival.
// "single" fixes one launch for the whole belt, then takes the best such site.
// _20, _30, _40 and _50 are seconds available to MOVE (30–60 s shifts).
// gain_pp compares with the preceding number of sites, starting at zero.
// Centres are a separate count; wet means below the original water level,
// not necessarily exposed. Times and coordinates use the all-crew envelope.
//
// Routes stay within the belt. Movement outside it, jumps, digs, trees,
// collisions, steering time, return trips and in-shift transfers are excluded.
// As a conservative proxy, omit sampled slopes below the support normal
// threshold from routes. They stay in the denominator. Worst = worst walkable.
// A transfer cannot improve direct arrival at a known single goal if the host
// can already select its destination at launch. No allowance for tool reach.
import {readFileSync,writeFileSync} from 'node:fs'
import assert from 'node:assert/strict'

const path=name=>new URL('../../'+name,import.meta.url)
const read=name=>readFileSync(path(name),'utf8')
const code=name=>read('Assets/Scripts/'+name+'.cs')
const scene=read('Assets/Scenes/SampleScene.unity')
const layout=code('Planet/PlanetLayout'), sites=code('Surface/LandingSites')
const map=read('Assets/Resources/PlanetLayout.asset'), research=code('Surface/CrewResearch')
const number=(s,re)=>{
  const n=Number(s.match(re)?.[1])
  assert.ok(Number.isFinite(n),'Check project input: '+re)
  return n
}
const rad=Math.PI/180
const radii=[90,105,120,150], crews=[1,2,4,8]
const candidates=process.argv.includes('--candidates')
// Yaw controls shuttle placement only. The spawn ring still faces tile 1519.
// The candidates are hypotheses for R120, not edits to LandingSites.
const plateaus=[{tile:2463,yaw:-70},{tile:394,yaw:72},{tile:1480,yaw:-80}]
const shift=number(scene,/shiftSeconds: (\d+)/), extra=number(research,/ExtraSeconds\s*=\s*(\d+)/)
const orient=2,work=8,budget=shift-orient-work
const walk=number(code('Surface/SurfaceSession'),/WalkSpeed\s*=\s*([\d.]+)f/)
const speed=Number((walk*number(code('Surface/FpsInput'),/sprint \? ([\d.]+)f\*sprintFactor/)).toFixed(6))
const boost=number(research,/Research\.Sprint\s*=>\s*(\d+)\*n/)/100
const slots=number(code('Surface/PlanetSteamSession'),/PlayerLimit\s*=\s*(\d+)/)
const offset=number(sites,/heading\*\(([\d.]+)f\/radius/)
const minSlope=number(code('Surface/SurfaceIce'),/Dot\(hit.normal,normal\)>([\d.]+)f/)
const latitude=number(layout,/Latitude\s*=\s*([\d.]+)f/), belt=Math.sin(latitude*rad)
const top=number(scene,/iceThickness: ([\d.]+)/)+number(layout,/TileElevation\s*=\s*([\d.]+)f/)
const wetLevel=number(map,/waterRadius: ([\d.]+)/)-number(layout,/DefaultRadius\s*=\s*([\d.]+)f/)-
  number(layout,/TileElevation\s*=\s*([\d.]+)f/)
const rise=number(scene,/meltwaterRise: ([\d.]+)/)
const heights=[...map.matchAll(/^  - ([-+.\deE]+)\s*$/gm)].map(m=>Number(m[1]))
const base=number(map,/landing: (\d+)/)
// Only the surveyed routes. Stop if the progression, sites or CSV units change.
assert.deepEqual([base,latitude,shift,extra,slots,budget],[1687,15,30,10,8,20])
assert.equal(number(scene,/equatorLatitude: (\d+)/),latitude)
assert.match(sites,/small=radius<75,medium=radius<100/)
assert.match(sites,/Add\(small \? 1337 : medium \? 1334 : 2220,[^,]+,\s*2154,/)
assert.match(sites,/Add\(small \? 2464 : 2463,[^,]+,\s*1519,/)
assert.match(sites,/Add\(1087,30,1534,/)
const launches=(r,plateau)=>[[base,null],[r<100?1334:2220,2154],[plateau,1519],[1087,1534]]
const measured=new Map(read('DocsForCodex/Research/PlanetRadius.csv').trim().split(/\r?\n/).slice(1)
  .map(line=>line.split(',').map(Number)).map(row=>[row[0],row[3]]))
const add=(a,b)=>[a[0]+b[0],a[1]+b[1],a[2]+b[2]]
const mul=(a,k)=>[a[0]*k,a[1]*k,a[2]*k]
const sub=(a,b)=>add(a,mul(b,-1))
const dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2]
const cross=([a,b,c],[x,y,z])=>[b*z-c*y,c*x-a*z,a*y-b*x]
const unit=a=>mul(a,1/Math.sqrt(dot(a,a)))
const angle=(a,b)=>Math.acos(Math.min(1,Math.max(-1,dot(a,b))))
const lat=p=>Math.asin(p[1])/rad,lon=p=>Math.atan2(p[0],p[2])/rad
const round=n=>Math.round(n*100)/100

// IcosphereBuilder midpoint order defines the tile IDs. Each common edge has
// two shared corners. Their heights average the three incident tile samples.
const t=(1+Math.sqrt(5))/2
const V=[[-1,t,0],[1,t,0],[-1,-t,0],[1,-t,0],[0,-1,t],[0,1,t],[0,-1,-t],[0,1,-t],
  [t,0,-1],[t,0,1],[-t,0,-1],[-t,0,1]].map(unit)
let faces=[[0,11,5],[0,5,1],[0,1,7],[0,7,10],[0,10,11],[1,5,9],[5,11,4],[11,10,2],[10,7,6],
  [7,1,8],[3,9,4],[3,4,2],[3,2,6],[3,6,8],[3,8,9],[4,9,5],[2,4,11],[6,2,10],[8,6,7],[9,8,1]]
const key=(i,j)=>Math.min(i,j)*65536+Math.max(i,j)
for(let n=0;n<number(layout,/Subdivisions\s*=\s*(\d+)/);n++){
  const cache=new Map()
  function mid(i,j){
    const id=key(i,j)
    if(!cache.has(id)) cache.set(id,V.push(unit(add(V[i],V[j])))-1)
    return cache.get(id)
  }
  faces=faces.flatMap(([a,b,c])=>{
    const m=mid(a,b),n=mid(b,c),o=mid(c,a)
    return [[a,m,o],[b,n,m],[c,o,n],[m,n,o]]
  })
}
assert.equal(V.length,heights.length)
const edges=new Map(),adj=V.map(()=>[])
for(const [a,b,c] of faces){
  const corner={p:unit(add(add(V[a],V[b]),V[c])),h:(heights[a]+heights[b]+heights[c])/3}
  for(const [i,j] of [[a,b],[b,c],[c,a]]){
    if(!edges.has(key(i,j))){
      edges.set(key(i,j),{i,j,corners:[]})
      adj[i].push(j);adj[j].push(i)
    }
    edges.get(key(i,j)).corners.push(corner)
  }
}
const centres=V.flatMap((p,i)=>Math.abs(p[1])<=belt?[i]:[])
const wet=centres.filter(i=>heights[i]<wetLevel)
assert.ok(wet.includes(2154) && wet.includes(1519) && wet.includes(1534))

function surface(r){
  const fans=V.map(()=>[])
  for(const {i,j,corners} of edges.values()){
    assert.equal(corners.length,2)
    for(const id of [i,j]){
      const a=V[id],origin=mul(a,r+top+heights[id])
      let [b,c]=corners
      if(dot(a,cross(b.p,c.p))<0) [b,c]=[c,b]
      const n=unit(cross(sub(mul(b.p,r+top+b.h),origin),sub(mul(c.p,r+top+c.h),origin)))
      fans[id].push({n,d:dot(origin,n),u:cross(a,b.p),v:cross(b.p,c.p),w:cross(c.p,a)})
    }
  }
  let tile=base
  return p=>{
    let last=tile
    do{
      last=tile
      for(const next of adj[last]) if(dot(p,V[next])>dot(p,V[tile])) tile=next
    }while(last!==tile)
    for(const candidate of [tile,...adj[tile]]) for(const f of fans[candidate]){
      if(dot(p,f.u)<-1e-10 || dot(p,f.v)<-1e-10 || dot(p,f.w)<-1e-10) continue
      const grade=dot(p,f.n)
      return {radius:f.d/grade,pass:grade>minSlope}
    }
    throw new Error('No terrain at '+p)
  }
}

// Equal-area rows, longitude wraps. The four primitive directions in each
// octant limit lattice bias. Tangential speed is applied to angular travel at
// mean footprint radius, matching SurfaceSession.Walk rather than 3D chord length.
function network(r,step){
  const height=surface(r)
  const width=360/step,rows=2*latitude/step,N=rows*width
  const vectors=Array.from({length:N},(_,i)=>{
    const y=(2*(Math.floor(i/width)+.5)/rows-1)*belt
    const a=((i%width+.5)*step-180)*rad,b=Math.sqrt(1-y*y)
    return [Math.sin(a)*b,y,Math.cos(a)*b]
  })
  const terrain=vectors.map(height)
  const H=Float64Array.from(terrain,z=>z.radius)
  const pass=Uint8Array.from(terrain,z=>+z.pass)
  const walkable=pass.reduce((a,b)=>a+b,0)
  assert.ok(walkable>.95*N)
  function clear(x,y,dx,dy){
    const n=Math.max(Math.abs(dx),Math.abs(dy))
    for(let i=1;i<n;i++){
      const col=(x+Math.round(dx*i/n)+width)%width,row=y+Math.round(dy*i/n)
      if(!pass[row*width+col]) return false
    }
    return true
  }
  const moves=[]
  const gcd=(x,y)=>y?gcd(y,x%y):x
  for(let x=-3;x<=3;x++) for(let y=-3;y<=3;y++)
    if(gcd(Math.abs(x),Math.abs(y))===1) moves.push([x,y])
  const degree=moves.length,neighbour=new Int32Array(N*degree).fill(-1),cost=new Float64Array(N*degree)
  for(let i=0;i<N;i++){
    if(!pass[i]) continue
    const col=i%width,row=Math.floor(i/width)
    let k=i*degree
    for(const [dx,dy] of moves){
      if(row+dy<0 || row+dy>=rows) continue
      const j=(row+dy)*width+(col+dx+width)%width
      if(!pass[j] || !clear(col,row,dx,dy)) continue
      neighbour[k]=j
      cost[k++]=angle(vectors[i],vectors[j])*(H[i]+H[j])/2
    }
  }
  // Connect exact spawns and tile centres to the grid without rounding a
  // guest's 1.45 m offset or a lake location to the nearest sample.
  function links(p){
    const a=Math.round((lon(p)+180)/step-.5),b=Math.round((p[1]/belt+1)*rows/2-.5)
    const from=height(p),arcs=[]
    if(!from.pass) return arcs
    for(let x=a-3;x<=a+3;x++) for(let y=Math.max(0,b-3);y<=Math.min(rows-1,b+3);y++){
      const j=y*width+(x+width)%width
      if(pass[j] && clear(a,b,x-a,y-b)) arcs.push([j,angle(p,vectors[j])*(from.radius+H[j])/2])
    }
    return arcs
  }
  const goals=centres.map(i=>links(V[i]))
  const heap=new Int32Array(N),position=new Int32Array(N)
  function routes(p){
    const origin=height(p)
    assert.ok(origin.pass && origin.radius>r+top+wetLevel+rise && Math.abs(p[1])<belt,'Review landing anchor')
    const d=new Float64Array(N+centres.length).fill(Infinity)
    let size=0
    position.fill(-1)
    function offer(i,c){
      if(c>=d[i]) return
      d[i]=c
      let child=position[i]<0?size++:position[i]
      while(child){
        const parent=(child-1)>>1
        if(d[heap[parent]]<=c) break
        heap[child]=heap[parent]
        position[heap[child]]=child
        child=parent
      }
      position[i]=child
      heap[child]=i
    }
    for(const [i,m] of links(p)) offer(i,m)
    let visited=0
    while(size){
      const i=heap[0],last=heap[--size]
      let at=0
      while(at*2+1<size){
        let next=at*2+1
        if(next+1<size && d[heap[next+1]]<d[heap[next]]) next++
        if(d[heap[next]]>=d[last]) break
        heap[at]=heap[next]
        position[heap[at]]=at
        at=next
      }
      heap[at]=last;position[last]=at
      visited++
      for(let k=i*degree;k<(i+1)*degree && neighbour[k]>=0;k++) offer(neighbour[k],d[i]+cost[k])
    }
    assert.equal(visited,walkable)
    for(let k=0;k<centres.length;k++){
      const direct=angle(p,V[centres[k]])
      if(direct<step*rad*3 && goals[k].length) d[N+k]=direct*(origin.radius+r+top+heights[centres[k]])/2
      for(const [j,m] of goals[k]) d[N+k]=Math.min(d[N+k],d[j]+m)
    }
    return d
  }
  return {N,vectors,routes,walkable}
}

function spawn(r,[id,target],slot){
  const p=V[id]
  if(slot===0) return p
  const look=target===null?unit(cross([0,1,0],p)):unit(sub(V[target],mul(p,dot(V[target],p))))
  const a=(slot-1)*2*Math.PI/(slots-1)
  return unit(add(p,mul(add(mul(look,Math.cos(a)),mul(cross(p,look),Math.sin(a))),offset/r)))
}

function compare(r,step,plateau=2463){
  const {N,vectors,routes,walkable}=network(r,step),size=N+centres.length
  const dist=()=>new Float64Array(size).fill(Infinity)
  const count=(d,s,n=N,start=0)=>{
    let total=0
    for(let i=start;i<start+n;i++) if(d[i]<=speed*s) total++
    return total
  }
  const pct=(d,s)=>100*count(d,s)/N
  const lake=N+centres.indexOf(2154),wetIndices=wet.map(i=>N+centres.indexOf(i))
  const options=crews.map(()=>({any:dist(),all:dist(),single:-1,prior:0}))
  const result=[]
  for(const [idx,site] of launches(r,plateau).entries()){
    const first=dist(),last=new Float64Array(size)
    for(let slot=0;slot<slots;slot++){
      const d=routes(spawn(r,site,slot))
      for(let i=0;i<size;i++){
        if(d[i]<first[i]) first[i]=d[i]
        if(d[i]>last[i]) last[i]=d[i]
      }
      const crew=slot+1
      if(!crews.includes(crew)) continue
      const state=options[crews.indexOf(crew)]
      const {any,all}=state
      // For a given goal, choose one common site AFTER combining crew slots.
      for(let i=0;i<size;i++){
        any[i]=Math.min(any[i],first[i])
        all[i]=Math.min(all[i],last[i])
        assert.ok(any[i]<=all[i])
      }
      const single=pct(last,budget)
      if(single>state.single) {state.single=single;state.tile=site[0]}
      const accessible=pct(all,budget)
      assert.ok(accessible>=state.prior && accessible>=state.single)
      if(crew===1) assert.equal(pct(any,budget),accessible)
      if(idx===0 && crew===1){
        // Unity's shore probe stops within 1 m. Its measured time includes
        // terrain handling. Permit 1.5 s difference from the full centre trip.
        assert.ok(Math.abs(measured.get(r)-all[lake]/speed)<1.5,'Base/lake disagreement R'+r)
      }
      const ordered=all.slice(0,N).sort(),worst=vectors[all.indexOf(ordered[walkable-1])]
      assert.ok(Number.isFinite(ordered[walkable-1]))
      result.push({
        radius_m:r,crew,sites:idx+1,new_tile:site[0],shift_s:shift,orient_s:orient,work_s:work,sprint_mps:speed,
        any_20_pct:round(pct(any,budget)),all_20_pct:round(accessible),gain_pp:round(accessible-state.prior),
        best_fixed_20_pct:round(state.single),best_fixed_tile:state.tile,
        centres_20:count(all,budget,centres.length,N),centres:centres.length,
        wet_20:wetIndices.filter(i=>all[i]<=speed*budget).length,wet:wet.length,
        all_30_pct:round(pct(all,budget+extra)),all_40_pct:round(pct(all,budget+extra*2)),
        all_50_pct:round(pct(all,budget+extra*3)),all_20_sprint1_pct:round(pct(all,budget*(1+boost))),
        all_30_sprint1_pct:round(pct(all,(budget+extra)*(1+boost))),
        all_30_sprint2_pct:round(pct(all,(budget+extra)*(1+2*boost))),
        lake2154_s:round(all[lake]/speed),p50_s:round(ordered[Math.ceil(N*.5)-1]/speed),
        steep_pct:round(100*(N-walkable)/N),p95_s:round(ordered[Math.ceil(N*.95)-1]/speed),
        worst_s:round(ordered[walkable-1]/speed),
        worst_lat:round(lat(worst)),worst_lon:round(lon(worst))
      })
      if(candidates){
        const row=result.at(-1)
        row.wet_30=wetIndices.filter(i=>all[i]<=speed*(budget+extra)).length
        row.lake1519_s=round(all[N+centres.indexOf(1519)]/speed)
        assert.ok(row.wet_20<=row.wet_30 && row.wet_30<=row.wet)
      }
      state.prior=accessible
    }
  }
  return result
}

function run(step){
  const rows=candidates
    ? plateaus.flatMap(({tile,yaw})=>compare(120,step,tile).map(a=>({...a,plateau:tile,yaw})))
    : radii.flatMap(r=>compare(r,step))
  assert.equal(rows.length,16*(candidates?plateaus:radii).length)
  for(const [i,a] of rows.entries()){
    assert.ok(a.all_20_pct<=a.all_30_pct && a.all_30_pct<=a.all_40_pct && a.all_40_pct<=a.all_50_pct)
    assert.ok(a.all_30_pct<=a.all_30_sprint1_pct && a.all_30_sprint1_pct<=a.all_30_sprint2_pct)
    if(a.sites>1) assert.ok(a.wet_20>=rows[i-crews.length].wet_20 && a.p95_s<=rows[i-crews.length].p95_s)
    if(a.crew>1) assert.ok(rows[i-1].all_20_pct>=a.all_20_pct && rows[i-1].any_20_pct<=a.any_20_pct)
  }
  if(!candidates) return rows
  // Same unlocked prefix, crew and time budget as control #2463. Signed
  // deltas are percentage points for area and tile counts for wet centres.
  const results=[]
  for(const a of rows){
    const ref=rows.find(b=>b.plateau===2463 && b.crew===a.crew && b.sites===a.sites)
    if(a.sites<3){
      assert.equal(a.all_20_pct,ref.all_20_pct)
      assert.equal(a.all_30_pct,ref.all_30_pct)
      continue
    }
    if(a.crew>4) continue
    results.push({
      radius_m:a.radius_m,plateau:a.plateau,yaw_deg:a.yaw,sites:a.sites,crew:a.crew,
      all_20_pct:a.all_20_pct,delta_20_pp:round(a.all_20_pct-ref.all_20_pct),
      wet_20:a.wet_20,delta_wet_20:a.wet_20-ref.wet_20,
      all_30_pct:a.all_30_pct,delta_30_pp:round(a.all_30_pct-ref.all_30_pct),
      wet_30:a.wet_30,delta_wet_30:a.wet_30-ref.wet_30,wet:a.wet,
      lake1519_s:a.lake1519_s,p95_s:a.p95_s,worst_s:a.worst_s,
      worst_lat:a.worst_lat,worst_lon:a.worst_lon
    })
  }
  assert.equal(results.length,18)
  return results
}
const rows=run(.5)
if(process.argv.includes('--convergence')){
  const coarse=run(1)
  const metrics=candidates?['all_20_pct','all_30_pct']:['all_20_pct','all_30_pct','all_40_pct','all_50_pct']
  const delta=Math.max(...rows.flatMap((a,i)=>metrics
    .map(k=>Math.abs(a[k]-coarse[i][k]))))
  console.log('Maximum area change from 1° to 0.5° (percentage points):',round(delta))
  assert.ok(delta<1)
}
const csv=[Object.keys(rows[0]),...rows.map(Object.values)].map(row=>row.join(',')).join('\n')+'\n'
const output='DocsForCodex/Research/'+(candidates?'PlateauCoverage.csv':'SiteCoverage.csv')
if(process.argv.includes('--check')) assert.equal(read(output).replaceAll('\r\n','\n'),csv)
else writeFileSync(path(output),csv)
if(candidates) console.table(rows.map(a=>({plateau:a.plateau,sites:a.sites,crew:a.crew,move20:a.all_20_pct,
  wet20:a.wet_20,move30:a.all_30_pct,wet30:a.wet_30,lake1519:a.lake1519_s,p95:a.p95_s,worst:a.worst_s})))
else console.table(rows.filter(a=>a.crew===1).map(a=>({radius:a.radius_m,sites:a.sites,move20:a.all_20_pct,
  move30:a.all_30_pct,move40:a.all_40_pct,move50:a.all_50_pct,wet:a.wet_20,p95:a.p95_s,worst:a.worst_s})))
