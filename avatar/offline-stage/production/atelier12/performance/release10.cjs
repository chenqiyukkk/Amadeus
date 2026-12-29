'use strict'
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict')
const {spawnSync}=require('node:child_process')
const base=path.resolve(__dirname,'../..')
const resolve=(...n)=>path.join(base,...n)
const json=(...n)=>JSON.parse(fs.readFileSync(resolve(...n),'utf8'))
const proof=k=>json('audit',k+'.json')
const sha=f=>crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex')
const probe=path.join(path.dirname(process.env.FFMPEG||'ffmpeg'),'ffprobe')
const records={}
let total=0
const rig=json('Frames/Turn/camera.json').idHash
const motion=json('production/performance/schedule10.json')[1].poses
assert.equal(motion.length,450)
const page=proof('viewer')
assert.deepEqual(page.fail,[])
const viewers=new Set(page.observed.map(it=>it[0]))
function reel(name,n,w,h,dir=null){
 const f=resolve(name+'.mp4')
 const command=spawnSync(probe,['-v','error','-count_frames','-show_entries','stream=width,height,duration,avg_frame_rate,nb_read_frames,codec_name,codec_type,pix_fmt,color_space:format=duration,start_time,nb_streams','-of','json',f],{encoding:'utf8',windowsHide:true})
 if(command.status!==0)throw Error(command.stderr||String(command.error))
 const {streams,format}=JSON.parse(command.stdout)
 assert.equal(+format.duration,n/30,name+' container')
 assert.equal(+format.start_time,0,name+' start')
 assert.equal(+format.nb_streams,1,name+' silent')
 assert.equal(streams.length,1)
 const s=streams[0]
 assert.deepEqual([s.codec_type,s.codec_name,s.pix_fmt,s.color_space,s.width,s.height,+s.nb_read_frames,s.avg_frame_rate,+s.duration],['video','h264','yuv420p','bt709',w,h,n,'30/1',n/30],name)
 assert.ok(viewers.has(name+'.mp4'),name+' not loaded by viewer')
 const tag=dir?dir.replace('Outfits/','').replace('/','-'):name
 const meta=proof('decode-'+tag)
 assert.equal(+meta.nb_read_frames,n)
 const entry={...s,container:format,sha256:sha(f)}
 if(dir){
    const p=resolve('Frames',dir)
    const source=json('Frames',dir,'camera.json')
    assert.equal(source.idHash,rig,dir)
    const options=json('Frames',dir,'meta0.json')
    assert.equal(Object.keys(options).length,n)
    assert.equal(fs.readdirSync(p).filter(k=>k.endsWith('.png')).length,n)
    for(let i=0;i<n;i++){
       const q=options[i].options
       assert.equal(q.width,w);assert.equal(q.height,h)
       if(n===360)assert.equal(q.orbit,i)
       const file=path.join(p,String(i).padStart(3,'0')+'.png')
       const fd=fs.openSync(file,'r'),head=Buffer.alloc(26)
       try{assert.equal(fs.readSync(fd,head),26)}finally{fs.closeSync(fd)}
       assert.equal(head.readUInt32BE(0),0x89504e47)
       assert.equal(head[25],6)
       assert.equal(head.readUInt32BE(16),w)
       assert.equal(head.readUInt32BE(20),h)
    }
    total+=n
    const samples=proof('playback-'+tag)
    assert.equal(samples.frames,n)
    assert(samples.maxLumaMAE<5&&samples.maxInteriorMAE<7)
    if(dir.startsWith('Outfits/')){
       const evals=proof(tag+'-check')
       assert.equal(evals.frames,n)
       assert.equal(evals.rig,rig)
       assert.equal(evals.floorRange[0],evals.floorRange[1])
       if(n===450)assert.equal(evals.headMismatches,0)
    }
    entry.source='Frames/'+dir
    entry.frameTest=samples
 }
 records[name]=entry
 console.log(name,n,'frames verified')
}
reel('Turntable-360',360,1440,2160,'Turn')
reel('Full-15s',450,1080,1800,'Full')
reel('Amadeus-15s',450,1920,1440,'Scene')
for(const [folder,slug] of [['Fitting','Base'],['Shirt','Shirt'],['Laboratory','Labcoat'],['Winter','Winter']]){
   reel(slug+'-360',360,1080,1800,'Outfits/'+folder)
   if(slug!=='Base')reel(slug+'-15s',450,1080,1800,'Outfits/'+folder+'/Motion')
}
reel('Wardrobe-360',360,2160,1200)
reel('Wardrobe-15s',450,2240,1120)
reel('Compare-10-11',450,1728,1440)
assert.equal(total,4050)
assert.equal(viewers.size,13)
assert.equal(json('Frames/Closure/camera.json').idHash,rig)
for(const [i,n] of [0,0,0,90,180,270].entries()){
   assert.equal(sha(resolve('Frames/Closure/00'+i+'.png')),sha(resolve('Frames/Turn/'+String(n).padStart(3,'0')+'.png')))
}
const ref=proof('FrameReview'),assembly=proof('BlenderFit'),keys=proof('BlenderMotion')
// Record exact equality on the original hardware and label cross-device results separately.
const face=ref.headComparison
assert(face.matchingControls&&face.matchingHeadChannels&&face.matchedFrames===450)
 assert(face.maxLocalLandmarkErrorPx<1e-6&&face.maxYawErrorDeg<1e-6)
 assert(ref.Full.comparableFrames>0&&ref.Full.headCropPixels>0)
