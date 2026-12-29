'use strict'
// Map a second render onto the baseline. A check with the same renderer is
// byte-strict. An opt-in, different-adapter comparison reports both the
// original mismatches and premultiplied RGBA metrics on the union of the art.
const fs=require('fs'),path=require('path'),crypto=require('crypto'),assert=require('node:assert/strict')
const root=path.resolve(__dirname,'../..')
if(!process.argv[2])throw Error('Expected fresh render path')
const trial=path.resolve(process.argv[2]),src=path.resolve(process.argv[3]||root,'Frames')
const allowOther=process.argv.includes('--compare-adapters')
const plan=JSON.parse(fs.readFileSync(path.join(__dirname,'dress10.json')))
function sha(f){return crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex')}
const read=(p,d,n='camera')=>JSON.parse(fs.readFileSync(path.join(p,d,n+'.json')))
const limits={meanRGB255:0.25,meanAlpha255:0.05,over8Fraction:0.005,over32Fraction:0.0001}
async function compare(a,b){
 const sharp=require('sharp')
 const [x,y]=await Promise.all([a,b].map(f=>sharp(f).ensureAlpha().raw().toBuffer({resolveWithObject:true})))
 for(const field of ['width','height','channels'])assert.equal(x.info[field],y.info[field])
 const p=x.data,q=y.data
 let area=0,sum=0,alpha=0,over8=0,over32=0,peak=0,maxAlpha=0
 for(let i=0;i<p.length;i+=4){
    const l=p[i+3],r=q[i+3]
    if(!l&&!r)continue
    area++
    let mx=Math.abs(l-r)
    alpha+=mx
    if(mx>maxAlpha)maxAlpha=mx
    for(let c=0;c<3;c++){
        const delta=Math.abs(p[i+c]*l-q[i+c]*r)/255
        sum+=delta
        if(delta>mx)mx=delta
    }
    if(mx>8)over8++
    if(mx>32)over32++
    if(mx>peak)peak=mx
 }
 assert(area>0)
 const m={area,meanRGB255:sum/(3*area),meanAlpha255:alpha/area,over8Fraction:over8/area,over32Fraction:over32/area,peak,maxAlpha}
 m.withinLimits=Object.keys(limits).every(k=>m[k]<=limits[k])
 return m
}
async function run(){
 const errors=[],differentHashes=[],proof={}
 let samples=0
 for(const {dir,pick} of plan){
    const a=read(src,dir),b=read(trial,dir)
    assert.equal(a.idHash,b.idHash,dir+' source has changed')
    assert.equal(a.cam,b.cam)
    assert.equal(a.wear,b.wear)
    const main=read(src,dir,'meta0'),repeat=read(trial,dir,'meta0')
    const adapterChange=a.info[2]!==b.info[2]
    const item=proof[dir]={rig:a.idHash,sourceGPU:a.info[2],testGPU:b.info[2],adapterChange,sha256:{},testSHA256:{},crossAdapter:{}}
    for(const i of pick){
       const file=String(i).padStart(3,'0')+'.png'
       assert.deepEqual(main[i],repeat[i],dir+' pose or camera changed, index '+i)
       const orig=path.join(src,dir,file),trialFile=path.join(trial,dir,file)
       const raw=sha(orig),redo=sha(trialFile)
       samples++
       item.sha256[file]=raw;item.testSHA256[file]=redo
       if(raw===redo)continue
       differentHashes.push([dir,file])
       if(!adapterChange||!allowOther){errors.push([dir,file,'hash']);continue}
       const metric=await compare(orig,trialFile)
       item.crossAdapter[file]=metric
       if(!metric.withinLimits)errors.push([dir,file,'pixel error'])
    }
 }
 const report={samples,byteIdentical:samples-differentHashes.length,errors,differentHashes,proof,limits,
   metric:'Mean absolute premultiplied colour and alpha errors, in 8-bit levels, across the union of nonzero-alpha pixels. Pose metadata must match exactly.'}
 console.log('Independent rerender',samples,'exact PNGs',report.byteIdentical,'other-adapter differences',differentHashes.length,'failed',errors.length)
 if(process.argv[4]&&!process.argv[4].startsWith('--'))fs.writeFileSync(path.resolve(process.argv[4]),JSON.stringify(report,null,2))
 assert.ok(samples===49&&errors.length===0,JSON.stringify(errors.slice(0,4)))
}
run().catch(e=>{console.error(e);process.exitCode=1})
