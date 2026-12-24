// A local reader for the standalone WebGL folder. Requires only Node.js.
// node Tools/Preview-NekoWeb.cjs [path/to/dist] [--open] [--port=18787]
"use strict";
const fs=require("node:fs"),path=require("node:path"),http=require("node:http");
const {spawn}=require("node:child_process");
const args=process.argv.slice(2);
const root=fs.realpathSync(args.find(a=>!a.startsWith("--")) ||
  (fs.existsSync(path.join(__dirname,"dist","index.html"))?path.join(__dirname,"dist"):
   path.join(__dirname,"../Builds/ShotgunNekoWeb/dist")));
const port=Number(args.find(a=>a.startsWith("--port="))?.slice(7)??18787);
if(!Number.isInteger(port)||port<0||port>65535) throw new RangeError("Invalid port.");
const host="127.0.0.1";
const types={".html":"text/html; charset=utf-8",".js":"text/javascript; charset=utf-8",
  ".mp4":"video/mp4",".mp3":"audio/mpeg",".jpg":"image/jpeg",".txt":"text/plain; charset=utf-8"};
const routes=new Map();
function add(name){
  const requested=path.join(root,name);
  if(fs.realpathSync(requested)!==requested || !fs.statSync(requested).isFile())
    throw new Error("Missing or redirected WebGL asset "+name);
  const bytes=fs.readFileSync(requested);
  routes.set("/"+name,{bytes,type:types[path.extname(name)]||"application/octet-stream"});
}
add("index.html");
routes.set("/",routes.get("/index.html"));
for(const name of ["lantern","canal","press","dinner","retry"]) add("StreamingAssets/Score/"+name+".mp3");
for(const name of ["closing","supper","extra"]) add("StreamingAssets/Story/"+name+".jpg");
add("StreamingAssets/Training/golden.mp4");
add("Market-Gothic-OFL.txt");
const assets=Array.from(routes.get("/").bytes.toString("utf8").matchAll(/buildUrl\s*\+\s*["']\/([\w.-]+)["']/g),m=>m[1]);
if(assets.length!==4 || assets.some(f=>!/^[-\w.]+\.(?:loader\.js|unityweb)$/.test(f)))
  throw new Error("Unexpected WebGL template.");
for(const name of assets)add("Build/"+name);
const server=http.createServer((req,res)=>{
  function empty(code){res.writeHead(code);res.end();}
  if(req.headers.host!==host+":"+server.address().port) return empty(403);
  if(req.method!=="HEAD"&&req.method!=="GET")return empty(405);
  const name=req.url.split("?")[0];
  const data=routes.get(name);
  if(!data)return empty(name==="/favicon.ico"?204:404);
  const size=data.bytes.length;
  let body=data.bytes,status=200;
  const headers={"Content-Type":data.type,"Cache-Control":"no-store",
    "X-Content-Type-Options":"nosniff","Cross-Origin-Resource-Policy":"same-origin"};
  if(data.type==="video/mp4"){
    headers["Accept-Ranges"]="bytes";
    const range=/^bytes=(\d*)-(\d*)$/.exec(req.headers.range||"");
    if(range && (range[1] || range[2]) && req.method==="GET"){
      const start=range[1]?Number(range[1]):Math.max(0,size-Number(range[2]));
      const end=range[1]&&range[2]?Math.min(Number(range[2]),size-1):size-1;
      if(start>end || start>=size){
        res.writeHead(416,{"Content-Range":"bytes */"+size});
        return res.end();
      }
      status=206;
      headers["Content-Range"]="bytes "+start+"-"+end+"/"+size;
      body=body.subarray(start,end+1);
    }
  }
  headers["Content-Length"]=body.length;
  res.writeHead(status,headers);
  res.end(req.method==="HEAD"?undefined:body);
});
server.on("error",error=>{
  console.error(error.code==="EADDRINUSE"?"이 포트는 이미 열려 있어요. 기존 미리보기 창을 닫거나 --port=18788을 사용하세요.":error.message);
  process.exitCode=1;
});
server.listen(port,host,()=>{
  const url="http://"+host+":"+server.address().port+"/";
  console.log("샷건 네코    "+url+"\n이 컴퓨터에서만 열립니다. 창을 닫거나 Ctrl+C로 종료하세요.");
  if(args.includes("--open")){
    const command=process.platform==="win32"?"explorer.exe":process.platform==="darwin"?"open":"xdg-open";
    const child=spawn(command,[url],{stdio:"ignore",windowsHide:true});
    child.on("error",()=>console.log("위 주소를 브라우저에서 열어 주세요."));
    child.unref();
  }
});
