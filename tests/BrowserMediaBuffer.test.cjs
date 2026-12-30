const assert=require('node:assert/strict'), vm=require('node:vm'), fs=require('node:fs');
const player=fs.readFileSync('Assets/BrowserExtensions/Chromium/player.js','utf8');
const bg=fs.readFileSync('Assets/BrowserExtensions/Chromium/background.js','utf8');
const p=player.slice(player.indexOf('// Report playback transitions'));
const b=bg.slice(bg.indexOf('const bufferTabs ='));
class Media {
  currentTime=15; duration=180; readyState=4; isConnected=true;
  muted=false; paused=false; ended=false; seeking=false;
}
const listeners=new Map(), globalEvents=new Map(), timers=new Map(), seen=[];
let id=0, asserts=0;
function check(name,run){run();++asserts;console.log('OK '+name)}
const playerVM={HTMLMediaElement:Media,chrome:{runtime:{sendMessage:x=>seen.push(x.islandBuffer)}},
  navigator:{mediaSession:{metadata:{title:'Track',artist:'Artist'}}},
  document:{title:'Track - YouTube',addEventListener:(k,v)=>listeners.set(k,v)},
  addEventListener:(k,v)=>globalEvents.set(k,v),
  setTimeout:f=>{timers.set(++id,f);return id},clearTimeout:k=>timers.delete(k)};
vm.runInNewContext(p,playerVM);
vm.runInNewContext(p,playerVM);
const media=new Media(), other=new Media();
function emit(type,target=media){listeners.get(type)({type,target});}
function state(){return seen.at(-1)?.state}
function expire(){const f=timers.values().next().value;assert.ok(f);f();}
check('playing establishes a token, no timeupdate stream',()=>{emit('playing');assert.equal(state(),'playing');assert.ok(seen[0].token); for(let i=0;i<20;i++){media.currentTime+=.02;emit('timeupdate')}assert.equal(seen.length,1);assert.equal(timers.size,0)});
check('stalled with data available does not freeze',()=>{emit('stalled');assert.equal(seen.length,1)});
check('waits on the same player and retries without advancing',()=>{media.readyState=1;emit('waiting');assert.equal(state(),'waiting');assert.equal(seen[1].token,seen[0].token);expire();assert.equal(state(),'waiting');assert.equal(seen[2].position,seen[1].position);assert.equal(timers.size,1)});
check('ignores waiting, playback, and pause from a different element',()=>{const n=seen.length; other.readyState=1;emit('waiting',other);emit('playing',other);emit('pause',other);assert.equal(seen.length,n)});
check('timeupdate resumes once the same element actually advances',()=>{media.readyState=4;emit('timeupdate');assert.equal(state(),'waiting');media.currentTime+=.1;emit('timeupdate');assert.equal(state(),'playing');assert.equal(timers.size,0)});
check('backwards seek reports held and then anchored playback',()=>{media.seeking=true;media.currentTime=2;emit('seeking');assert.equal(state(),'waiting');media.seeking=false;emit('seeked');assert.equal(state(),'playing');assert.equal(seen.at(-1).position,2)});
check('explicit pause clears retry, then paused seek holds position',()=>{media.readyState=1;emit('waiting');media.paused=true;emit('pause');assert.equal(state(),'paused');assert.equal(timers.size,0);media.currentTime=3;emit('seeked');assert.equal(seen.at(-1).position,3)});
check('page navigation releases once and later playback gets a new identity',()=>{const token=seen.at(-1).token;globalEvents.get('pagehide')();assert.equal(state(),'release');assert.equal(seen.at(-1).token,token);media.paused=false;emit('playing');assert.notEqual(seen.at(-1).token,token)});
check('muting active element releases rather than binding unrelated audio',()=>{media.muted=true;emit('volumechange');assert.equal(state(),'release');const n=seen.length;emit('waiting');assert.equal(seen.length,n)});
check('detach during waiting clears state and retries',()=>{media.muted=false;media.readyState=1;emit('waiting');media.isConnected=false;expire();assert.equal(state(),'release');assert.equal(timers.size,0)});
check('signal times monotonic',()=>{assert.ok(seen.every((x,i)=>i===0||x.observedAt>seen[i-1].observedAt));});
function noBridge(){const socket={readyState:3,send:()=>{throw new Error('must not send')}};
return backgroundVM('chrome-extension:',socket);}
function backgroundVM(protocol,socket){
  let onMessage,onRemove;
  const api={runtime:{getURL:()=>protocol,onMessage:{addListener:f=>onMessage=f}},
    tabs:{onRemoved:{addListener:f=>onRemove=f}}};
  vm.runInNewContext(b,{api,WebSocket:{OPEN:1},musicReady:true,musicSocket:socket});
  return {onMessage,onRemove};
}
for(const [protocol,engine] of [['chrome-extension:','chromium'],['moz-extension:','gecko']]){
  check(engine+' forwards only non-private and frees exact frame on closed tab',()=>{
    const sent=[];const {onMessage,onRemove}=backgroundVM(protocol,{readyState:1,send:v=>sent.push(JSON.parse(v).bufferState)});
    const message={islandBuffer:{state:'waiting',token:'A'}};
    onMessage(message,{tab:{id:3,incognito:true},frameId:2});
    assert.equal(sent.length,0);
    onMessage(message,{tab:{id:4,incognito:false},frameId:2});
    onRemove(3);
    assert.deepEqual(sent.map(x=>[x.state,x.tab,x.frame,x.token,x.engine]),[['waiting',4,2,'A',engine]]);
    onRemove(4);
    onRemove(4);
    assert.deepEqual(sent.map(x=>[x.state,x.tab,x.frame,x.token,x.engine]),[['waiting',4,2,'A',engine],['release',4,2,'A',engine]]);
  });
}
check('offline bridge does not queue or leave close state',()=>{const {onMessage,onRemove}=noBridge();onMessage({islandBuffer:{state:'waiting',token:'A'}},{tab:{id:9}});onRemove(9)});
console.log(asserts+' checks passed');
