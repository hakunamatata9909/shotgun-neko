// Original score for Shotgun Neko. Run with Node.js from any directory.
// The output uses only oscillators and seeded noise. No sample packs or other music.
// By default this renders audition WAVs under Builds. Pass --import for Unity.
"use strict";

const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const root = path.resolve(__dirname, "../../..");
const importing = process.argv.includes("--import");
const folder = path.join(root, importing ? "Assets/NightRun/Score" : "Builds/DaybreakLab/Audio");
fs.mkdirSync(folder, { recursive:true });

const sr = 32000, tau = Math.PI * 2, sin = Math.sin, exp = Math.exp, pow = Math.pow;
const hz = n => 440 * pow(2, (n - 69) / 12);
const noise = () => ((seed = (1664525 * seed + 1013904223) >>> 0) / 2147483648) - 1;
const mod = (x,y) => (x%y+y)%y;
let out, samples, beat, step, swing, seed, cyclic;

function start(bpm,bars,loop=true,shuffle=0) {
  samples = Math.round(240 / bpm * bars * sr);
  out = [new Float32Array(samples),new Float32Array(samples)];
  beat = samples / (bars * 4 * sr);
  step = beat / 4;
  swing = shuffle;
  cyclic = loop;
  seed = 110235 + bpm;
}
function pos(unit) {
  return Math.round((unit + ((Math.floor(unit)&1) ? swing : 0)) * step * sr);
}
function render(unit, duration, gain, pan, voice) {
  const n = Math.ceil(duration * sr), origin = pos(unit);
  const l = Math.sqrt((1-pan)*.5)*gain, r = Math.sqrt((1+pan)*.5)*gain;
  for(let i=0; i<n; i++) {
    let p = origin+i;
    if (p>=samples || p<0) { if(!cyclic)continue; p = mod(p,samples); }
    const value = voice(i/sr,i);
    out[0][p]+=value*l;
    out[1][p]+=value*r;
  }
}

