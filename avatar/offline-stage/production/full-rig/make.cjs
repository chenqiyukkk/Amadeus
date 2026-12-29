
'use strict';
// Portable, local-only build. Uses the supplied Amadeus project and Blender 4.5.
// All writes, including Blender and Chrome scratch space, are inside full-rig.
const fs=require('node:fs'),path=require('node:path'),{spawnSync}=require('node:child_process');
const root=__dirname,cache=path.join(root,'.build'),tmp=path.join(cache,'.tmp');
const join=k=>path.join(root,k),temp=k=>path.join(cache,k);
const usage=[
  'node make.cjs                  build if no rig exists',
  'node make.cjs --rebuild        create a new verified rig and keep the previous copy',
  'node make.cjs --refresh-head   sync just the head, expressions, profiles and Action previews',
  'node make.cjs --check          re-sample sources and verify the saved .blend',
  'node make.cjs --proof          render 16 stills from the saved .blend',
  'Optional --blender=PATH --stage=PATH --head=PATH --project=PATH --modules=PATH --browser=chrome',
  'Build and sync include the proof run. --skip-proof omits only this last step.'
].join('\n');
function run(){
  const args=process.argv.slice(2),options=new Set();
  if(args.includes('--help')||args.includes('-h'))return console.log(usage);
  const keys={blender:'BLENDER_BIN',stage:'RIG_STAGE',head:'ATELIER_HEAD',project:'AMADEUS_ROOT',modules:'BODY_MODULES',browser:'RIG_BROWSER'};
  for(const s of args){
    const m=s.match(/^--([a-z]+)=(.+)$/);
    if(m&&Object.hasOwn(keys,m[1]))process.env[keys[m[1]]]=m[2];
    else if(['--refresh-head','--rebuild','--check','--proof','--skip-proof'].includes(s))options.add(s);
    else throw Error('Unknown option '+s+'\n'+usage);
  }
  const modes=[...options].filter(k=>k!=='--skip-proof');
  if(modes.length>1)throw Error(usage);
  const mode=modes[0]||'new',refresh=mode==='--refresh-head';
  const target=join('Atelier-Full-Rig.blend');
  if(mode==='new'&&fs.existsSync(target))throw Error('The .blend already exists. Choose --check, --rebuild or --refresh-head.');
  if(mode!=='new'&&mode!=='--rebuild'&&!fs.existsSync(target))throw Error('Atelier-Full-Rig.blend is missing. Build it first.');
  fs.mkdirSync(tmp,{recursive:true});
  const env={...process.env,TEMP:tmp,TMP:tmp,TMPDIR:tmp,BLENDER_USER_RESOURCES:tmp,BLENDER_USER_CONFIG:tmp,BLENDER_USER_CACHE:tmp,
    PYTHONDONTWRITEBYTECODE:'1',UV_THREADPOOL_SIZE:'1',GOMAXPROCS:'1',OMP_NUM_THREADS:'1',RAYON_NUM_THREADS:'1',
    OPENBLAS_NUM_THREADS:'1',MKL_NUM_THREADS:'1',RIG_CANDIDATE:mode==='--check'||mode==='--proof'?'0':'1',
    RIG_CHECK_ONLY:mode==='--check'?'1':'0'};
  const blender=env.BLENDER_BIN||'blender';
  function call(exe,args){
    const proc=spawnSync(exe,args,{cwd:root,env,windowsHide:true,shell:false,encoding:'utf8',maxBuffer:16*1024*1024});
    const output=(proc.stdout||'')+'\n'+(proc.stderr||'');
    if(proc.error)throw Error('Cannot start '+exe+'. '+proc.error.message);
    if(proc.status!==0)throw Error(path.basename(exe)+' stopped with code '+proc.status+'\n'+output.slice(-5000));
    for(const line of output.split(/\r?\n/))if(/^(CHECK |RIG |PROOF |Source |Sampled |Preview |Packed )/.test(line))console.log(line);
  }
  const node=(file,...extra)=>call(process.execPath,['--v8-pool-size=1','--single-threaded','--expose-gc',join(file),...extra]);
  const blend=(file,...extra)=>call(blender,['--background','--factory-startup','--disable-autoexec','-t','2','--python-exit-code','1','--python',join(file),'--',...extra]);
  if(mode==='--proof'){blend('proof.py');return}
  const {signature,json,digest,check}=require('./shared.cjs');
  const before=signature();
  if(refresh){
    check(fs.existsSync(join('Rig-check.json')),'Missing the previous Rig-check.json. Run a full rebuild.');
    const last=json(join('Rig-check.json'));
    check(last.archive===digest(target),'The saved file was edited. Preserve your changes in another file before rebuilding.');
  }
  node('extract.cjs');
  if(refresh){
    const saved=json(join('Rig-check.json')),sample=json(temp('rig.json'));
    check(saved.bodySignature===sample.inputs.bodyHash,'Body, wardrobe or sampled actions changed. Use --rebuild.');
  }
  if(mode==='--check'){blend('check.py');return}
  node('pigment.cjs',...(refresh?['--head-only']:[]));
  blend('assemble.py',...(refresh?['--refresh-head']:[]));
  blend('check.py');
  const next=json(temp('Rig-check.json'));
  check(next.archive===digest(temp('candidate.blend')),'Candidate integrity check failed.');
  check(next.source===before.hash&&signature().hash===before.hash,'Sources changed during the build. Existing rig untouched.');
  if(refresh){
    const previous=json(join('Rig-check.json'));
    check(previous.integrity.animation===next.integrity.animation&&previous.integrity.bodyAndMaps===next.integrity.bodyAndMaps,
          'Head sync changed existing animation, body or clothing data. Existing rig untouched.');
  }
  require('./index.cjs').createIndex();
  const install=[['candidate.blend','Atelier-Full-Rig.blend'],['Rig-check.json','Rig-check.json'],['Actions.html','Actions.html']];
  if(!refresh)install.push(['Timeline.csv','Timeline.csv']);
  if(fs.existsSync(target)){
    const backup=temp('previous');
    fs.mkdirSync(backup,{recursive:true});
    for(const name of ['Atelier-Full-Rig.blend','Timeline.csv','Rig-check.json','Actions.html']){
      if(fs.existsSync(join(name)))fs.copyFileSync(join(name),path.join(backup,name));
    }
    console.log('Previous files kept under .build/previous.');
  }
  for(const [source,dest] of install)fs.renameSync(temp(source),join(dest));
  env.RIG_CANDIDATE='0';
  console.log('Verified',next.actions,'actions,',next.joints,'joints,',next.headSurfaces,'head meshes,',next.actionPreviews,'native previews.');
  if(!options.has('--skip-proof'))blend('proof.py');
}
try{run()}catch(e){console.error(e.message);process.exitCode=1}
