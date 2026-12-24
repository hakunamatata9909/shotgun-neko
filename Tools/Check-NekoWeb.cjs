// Local verification for the campaign. No host API or upload step.
// node Tools/Check-NekoWeb.cjs Builds/ShotgunNekoWeb/dist
const fs=require("node:fs"),path=require("node:path"),crypto=require("node:crypto");
const {brotliDecompressSync}=require("node:zlib"), assert=require("node:assert/strict");
const root=path.resolve(process.argv[2]||"Builds/ShotgunNekoWeb/dist");
const files=fs.readdirSync(root,{recursive:true}).filter(f=>fs.statSync(path.join(root,f)).isFile())
    .map(f=>f.replaceAll("\\","/")).sort();
const html=fs.readFileSync(path.join(root,"index.html"),"utf8");
const urls=Array.from(html.matchAll(/buildUrl\s*\+\s*["']\/([^"']+)["']/g),m=>"Build/"+m[1]);
assert.equal(urls.length,4,"Template must reference a loader, framework, data and WebAssembly");
const tracks=["lantern","canal","press","dinner","retry"].map(t=>"StreamingAssets/Score/"+t+".mp3");
const artwork=["closing","supper","extra"].map(t=>"StreamingAssets/Story/"+t+".jpg");
const training="StreamingAssets/Training/golden.mp4";
assert.deepEqual(files,[...urls,...tracks,...artwork,training,"index.html","Market-Gothic-OFL.txt"].sort(),"Unexpected or missing files in the WebGL output");
assert(!html.includes("{{{")&&!html.includes("#if "),"Unresolved template token");
assert(!/<(?:script|link|img|video|audio|source)[^>]*(?:src|href)=["'](?:https?:)?\/\//i.test(html),"Unexpected network dependency");
const checks=[];
for(const file of files){
  const loc=path.join(root,file);
  assert.equal(fs.realpathSync(loc),path.join(fs.realpathSync(root),file),"Package may not contain redirected files");
  const raw=fs.readFileSync(loc);
  const buff=file.endsWith(".unityweb")?brotliDecompressSync(raw):raw;
  assert(raw.length>0 && buff.length>0,"Empty resource "+file);
  if(file===training){
    assert(raw.equals(fs.readFileSync(path.join(__dirname,"../Assets",file))),"Lesson out of sync with project");
    assert(raw.length>4096 && raw.toString("ascii",4,8)==="ftyp" && raw.includes("avc1") &&
      raw.indexOf("moov")>=8 && raw.indexOf("moov")<raw.indexOf("mdat"),"Expected a fast-start H.264 lesson");
  }
  if(artwork.includes(file)){
    assert(raw.equals(fs.readFileSync(path.join(__dirname,"../Assets",file))),"Story panel out of sync with the project "+file);
    assert(raw.length>4096 && raw.readUInt16BE(0)===0xffd8 && raw.readUInt16BE(raw.length-2)===0xffd9,"Invalid JPEG "+file);
  }
  if(tracks.includes(file)){
    const checkedIn=fs.readFileSync(path.join(__dirname,"../Assets",file));
    assert(raw.equals(checkedIn),"Score asset out of sync with the project "+file);
    assert(raw.length>1024 && (raw.subarray(0,3).toString()==="ID3" || (raw.readUInt16BE(0)&0xffe0)===0xffe0),"Bad MPEG audio header "+file);
  }
  if(file.endsWith(".wasm.unityweb")) {
    assert.deepEqual(buff.subarray(0,8),Buffer.from([0,97,115,109,1,0,0,0]),"Invalid WebAssembly header");
    assert(WebAssembly.validate(buff),"Invalid WebAssembly module");
  }
  if(file.endsWith(".data.unityweb")){
    assert.equal(buff.subarray(0,16).toString(),"UnityWebData1.0\x00");
    for(const type of ["CityWorld","RunDirector","EnemyDirector","MarketDisplay","AlleyPlayer"])
      assert(buff.includes(type),"Campaign data is missing "+type);
  }
  for(const marker of ["MarketWebRehearsal","MarketPilot","CityDominoReview","NightWebObserver","NightBrowserEnding",
      "REHEARSAL_READY","NEKO_CITY_REVIEW_READY","NEKO_TRACE "])
    assert(!buff.includes(marker)&&!buff.includes(Buffer.from(marker,"utf16le")),
      "QA build cannot be packaged for distribution ("+marker+" in "+file+")");
  if(file.endsWith("OFL.txt"))assert(/SIL OPEN FONT LICENSE/i.test(buff.toString()),"Check the font license");
  checks.push({file,bytes:raw.length,unpacked:buff.length,sha256:crypto.createHash("sha256").update(raw).digest("hex")});
}
console.log(JSON.stringify({root,files:checks,requiredBytes:checks.filter(f=>urls.includes(f.file)||f.file==="index.html").reduce((s,f)=>s+f.bytes,0),
  lessonBytes:checks.find(f=>f.file===training).bytes,
  artBytes:checks.filter(f=>artwork.includes(f.file)).reduce((s,f)=>s+f.bytes,0),
  scoreBytes:checks.filter(f=>tracks.includes(f.file)).reduce((s,f)=>s+f.bytes,0),
  totalBytes:checks.reduce((s,f)=>s+f.bytes,0)},null,2));