// The short phase envelopes give the two pitched mallets a different attack.
function play(patch, u, note, len, volume=1, pan=0, slide=0) {
  const omega = hz(note)*tau, hold = len*step, slideSize = slide ? (pow(2,slide/12)-1)*.027 : 0;
  let attack=.003, decay=2, tail=.08, ring=.4, fn;
  switch(patch){
    case "pluck":
      decay=4.9;tail=.07;ring=.28;
      fn=(p,t)=>sin(p+1.04*exp(-t*22)*sin(p*2.001))+.25*sin(p*2.007)+.13*sin(3*p);
      break;
    case "bass":
      attack=.002;decay=1.8;tail=.049;ring=.43;
      fn=(p,t)=>Math.tanh(1.32*sin(p+exp(-t*39)*.4*sin(p*2))+.35*sin(2*p)+.17*sin(3*p)+.12*exp(-t*32)*sin(6*p));
      break;
    case "motor":
      attack=.003;decay=1.75;tail=.046;ring=.41;
      fn=(p,t)=>Math.tanh(1.5*sin(p)+.52*sin(2*p)+.43*sin(3*p+.15)+.28*sin(4.01*p)
        +.28*exp(-5*t)*sin(5*p)+.16*exp(-13*t)*sin(8.1*p)+.12*sin(7*p));
      break;
    case "bell":
      attack=.003;decay=3.8;tail=.35;ring=.27;
      fn=(p,t)=>sin(p+.47*exp(-t*9)*sin(2.501*p))+.29*sin(p*2.01)+.22*exp(-t*8)*sin(3.993*p);
      break;
    case "flute":
      attack=.013;decay=.85;tail=.10;ring=.245;
      fn=(p,t)=>{ const a=p+.114*sin(t*32)*Math.min(t*7,1); return sin(a)+.16*sin(a*2)+.17*sin(3*a)+.09*sin(4.002*a); };
      break;
    case "horn":
      attack=.008;decay=1.3;tail=.056;ring=.237;
      fn=(p,t)=>{ const a=p+.1*sin(t*31)*Math.min(t*8,1);return Math.tanh(1.14*sin(a)+.4*sin(2*a)+.29*sin(3.011*a)+.16*sin(4*a)+.13*sin(5*a)); };
      break;
    case "tine":
      attack=.006;decay=2.4;tail=.23;ring=.158;
      fn=(p,t)=>sin(p+.72*exp(-t*6)*sin(2.01*p))+.12*sin(p*3)+.1*sin(p*4.012);
      break;
    case "pad":
      attack=.13;decay=.53;tail=.28;ring=.105;
      fn=(p,t)=>(sin(p*1.003)+sin(p*.996)+.16*sin(p*2))*.52;
      break;
    default: throw Error(patch);
  }
  render(u,hold+tail,volume*ring,pan,t=>{
    const phase=omega*(t+slideSize*(1-exp(-t/.027)));
    const release=t<=hold ? 1 : .5+.5*Math.cos(Math.PI*(t-hold)/tail);
    return fn(phase,t)*Math.min(1,t/attack)*release*exp(-decay*t);
  });
}
function beatKit(type,u,level=1) {
  let low=0,old=0;
  if(type==="kick") {
    render(u,.285,.57*level,0,t=>{
      const a=tau*(50*t+112*.023*(1-exp(-t/.023)));
      return (Math.tanh(1.5*sin(a))+.24*noise()*exp(-t*370))*exp(-t*15)*Math.min(1,t*940);
    });
  } else if(type==="rim"||type==="snare") {
    const rim=type==="rim";
    render(u,rim?.095:.20,(rim?.166:.259)*level,-.09,t=>{
      const n=noise(); low=low*.49+.51*n;
      const tone=rim?sin(1420*tau*t)*.7:sin(tau*t*(174+29*exp(-t*45)))*.94+sin(346*tau*t)*.39;
      return (tone*exp(-t*(rim?70:34))+(n-low*.79)*1.54*exp(-t*(rim?64:22)))*Math.min(1,t*660);
    });
  } else if(type==="hat"||type==="open"||type==="brush") {
    const open=type==="open", brush=type==="brush";
    render(u,open?.23:.095,(brush?.049:.086)*level,brush?-.52:.46,t=>{
      const n=noise(); low+=.85*(n-low);
      const f=low-old;old=low;
      return f*exp(-t*(open?21:brush?49:83))*Math.min(1,t*(brush?210:1800));
    });
  } else if(type==="clank") {
    render(u,.335,.18*level,-.35,t=>(sin(tau*376*t)+.65*sin(tau*1182*t)+.48*sin(tau*2841*t)+
      .44*noise()*exp(-t*57))*exp(-20*t)*Math.min(1,t*1000));
  } else if(type==="tom") {
    render(u,.26,.32*level,.27,t=>{
      const a=tau*(93*t+51*.045*(1-exp(-t/.045)));
      return (sin(a)+.36*sin(1.64*a))*exp(-17*t)*Math.min(1,t*800);
    });
  }
}
function pad(u,notes,length=15.5,vol=.47){
  notes.forEach((note,k)=>play("pad",u,note,length,vol,(k%2?-.56:.56)));
}
function keys(u,notes,length,vol=.72,style="tine"){
  notes.forEach((note,k)=>play(style,u+.044*k,note,length,vol*(1-.08*k),-.42+.23*k));
}
function line(bar,events,style="flute",vol=.84,pan=.09) {
  for(const [u,n,len,emphasis=1,slide=0] of events){
    play(style,bar+u,n,len,vol*emphasis,pan,slide);
    if (style==="flute"||style==="horn"||style==="bell"){
      play(style,bar+u+3,n,len,vol*emphasis*.157,-.52);
      play(style,bar+u+6,n,len,vol*emphasis*.064,.54);
    }
  }
}
function finish(name,aim=.133){
  // A short stereo room, a gentle DC cut, and a seamless cyclic history.
  const pcm=Buffer.alloc(44+samples*4);
  pcm.write("RIFF");pcm.writeUInt32LE(pcm.length-8,4);pcm.write("WAVEfmt ",8);
  pcm.writeUInt32LE(16,16);pcm.writeUInt16LE(1,20);pcm.writeUInt16LE(2,22);
  pcm.writeUInt32LE(sr,24);pcm.writeUInt32LE(sr*4,28);pcm.writeUInt16LE(4,32);
  pcm.writeUInt16LE(16,34);pcm.write("data",36);pcm.writeUInt32LE(samples*4,40);
  const result=out.map(a=>new Float32Array(a.length));
  let sq=0;
  for(let ch=0;ch<2;ch++){
    const x=out[ch], y=out[1-ch], z=result[ch];
    let slow=0;
    function tap(a,i){return i>=0?a[i]:cyclic?a[i+samples]:0}
    for(let i=cyclic?-3600:0;i<samples;i++){
      const sample=tap(x,i)+.091*tap(y,i-941)+.081*tap(x,i-1447)+.048*tap(y,i-2519)+.042*tap(x,i-3079)+.032*tap(y,i-5108);
      slow+=.0035*(sample-slow);
      if(i<0) continue;
      z[i]=(sample-slow)*(cyclic?1:Math.min(1,(samples-i)/sr/.24));
      sq+=z[i]*z[i];
    }
  }
  const gain=aim/Math.sqrt(sq/(2*samples));
  let peak=0,rms=0,jump=0;
  for(let ch=0;ch<2;ch++){
    const audio=result[ch];
    jump=Math.max(jump,Math.abs(audio[0]-audio[samples-1])*gain);
    for(let i=0;i<samples;i++) {
      const f=.895*Math.tanh(gain*audio[i]/.895);
      peak=Math.max(peak,Math.abs(f));rms+=f*f;
      pcm.writeInt16LE(Math.round(32767*f),44+4*i+2*ch);
    }
  }
  if(!Number.isFinite(rms)||peak<.12||peak>.9||jump>.11)throw new Error(name+" peak "+peak+" jump "+jump);
  const file=path.join(folder,name+".wav");
  fs.writeFileSync(file,pcm);
  console.log(name,(samples/sr).toFixed(3)+"s","peak "+(20*Math.log10(peak)).toFixed(1)+"dB","rms "+(10*Math.log10(rms/(samples*2))).toFixed(1)+"dB","seam "+jump.toFixed(4));
  if(importing&&!fs.existsSync(file+".meta")){
    const meta=fs.readFileSync(path.join(root,"Assets/NightRun/Resources/NightAudio/AlleyAmbience/AlleyAmbience_01.wav.meta"),"utf8");
    fs.writeFileSync(file+".meta",meta.replace(/guid:.*/,"guid: "+crypto.randomBytes(16).toString("hex")).replace("quality: 1","quality: 0.54").replace("preloadAudioData: 0","preloadAudioData: 1").replace("3D: 1","3D: 0"));
  }
}

