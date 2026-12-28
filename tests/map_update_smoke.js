// Node.js 22+; node tests/map_update_smoke.js [path-to-_internal]
// Isolated browser, synthetic island, and loopback-only mock endpoints. Never starts MapService.
const {spawn} = require("node:child_process");
const {once} = require("node:events");
const fs = require("node:fs");
const http = require("node:http");
const os = require("node:os");
const path = require("node:path");
const {createInterface} = require("node:readline");
const root = path.resolve(process.argv[2] || path.join(__dirname, ".."));

function terrain() {
  const n = 32, cells = n*n, types = Buffer.alloc(cells), roads = Buffer.alloc(cells*2);
  for (let i=0; i<cells; i++) {
    const x = i%n, y = Math.floor(i/n);
    if (y<10) types[i]=1;
    else if (x===11 || x===12) { roads[i*2]=5; roads[i*2+1]=2; }
    else if (y===14) roads[i*2]=9;
  }
  return {map_id:"mock", terrain_id:"v1", island_bounds:[0,0,n-1,n-1], grid_region:[0,0,n,n],
    grid_types_b64:types.toString("base64"), grid_heights_b64:Buffer.alloc(cells,1).toString("base64"),
    grid_material_b64:roads.toString("base64"), height_unit:2, height_scale_m:0.6,
    names_by_config:{41001:"测试鱼甲",41002:"测试鱼乙"}};
}

function snapshot(frame) {
  const fish = ["101","102"].map(guid => ({guid,config_id:2,grid_xy:[16,8],world_xyz:[10,0,5],
    asset_path:"Entity/Creature/3_Fish/MediumShadow"}));
  const entities = [...fish,{guid:"201",config_id:31001,grid_xy:[20,17],world_xyz:[12,1,10],
    asset_path:"Entity/1_Tree/Apple"}];
  const fish_groups = fish.map(({guid},i) => ({shadow_guids:[guid],shadow_grid:[16,8],matched:true,
    fish_config:41001+((frame-1+i)%2),star:2,quality:"gold"}));
  return {frame,entities,fish_groups,summary:{with_transform:entities.length},
    player:{guid:"999",grid_xy:[15,19],world_xyz:[9,1,11]}};
}

const fixtures = {"/api/terrain":terrain(), "/api/live":snapshot(1), "/api/snapshot/capture":{ok:true,state:snapshot(2)},
  "/api/auto/status":{on:false,interval:10,last_error:"模拟错误"}, "/api/theme":{theme:"light"},
  "/api/snapshot/status":{monitoring:true}, "/api/stars":{41001:2,41002:2}, "/api/quality":{}, "/api/quality-config":{}};
const types = {".html":"text/html; charset=utf-8", ".js":"text/javascript", ".json":"application/json",
  ".png":"image/png", ".webp":"image/webp", ".css":"text/css"};
const missing = new Set();
const server = http.createServer((req,res) => {
  const route = decodeURIComponent(new URL(req.url,"http://127.0.0.1").pathname);
  if (Object.hasOwn(fixtures,route)) {
    res.writeHead(200,{"content-type":"application/json"}); res.end(JSON.stringify(fixtures[route])); return;
  }
  const relative = route==="/" ? "snapshot_view.html" : route.slice(1);
  const file = path.resolve(root,relative), mime=types[path.extname(file)];
  if ((route==="/" || ["/map-assets/","/renderer/","/icons/"].some(p=>route.startsWith(p))) && mime &&
      file.startsWith(root+path.sep) && fs.existsSync(file)) {
    res.writeHead(200,{"content-type":mime}); res.end(fs.readFileSync(file)); return;
  }
  missing.add(route); res.writeHead(404); res.end();
});

