/* Deterministic playback from two-dimensional sprite sheets.
 * Only support-foot boundary frames may start or finish a trip. */
'use strict';
(function (root) {
  class BodyClock {
    constructor(data, extra = {}, atCatch = ()=>{}) {
      this.data = data;
      this.clips = {...data.clips, ...extra};
      this.atCatch = atCatch;
      this.direction = 0;
      this.x = 0;
      this.frame = 0;
      this.name = 'idle';
      this.pending = [];
      this.fraction = 0;
      this.frozen = false;
      this.stopped = false;
      this.reversed = false;
      this.frames = 0;
    }
    get stride() {return this.clips.walkRight.stridePx;}
    get side() {return this.direction < 0 ? 'Left' : 'Right';}
    get current() {return this.clips[this.name];}
    command(cues) {
      if(!Array.isArray(cues) || !cues.every(c=>[-1,0,1,'catch'].includes(c) ||
           Object.hasOwn(this.clips,c) && !/^(walk|turn|idle)/.test(c))) return false;
      this.pending=cues.slice(0,32);
      if (this.frozen) this.release();
      // An authored idle loop also has a phase, so let it finish at frame zero.
      if(this.name==='idle' && this.frame===0) this.next();
      return true;
    }
    release(){this.frozen=false;this.catching=false;}
    next() {
      this.name='idle'; this.frame=0; this.reversed=false;
      while (this.pending.length) {
        const a=this.pending.shift();
        if (typeof a==='number') {
          this.goal=a*this.stride;
          if(Math.abs(this.goal-this.x)<.0001)continue;
          this.direction=Math.sign(this.goal-this.x);
          this.name='turn'+this.side;
        } else {
          this.catching=a==='catch';
          this.name=this.catching?'reach':a;
        }
        break;
      }
    }
    tick(){
      if(this.frozen||this.stopped)return;
      ++this.frames;
      if(this.reversed){
        if(--this.frame<=0)this.next();
      }else if(this.name.startsWith('turn')){
        if(++this.frame>=this.current.count-1) {
          this.name='walk'+this.side; this.frame=0; this.from=this.x;
        }
      }else if(this.name.startsWith('walk')){
        const n=this.current.count;
        this.frame++;
        this.x=this.from+this.direction*this.current.stridePx*this.frame/n;
        if(this.frame>=n) {
          this.frame=0;
          this.from=this.x;
          if(Math.abs(this.goal-this.x)<.001 || this.direction*(this.goal-this.x)<0) {
            this.name='turn'+this.side;
            this.frame=this.current.count-1;
            this.reversed=true;
          }
        }
      }else if(this.catching && this.frame===18) {
        this.frame=19;this.frozen=true;this.atCatch();
      }else if(++this.frame>=this.current.count-(this.name==='idle'?0:1)) {
        this.next();
      }
    }
    advance(dt,has) {
      if(this.frozen||this.stopped)return;
      this.fraction+=Math.min(85,Math.max(0,dt))*this.data.fps/1000;
      while(this.fraction>=1) {
        if(!has(this.name)){this.fraction=0;return;}
        this.fraction-=1;this.tick();
      }
    }
  }
  root.AmaBodyClock=BodyClock;
})(typeof window==='object'?window:module.exports);