// Sunset: three short rising notes, a long answer, then the same motif turned around.
// Bm9 / Gmaj9 / Dmaj9 / A6sus. The bridge takes the flute into F# minor.
const duskChords = [
 [35,54,57,62,73], [31,55,59,62,69], [38,54,57,61,64], [33,55,59,62,66],
 [35,54,57,62,73], [31,54,59,62,69], [40,55,59,62,66], [33,55,59,61,64],
 [31,54,59,62,69], [30,52,57,61,66], [28,55,59,62,66], [30,52,58,61,64],
 [35,54,57,62,73], [31,55,59,62,69], [38,54,57,61,64], [33,55,59,62,64]
];
const duskSong = [
 [[0,71,1.6],[2,74,1.4],[4,78,2.3,1,-2],[7,76,1.5],[10,74,3.5],[14,69,1.3,.84]],
 [[0,71,3],[4,69,1.5],[6,67,1.5],[9,66,2.2],[12,62,2.8]],
 [[0,66,1.6],[2,69,1.6],[4,74,2.2],[7,76,1.4],[9,78,3.9],[14,81,1]],
 [[1,78,2],[4,76,4,1,-2],[11,73,1],[12,74,1],[14,76,1]],
 [[0,78,1.6],[2,81,1.4],[4,83,2.8,1,-2],[8,81,1.5],[10,78,2.2],[13,76,1.6]],
 [[0,74,4],[5,71,1.5],[7,69,1.4],[9,71,3],[13,67,2]],
 [[0,66,1.65],[2,67,1.65],[5,71,1.6],[7,74,1.6],[10,76,2.1],[13,74,1.5]],
 [[0,73,4.7],[7,69,2],[10,73,1.4],[12,76,2]],
 [[0,71,4.5],[7,69,1.6],[10,67,2.8],[14,66,1]],
 [[1,64,4.4],[8,66,2.5],[12,69,2]],
 [[0,67,1.6],[2,69,1.6],[4,71,2.8],[9,74,3],[13,71,2]],
 [[0,70,2.6],[4,73,1.5],[6,76,2],[10,78,4,1,-2]],
 [[0,71,1.6],[2,74,1.4],[4,78,2.3,1,-2],[7,76,1.1],[9,78,3],[13,81,1.8]],
 [[0,83,3.6],[5,81,1.6],[7,78,1.8],[10,74,3],[14,71,1]],
 [[0,69,1.6],[2,71,1.6],[4,74,1.6],[7,76,2],[10,74,2.5],[14,73,1]],
 [[0,71,2.4],[4,69,4],[10,64,1.2,.72],[12,69,1.4,.76],[14,73,1.2,.8]]
];
function lanterns() {
  start(136,16,true,.075);
  duskChords.forEach(([bass,...voicing],k)=>{
    const at=k*16, bridge=k>=8&&k<12;
    line(at,duskSong[k],bridge?"bell":"flute",bridge?.76:.89);
    pad(at,voicing,15.6,.4);
    for(const u of (bridge?[2,9]:[2,6,11,14]))keys(at+u,voicing,u===9?4.7:1.35,u===11?.44:.59);
    const bassline=bridge?[[0,0,4],[5,7,1.6],[8,0,3],[12,12,2]]:[[0,0,2.6],[3,12,1.25],[6,7,1.7],[8,0,1.78],[11,12,2.15],[14,7,1.62]];
    for(const [u,o,d] of bassline)play("bass",at+u,bass+o,d,.77,0,u===0?-1:0);
    for(const u of (bridge?[0,8]:[0,6,8,11]))beatKit("kick",at+u,u===11?.67:.89);
    for(const u of [4,12])beatKit(bridge?"rim":"snare",at+u,.93);
    for(let i=0;i<16;i+=2){
      beatKit(i===14&&k%4===1?"open":"hat",at+i,i%4?.75:.46);
      if(k>3)beatKit("brush",at+i+1,.61);
    }
    if(k>=4)for(const u of [1,5,7,10,13,15]){
      play("pluck",at+u,voicing[Math.floor(u/4)]+12,.76,.205,u%3?-.47:.48);
    }
    if(k%4===3){
      for(const u of [10,13,14,15])beatKit(u<14?"snare":"tom",at+u,.53);
    }
  });
  finish("Lantern Sprint");
}