// This function executes in the actual map page. No application objects are replaced.
async function checkPage() {
  const byId = id => document.getElementById(id);
  const assert = (ok,msg) => { if (!ok) throw Error(msg); };
  const wait = async (check,msg) => {
    const deadline = performance.now()+12000;
    while (!check()) {
      assert(performance.now()<deadline, "Timeout: "+msg+"; "+byId("subtitle").textContent);
      await new Promise(requestAnimationFrame);
    }
  };
  await wait(() => state.data && state.meta && models3D?.ready && terrainGL?.ready && state.hits.length, "scene");
  assert(byId("welcome").hidden,"welcome still visible");
  await wait(() => !byId("feedback").hidden && byId("feedback").textContent.includes("模拟错误"),"error feedback");
  await wait(() => roadReady && terrainGL.atlasTex,"road textures");
  assert(Object.keys(roadImages).length===29,"expected 29 decoded road images");
  assert(unitH===1 && terrainCells.some(c=>c.material===5 && c.materialVariant===2) &&
    terrainCells.some(c=>c.material===9),"road metadata / height scale");
  assert(Object.keys(models3D.data).length>=269,"3D model inventory");
  const hits = state.hits.filter(h=>["101","102"].includes(h.guid));
  assert(hits.length===2 && Math.abs((hits[0].x0+hits[0].x1)-(hits[1].x0+hits[1].x1))>1,"overlapping fish");
  assert(state.fishInfoByGuid.get("101").fish_config===41001 && state.fishInfoByGuid.get("102").fish_config===41002,"fish identity");
  const buttons = () => byId("bioAltMode").querySelectorAll("button");
  assert(buttons().length===3,"expected three outline toggles");
  for (const [i,key] of ["altHideQuality","altHideRainbow","altHideUncollected"].entries()) {
    buttons()[i].click(); assert(state[key],"inactive switch: "+key);
  }
  assert(fishOutlineMode({fish_config:41001,quality:"gold",rainbow:true},true)==="","outline still visible");
  byId("bioReset").click();
  assert(!state.altHideQuality && !state.altHideRainbow && !state.altHideUncollected,"outline reset");
  const ortho=byId("orthoToggle"), view=byId("extentSelect");
  const setView = value => { view.value=value; view.dispatchEvent(new Event("change")); };
  ortho.click(); assert(cam.ortho && ortho.checked,"manual orthographic switch");
  const initialYaw=cam.yaw; byId("rotRight").click(); assert(cam.yaw!==initialYaw,"rotation");
  setView("plan"); assert(isPlanMode() && cam.ortho && ortho.disabled,"plan");
  setView("main"); assert(!isPlanMode() && !cam.ortho && !ortho.disabled,"perspective");
  const initialZoom=cam.zoom; byId("zoomOut").click(); assert(cam.zoom<initialZoom,"zoom");
  const savedZoom=cam.zoom; byId("monitorBtn").click();
  await wait(() => state.data.frame===2 && !window.__captureBusy,"mock capture");
  assert(cam.zoom===savedZoom,"capture reset zoom");
  assert(state.fishInfoByGuid.get("101").fish_config===41002,"stale fish after refresh");
  byId("resetView").click();
  await new Promise(requestAnimationFrame);
  let restored=0;
  for (const layer of [terrainGL,models3D]) {
    const gl=layer.renderer.getContext();
    assert(gl.getError()===gl.NO_ERROR,"initial WebGL error");
    const loss=gl.getExtension("WEBGL_lose_context");
    if (loss) {
      loss.loseContext();
      await wait(() => !layer.ready,"context loss");
      await new Promise(requestAnimationFrame);
      if (layer===terrainGL) {
        const canvas = byId("terrain");
        const alpha = canvas.getContext("2d").getImageData(canvas.width>>1,canvas.height>>1,1,1).data[3];
        assert(alpha>0,"empty terrain fallback");
      }
      const before=state.hits;
      byId("labelToggle").click();
      assert(state.hits!==before && state.hits.some(h=>h.guid==="101"),"no fish redraw during WebGL fallback");
      const lostError=gl.getError();
      assert(lostError===gl.NO_ERROR || lostError===gl.CONTEXT_LOST_WEBGL,"unexpected error during context loss: "+lostError);
      loss.restoreContext();
      await wait(() => layer.ready,"context restore");
      await new Promise(requestAnimationFrame);
      restored++;
    }
    assert(layer.renderer.info.render.triangles>0,"empty WebGL layer");
    const glError=gl.getError();
    assert(glError===gl.NO_ERROR,layer.renderer.domElement.id+" WebGL error after restore: "+glError);
  }
  return {version:APP_VERSION,restored,frame:state.lastFrame,roads:Object.keys(roadImages).length,
    models:Object.keys(models3D.data).length,fish:state.fishGroups.length,
    triangles:[terrainGL,models3D].map(layer=>layer.renderer.info.render.triangles)};
}