if(face.source===face.candidate){
   assert.equal(ref.Full.headMismatchingFrames,0)
   assert.equal(ref.Full.differentPixels,0)
}else{
   console.log('Different adapters: reference and candidate head crop',face)
   assert(face.maxFrameMeanAbsRGBA<=0.25&&face.maxFrameFractionOver8<=0.005)
}
assert(ref.identicalTimingAndHeadAnimation)
for(const [file,hash] of Object.entries(ref.identicalControls))assert.equal(sha(path.resolve(__dirname,file)),hash,file)
assert.equal(assembly.viewLayers.length,5)
assert.equal(assembly.retainedHeadParts,89)
assert.equal(assembly.inspectedViews,78)
assert.equal(assembly.rigBones,84)
assert(keys.frames===450&&keys.bones===84&&keys.maxBoneErrorMetres<.00005&&keys.maxRotationEntryError<.00005&&keys.maxNeckErrorMetres<.00005)
const topology=proof('BodyTopology')
assert(topology.components===1&&topology.nonmanifoldEdges===0&&topology.degenerateTriangles===0&&topology.boundaryLoops_vertices_centroidXYZmm.length===3)
const models={}
for(const stem of ['Atelier11','Motion11']){
    const inspection=proof('Inspection-'+stem)
    assert.equal(Object.keys(inspection.layers).length,5)
    assert.equal(inspection.packedSwatchesChecked,160)
    assert.equal(inspection.packed09HeadTextures,89)
    assert(inspection.restoreKeys)
    models[stem]={sha256:sha(resolve(stem+'.blend')),viewLayers:assembly.viewLayers,packedArt:249}
}
const leg=proof('Fit/lower10-validation'),arms=proof('Fit/arm-audit'),fabric=proof('Fit/blouse10-summary-final')
for(const map of [leg.source,fabric.source.reportContextOnly,proof("Fit/wrinkle-fit").source])for(const [name,h] of Object.entries(map))assert.equal(sha(path.resolve(__dirname,name)),h,name)
assert.equal(leg.frames,450)
assert(leg.plantedLocks>0&&leg.clearanceMinMm>0&&leg.seamChecks===450&&!leg.seamIntersectingFrames.length&&leg.ground[0].sameEndpoints)
assert(leg.ground.every(x=>!x.clipped.length&&!x.missingVisibleSupport.length&&!x.missingWorldSupport.length))
const waistContact={}
for(const look of ['classic','winter','labcoat','shirt']){
   const result=proof('Fit/hip-'+look)
   assert(result.wear===look&&result.spin&&result.frames===450&&result.fail.length===0&&result.samples>1e6,look)
   waistContact[look]={frames:result.frames,intersecting:result.fail.length}
   const form=json('production/rig/form10-'+look+'.json')
   assert(form.bones.length===84&&form.parts.length>=79)
   for(const [item,hash] of Object.entries(form.source))assert.equal(sha(path.resolve(__dirname,item)),hash,item)
}
const contour=proof('Fit/silhouette')
assert.equal(contour.rows.length,51)
assert(contour.stats.Atelier11.meanBreadth.mean<contour.stats.Atelier10.meanBreadth.mean)
const boots=proof('Fit/boot-full'),waist=proof('Fit/waist11'),cap=proof('Fit/wrinkle-fit')
assert(boots.stats.length===900&&Object.keys(boots.tally).length===0)
assert(waist.frames===450&&waist.violations===0&&waist.checked>300000&&waist.worst.gapMm>0)
assert(cap.valid&&Object.keys(cap.looks).length===4&&cap.negativeRestGaps===0&&cap.maxSeekError<=1e-6&&cap.minRestGapMm>0)
assert(arms.poses===450&&arms.invalid===0&&arms.maxShift===0)
assert(fabric.metrics.length===21&&fabric.metrics.every(m=>m.frames===450&&m.negativeFrames===0))
const recheck=proof('Rerender')
assert(recheck.samples===49&&recheck.errors.length===0)
for(const [dir,tests] of Object.entries(recheck.proof)){
 assert.equal(tests.rig,rig)
 for(const [file,h] of Object.entries(tests.sha256))assert.equal(sha(resolve('Frames',dir,file)),h)
}
const summary={edition:11,rig,records,models,waistContact,
    transparentFrames:total,additionalClosureRenders:6,
    fullyDecodedReels:Object.keys(records).length,independentRerenders:recheck.samples,
    matchedPixelsInRegisteredFrames:ref.Full.headCropPixels-ref.Full.differentPixels,headComparison:face,
    scope:'Offline review only. Animation samples and tested clothing layers do not guarantee collision freedom for other motions.'}
if(!process.argv.includes('--read-only'))fs.writeFileSync(resolve('audit/release.json'),JSON.stringify(summary,null,2))
else assert.deepEqual(proof('release'),summary)
console.log('Verified 13 videos, 4050 original frames, 6 closure frames, 2 Blender projects')