// Blue streets: a lilting F-minor detour. The answering notes play in the opposite ear.
const canalChords=[
 [29,53,60,63,68],[34,53,58,62,68],[32,55,60,63,70],[31,53,58,62,65],
 [29,53,60,63,68],[34,53,58,62,68],[37,56,60,65,68],[36,55,58,64,67],
 [32,55,60,63,70],[39,55,58,62,65],[37,56,60,65,68],[36,55,58,62,64],
 [29,53,60,63,68],[34,53,58,62,68],[37,56,60,65,68],[36,55,58,64,67]
];
const canalSong=[
 [[1,72,1],[3,75,2],[6,77,3.7],[11,75,1],[13,72,2]],
 [[0,70,3.5],[5,68,2],[8,70,2.5],[13,65,1]],
 [[0,68,3],[4,72,1.2],[6,75,3],[10,72,1.3],[12,68,1]],
 [[2,67,3.3],[7,65,1.2],[10,62,4]],
 [[1,72,1],[3,75,2],[6,77,3],[10,80,1.2],[12,77,2.5]],
 [[0,74,3.8],[5,70,2],[9,68,3.9]],
 [[0,65,1.4],[2,68,1.8],[5,72,2.3],[9,77,4]],
 [[0,76,2.3],[4,72,3.7],[10,70,1.5],[12,67,2]],
 [[0,68,3.3],[5,70,1.3],[7,72,2.6],[10,75,2.1],[13,72,1.4]],
 [[0,70,3.4],[5,67,2],[8,65,4.8]],
 [[2,68,2],[5,72,2.8],[9,73,4.1]],
 [[0,72,2.6],[4,70,1.7],[7,67,2.6],[11,64,4]],
 [[1,72,1],[3,75,2],[6,77,3.7],[11,80,1],[13,77,2]],
 [[0,75,2],[3,74,2.2],[7,70,2.4],[10,68,2.7]],
 [[0,65,1.45],[2,68,1.45],[4,72,1.45],[6,73,2.6],[10,72,2],[13,68,1]],
 [[0,67,3.7],[5,64,2.2],[8,60,4.8]]
];
function canal() {
  start(121,16,true,.17);
  canalChords.forEach(([bass,...chord],i)=>{
    const at=i*16;
    pad(at,chord,15.3,.68);
    keys(at,chord,3,.72); keys(at+6,chord,1.4,.57);
    keys(at+9,chord.slice(1),4.3,.64);
    line(at,canalSong[i],i%4===3||i===8||i===9?"flute":"bell",.81,.19);
    for(const [u,o,l] of [[0,0,3.8],[5,7,2],[8,12,1.7],[11,0,2.2],[14,7,1.3]])
      play("bass",at+u,bass+o,l,.78);
    [0,5,8,14].forEach(u=>beatKit("kick",at+u,u%8?.54:.84));
    [4,12].forEach(u=>{
      beatKit("rim",at+u,.98);
      if(i%8>2)beatKit("snare",at+u,.64);
    });
    for(let j=0;j<8;j++) {
      beatKit(j===5&&i%2===0?"open":"brush",at+2*j,j%2?.9:.57);
      if(i>=4&&i<14&&j%2===0)beatKit("hat",at+2*j+1,.53);
      if(i%4>0&&(j%2===1||j===6)){
        play("pluck",at+2*j,chord[(i+j*3)%4]+(j===5?12:0),.81,.29,-.55);
      }
    }
    if(i%4===3)for(const u of [9,11,14,15])beatKit(u===11?"rim":"tom",at+u,.41);
  });
  finish("Canal Cats",.126);
}