async function main() {
  const executable = [process.env.CHROME_PATH, "C:/Program Files/Google/Chrome/Application/chrome.exe",
    "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"].find(file=>file && fs.existsSync(file));
  if (!executable) throw Error("Set CHROME_PATH to a Chromium browser");
  server.listen(0,"127.0.0.1"); await once(server,"listening");
  const profile=fs.mkdtempSync(path.join(os.tmpdir(),"map-smoke-"));
  const browser=spawn(executable,["--headless","--no-first-run","--disable-background-networking",
    "--disable-extensions","--use-angle=swiftshader","--enable-unsafe-swiftshader","--window-size=1360,900",
    "--remote-debugging-port=0","--user-data-dir="+profile,"about:blank"],{stdio:["ignore","ignore","pipe"]});
  const exited=once(browser,"exit");
  const timeout=setTimeout(()=>browser.kill(),40000);
  let ws;
  try {
    const output=createInterface({input:browser.stderr});
    const address=await new Promise((resolve,reject)=>{
      output.on("line",line=>{ if (line.startsWith("DevTools listening on ")) resolve(line.split(" ").pop()); });
      output.once("close",()=>reject(Error("Chrome failed to start")));
    });
    ws=new WebSocket(address); await once(ws,"open");
    const errors=[], replies=new Map(); let id=0, sessionId, loaded;
    const send=(method,params={})=>new Promise((resolve,reject)=>{
      replies.set(++id,{resolve,reject});
      ws.send(JSON.stringify({id,method,params,sessionId}));
    });
    ws.onclose=()=>{for (const p of replies.values()) p.reject(Error("Chrome disconnected"));};
    ws.onmessage=({data})=>{
      const msg=JSON.parse(data);
      if (msg.id) {
        const p=replies.get(msg.id); if (!p) return; replies.delete(msg.id);
        if (msg.error) p.reject(Error(msg.error.message)); else p.resolve(msg.result);
      } else if (msg.method==="Page.loadEventFired") loaded();
      else if (msg.method==="Log.entryAdded" && /INVALID_|WebGL error/.test(msg.params.entry.text)) errors.push(msg.params.entry.text);
      else if (msg.method==="Runtime.exceptionThrown") errors.push(msg.params.exceptionDetails.exception?.description || msg.params.exceptionDetails.text);
      else if (msg.method==="Runtime.consoleAPICalled" && msg.params.type==="error") errors.push(msg.params.args.map(a=>a.value||a.description));
    };
    const {targetId}=await send("Target.createTarget",{url:"about:blank"});
    ({sessionId}=await send("Target.attachToTarget",{targetId,flatten:true}));
    const ready=new Promise(resolve=>{loaded=resolve;});
    await send("Page.enable"); await send("Runtime.enable"); await send("Log.enable");
    await send("Page.navigate",{url:"http://127.0.0.1:"+server.address().port+"/"});
    await Promise.race([ready,exited.then(()=>{throw Error("browser exited during navigation");})]);
    const result=await send("Runtime.evaluate",{expression:"("+checkPage.toString()+")()",awaitPromise:true,returnByValue:true});
    if (result.exceptionDetails) errors.push(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
    if (missing.size) errors.push("Missing: "+[...missing].join(", "));
    if (errors.length) throw Error(errors.join("\n"));
    console.log("PASS",result.result.value);
  } finally {
    server.close();
    if (ws?.readyState===WebSocket.OPEN) ws.send(JSON.stringify({id:99999,method:"Browser.close"}));
    else browser.kill();
    await exited; clearTimeout(timeout);
    fs.rmSync(profile,{recursive:true,force:true,maxRetries:5});
  }
}

main().catch(err=>{console.error(err); process.exitCode=1;});
