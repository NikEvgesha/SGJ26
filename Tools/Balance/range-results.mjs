// Run after RangeReview.Run, e.g. node Tools/Balance/range-results.mjs Builds/RangeLab/Range
// Only the first N spawn slots are used for an N-player party. Times in seconds.
import assert from 'node:assert/strict'
import {readFileSync, writeFileSync} from 'node:fs'
import {join} from 'node:path'

const folder=process.argv[2]
if(!folder || folder.startsWith('--')) throw Error('Pass the directory containing legs90.csv and the remaining Unity data')
const research=new URL('../../DocsForCodex/Research/',import.meta.url)
const read=file=>readFileSync(file,'utf8').replaceAll('\r\n','\n')
function parse(file) {
  const [header,...lines]=read(file).trim().split('\n')
  const fields=header.split(',')
  return lines.map(line=>{
    const values=line.split(',')
    assert.equal(values.length,fields.length)
    return Object.fromEntries(fields.map((k,i)=>{
      const value=['mode','route'].includes(k) ? values[i] : Number(values[i])
      assert.ok(values[i] && (typeof value==='string'||Number.isFinite(value)))
      return [k,value]
    }))
  })
}
function save(name,rows) {
  const file=new URL(name+'.csv',research)
  const csv=[Object.keys(rows[0]),...rows.map(Object.values)].map(row=>row.join(',')).join('\n')+'\n'
  if(process.argv.includes('--check')) assert.equal(read(file),csv)
  else writeFileSync(file,csv)
  console.log(name,rows.length)
}
const round=x=>+x.toFixed(3)
const max=(rows,fn)=>Math.max(...rows.map(fn))
const routes=[],search=[],work=[]
const model=parse(new URL('SiteCoverage.csv',research))
for(const radius of [90,105,120,150]) {
  const load=name=>{
    const rows=parse(join(folder,name+radius+'.csv'))
    assert.ok(rows.length && rows.every(x=>x.radius===radius))
    return rows
  }
  const legs=load('legs'), paths=load('paths'), bearings=load('bearings'), shifts=load('work')
  const anchors=[1687,radius===90?1334:2220,2463,1087]
  const options=radius===120 ? [2463,1480,394] : [2463]
  assert.equal(shifts.length,15)
  assert.equal(paths.length,4*4*2*101)
  for(const crew of [1,2,4]) {
    const trials=shifts.filter(t=>t.crew===crew)
    for(const route of ['near','deep','pit','stay','base']){
      const t=trials.find(x=>x.route===route)
      assert.ok(t && t.startTile===anchors[route==='base'?0:1] && t.plateauTile===anchors[2])
      assert.ok(t.startSpawnOK===crew && t.productivePlayers===crew && t.firstIceM3>0)
      if(['stay','pit','base'].includes(route)) assert.equal(t.transferred,0)
      if(route==='near') assert.ok(t.transferred===1 && t.secondWorkSeconds===4.5)
      if(t.transferred) assert.ok(t.maxPadAtGatherM<=9 && t.gathered===crew && t.plateauSpawnOK===crew)
      assert.ok(Math.abs(t.totalIceM3-t.firstIceM3-t.secondIceM3)<.002)
      work.push(t)
    }
    assert.equal(trials.find(x=>x.route==='near').firstIceM3,trials.find(x=>x.route==='stay').firstIceM3)
    for(const sprint of [0,1]) for(const plateau of options) {
      const sites=[anchors[0],anchors[1],plateau,anchors[3]]
      function leg(site,mode='aim') {
        const rows=legs.filter(t=>t.anchor===sites[site] && t.site===site && t.sprint===sprint && t.mode===mode && t.slot<crew)
        assert.equal(new Set(rows.map(t=>t.slot)).size,crew)
        assert.equal(rows.length,crew)
        if(mode!=='look') assert.ok(rows.every(t=>t.arrive1>=0 && t.back>=0 && t.arrive3<=t.arrive1))
        return rows
      }
      const [base,shore,hill,plain]=[0,1,2,3].map(i=>leg(i))
      assert.ok([...base,...shore].every(t=>t.goal===2154) && hill.every(t=>t.goal===1519))
      const last=rows=>max(rows,t=>t.arrive1)
      // Both visits: orient for 2 s, work 4 s. Each player can return as soon as
      // their own work ends. Allow 1 s to agree, 2 s in transit. No second return.
      const firstRound=round(max(shore,t=>t.arrive1+t.back))
      const total=round(2+firstRound+4+1+2+2+last(hill)+4)
      const look=sprint===0 ? leg(1,'look') : []
      routes.push({radius,crew,sprint,plateau,base2154:last(base),shore2154:last(shore),
        saved:round(last(base)-last(shore)),shoreOutBack:firstRound,plateau1519:last(hill),
        plateauSplit:last(leg(2,'separate')),plain1534:last(plain),twoLowlands:total,
        plateau2461:!sprint && plateau===2463 ? last(leg(2,'land')) : '',
        plain275:!sprint ? last(leg(3,'land')) : '',
        shoreStraight3m:look.length && look.every(t=>t.arrive3>=0) ? max(look,t=>t.arrive3) : '',
        shoreStraight1mCount:look.length ? look.filter(t=>t.arrive1>=0).length : '',
        shoreScan12:!sprint ? shore.filter(t=>t.scan12).length : '',
        shoreScan24:!sprint ? shore.filter(t=>t.scan24).length : ''})
      if(!sprint && plateau===2463) {
        const m=model.find(a=>a.radius_m===radius && a.crew===crew && a.sites===4)
        assert.ok(m && Math.abs(m.lake2154_s-last(shore))<1,'cross-check site and spawn geometry')
      }
    }
    for(const site of [0,1,2,3,'union']) {
      const pathsHere=paths.filter(t=>t.slot<crew && (site==='union' || t.site===site))
      const cells=mode=>new Set(pathsHere.filter(t=>t.mode===mode && t.tile>=0).map(t=>t.tile)).size
      const headings=bearings.filter(t=>t.slot<crew && t.anchor===anchors[t.site] && (site==='union' || t.site===site))
      assert.equal(headings.length,24*crew*(site==='union'?4:1))
      const exits=headings.filter(t=>t.first_exit_s>=0)
      search.push({radius,crew,site,groupTiles:cells('group'),spreadTiles:cells('spread'),
        exitCount10:exits.length,headings:headings.length,
        earliestExit:exits.length?Math.min(...exits.map(t=>t.first_exit_s)):'',
        minActiveSpread:Math.min(...pathsHere.filter(t=>t.mode==='spread' && t.t===20).map(t=>t.active_s))})
    }
  }
}
save('FlightRoutes',routes)
save('FlightSearch',search)
save('FlightWork',work)