// The crusher breaks the opening figure into 3 + 3 + 2 accents.
function compact(){
  start(158,16,true,.012);
  const run=[[28,55,59,62,64],[28,55,59,62,64],[24,55,59,62,64],[35,54,57,63,66],
      [28,55,59,62,64],[31,55,59,62,69],[33,57,60,64,67],[35,54,57,63,66]];
  const calls=[
    [[0,64,1.3],[3,71,1.4],[6,76,1.5],[8,74,3.5],[13,71,2]],
    [[0,67,1.3],[3,69,1.4],[6,71,1.5],[9,67,3.5],[14,64,1]],
    [[0,60,1.3],[3,67,1.4],[6,72,1.5],[8,76,2.6],[12,74,2]],
    [[0,71,2],[4,69,1.5],[7,66,3],[11,63,4]],
    [[0,64,1.3],[3,71,1.4],[6,76,1.5],[8,79,2.6],[12,76,2.1]],
    [[0,74,3],[4,71,1.5],[7,67,3],[11,71,3]],
    [[0,69,1],[2,72,1],[4,76,1],[7,79,2.3],[10,76,2.3],[13,72,1]],
    [[0,71,3],[4,66,1.6],[6,63,1.6],[8,59,4]]
  ];
  for(let i=0;i<16;i++){
    let [bass,...chord] = run[i%8];
    if(bass===24)bass+=12;
    const at=i*16;
    line(at,calls[i%8],i>=8&&i<12?"pluck":"horn",1.12);
    if(i>=8){
      pad(at,chord,15.8,.64);
      line(at,calls[i%8].map(([u,n,l])=>[u,n+12,l]),"bell",.28,-.4);
    }
    for(const j of [0,3,6,8,11,14]) {
      const hot=j===0||j===8;
      play("motor",at+j,bass+(j===11?7:j===14?12:0),hot?2.35:1.51,.96);
      beatKit("kick",at+j,hot?1:.72);
      if(!hot)keys(at+j,chord,1.22,.33,"pluck");
    }
    for(const j of [4,12]){
      beatKit("snare",at+j,1.32);
      beatKit("clank",at+j+.12,j===4?.53:.71);
    }
    if(i%4===2)for(const j of [1,5,9,13])play("motor",at+j,bass+19,.63,.32,.48);
    if(i%4===0)beatKit("open",at,1.25);
    for(let j=0;j<16;j+=2){
      beatKit(j===10&&i%2?"open":"hat",at+j,j%4?.8:.52);
      if(i%4>1)beatKit("brush",at+j+1,.79);
    }
    if(i%4===3)for(let j=8;j<16;j+=1)beatKit(j%3?"tom":"snare",at+j,.4+(j-8)*.06);
  }
  finish("Shutter Chase",.151);
}

