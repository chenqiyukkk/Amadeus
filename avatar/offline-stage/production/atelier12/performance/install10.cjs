'use strict';
const path=require("path"),fs=require("fs");
const map={clearance:"fitClearance",torso:"fitTorso",lower:"fitLower",arms:"fitArms",blouse:"fitBlouse",tailor:"fitTailor",laboratory:"fitLaboratory",join:"fitJoin",display:"displayForm"};
exports.stage=(opts={})=>{
  let list=(opts.parts||process.argv.slice(2).find(s=>s.startsWith('--parts='))?.slice(8)||'all').split(',');
  const all=list[0]==='all';
  if(all)list=Object.keys(map).filter(key=>fs.existsSync(path.join(__dirname,key+'10.js')));
  else if(list[0]==='none')list=[];
  if(list.some(k=>!map[k]))throw Error('Unknown part '+list);
  const parts=Object.keys(map).filter(k=>list.includes(k));
  console.log('Atelier 12',parts.join(' + '));
  return "import {skirt12} from './skirt12.js';import {armscye12} from './armscye12.js';import {grade11} from './proportions11.js';import {shoulders11} from './scapula11.js';\n"+
    parts.map(k=>"import {"+map[k]+"} from './"+k+"10.js';").join('\n')+
    'function install10(model,wear){const steps=[shoulders11,'+parts.map(k=>map[k]).join(',')+',grade11,armscye12,skirt12].map(f=>f(model,wear==="form"?"classic":wear,wear)).filter(s=>typeof s==="function");model.root.updateMatrixWorld(true);return function(t){for(const s of steps)s(t);if(steps.length)model.root.updateMatrixWorld(true);}};\n';
};