function home(){
  start(100,8,false,.12);
  const changes=[[38,54,57,61,64],[35,54,57,62,66],[31,55,59,62,69],[33,55,57,61,64],
                 [28,55,59,62,66],[33,55,59,61,64],[38,54,57,61,64],[38,54,57,62,66]];
  const tune=[
    [[0,74,1.6],[2,76,1.6],[4,78,3],[8,81,5]],
    [[0,78,2.7],[4,76,2.7],[8,74,5]],
    [[0,71,1.8],[2,74,1.6],[4,78,3.7],[9,76,2],[12,74,2]],
    [[0,73,4],[6,69,3],[10,64,4]],
    [[0,67,1.6],[2,69,1.6],[4,71,4],[10,74,3.8]],
    [[0,73,4.8],[7,69,2.5],[12,76,2.4]],
    [[0,78,4.4],[7,76,2],[10,74,6]],
    [[0,62,6],[2,69,6],[4,74,6],[6,81,6]]
  ];
  changes.forEach(([b,...chord],i)=>{
    const u=16*i;
    line(u,tune[i],"bell",.79);
    pad(u,chord,15,.99);
    play("bass",u,b,6,.58);
    if(i<7)play("bass",u+8,b+7,5,.38);
    keys(u,chord,4,.65);
    if(i<7){
      for(const j of [2,6,10,12,14])play("tine",u+j,chord[Math.floor(j/4)],2.3,.65,-.31);
      beatKit("rim",u+12,.32);
    }
  });
  finish("Dinner Bell",.109);
}

function retry(){
  start(109,2,false,0);
  line(0,[[0,74,1.4],[2,71,2.7],[6,69,1.5],[8,66,3.2],[12,64,4],[18,62,6.4]],"tine",1.27);
  keys(0,[47,54,59,62,66],7,.57);
  keys(10,[43,50,55,59,66],7,.54);
  keys(18,[38,54,57,61,64],8,.55);
  play("bell",20,74,5,.41,.24);
  finish("One More Paw",.084);
}
lanterns();
canal();
compact();
home();
retry();
