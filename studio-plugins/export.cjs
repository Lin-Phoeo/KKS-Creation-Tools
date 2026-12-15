// Read only the production ledger. No raw receipts or absolute paths in the export.
const fs=require("node:fs"),path=require("node:path"),crypto=require("node:crypto"),assert=require("node:assert/strict");
const W=fs.realpathSync(process.argv[2]),G=fs.realpathSync(process.argv[3]);
const R=path.join(W,"records"),Q=path.join(R,"plugin-intake-20261214/recheck");
const read=f=>JSON.parse(fs.readFileSync(f,"utf8").replace(/^\uFEFF/,""));
const hash=f=>crypto.createHash("sha256").update(fs.readFileSync(f)).digest("hex");
const rel=f=>path.relative(W,f).split(path.sep).join("/");
const index=read(path.join(Q,"review.json"));
const plan=read(path.join(W,read(path.join(W,"STATE.json")).current_plan));
const raw=read(path.join(R,"plugin-intake-20261209/selection-338-master.json"));
assert.equal(raw.selection_source_sha256,index.selection);
assert.equal(index.selection,plan.selection);
assert.equal(index.rows.length,338);
assert.equal(new Set(plan.items.map(p=>p.id)).size,338);
const table=read(path.join(G,"BepInEx/plugins/Codex.StudioConfigLocalization.json"));
const receipts={},changed=[],unavailable=[];
function record(f){
  const p=path.resolve(Q,f),name=rel(p);
  if(!name.startsWith("records/")||!fs.existsSync(p)||!fs.statSync(p).isFile()){unavailable.push(path.basename(f));return null}
  receipts[name]??=hash(p);return name;
}
const clean=s=>String(s??"").replace(/[\r\n|]+/g," ").trim();
const labels={batch:"下一批",hold:"暂缓",queue:"候选",skip:"跳过",passed:"通过"};
const rows=plan.items.map(p=>{
 const v=index.rows.find(r=>r.n===p.n),initial=raw.records[p.n-1];
 assert(v&&v.id===p.id&&initial.id===p.id);
 const ok=v.result==="通过";
 if(ok)assert(v.signed==="Codex/main" && Object.keys(v.files).length>0);
 const proof=v.report?[v.report,v.receipt,...(v.evidence||[])].map(record).filter(Boolean):[];
 const files=Object.entries(v.files||{}).map(([f,sha])=>{
   const target=path.resolve(G,f),relative=path.relative(G,target).split(path.sep).join("/");
   assert(!relative.startsWith("..")&&!path.isAbsolute(relative));
   if(!fs.existsSync(target)||hash(target)!==sha)changed.push([p.n,path.basename(f)]);
   return {file:relative,sha256:sha};
 });
 const localized=v.localized?{guid:v.localized.pluginGuid,terms:v.localized.rows.length}:null;
 if(ok&&localized)assert(table.filter(r=>r.pluginGuid===localized.guid).length===localized.terms);
 return {n:p.n,id:p.id,title:p.title,selection:p.full,group:p.group,topic:p.topic,lane:p.lane,rank:p.rank,
   initial:initial.status,decision:v.result,reviewed:v.date||null,scope:clean(v.scope),caution:clean(p.caution),
   localized,files,proof};
}).sort((a,b)=>a.n-b.n);
assert.equal(rows.length,338);
assert.equal(rows.filter(r=>r.decision==="通过").length,index.passed);
assert.equal(changed.length,0,JSON.stringify(changed));
assert.equal(unavailable.length,0,JSON.stringify(unavailable));
const compact=n=>String(n).padStart(3,"0");
const md=["# Studio 插件逐项记录","","原编号不随排序改变。分区是工作建议，签核只覆盖末列。历史安装不代表验收。","",
 "|编号|插件|分区|签核|已验范围或缺口|","|---|---|---|---|---|",
 ...rows.map(r=>["",compact(r.n),r.title,labels[r.lane],r.decision,r.scope,""].map(clean).join("|"))];
function emit(name,body){
  assert(!/(?:[A-Z]:[\\/]|file:\/\/|https?:\/\/|[\w.-]+@[\w.-]+\.[a-z]{2,}|sk-[a-z0-9]{16})/i.test(body),"private marker in "+name);
  fs.writeFileSync(path.join(__dirname,name),body+"\n");
}
emit("INDEX.md",md.join("\n"));
emit("ledger.json",JSON.stringify({schema:1,selection:index.selection,reviewDate:index.updated,passed:index.passed,rows},null,2));
emit("evidence.json",JSON.stringify(receipts,null,2));
const shared=new Map();
for(const r of rows)for(const f of r.files){
  const x=shared.get(f.file)??{...f,items:[]};
  assert.equal(x.sha256,f.sha256);
  x.items.push(r.n);
  shared.set(f.file,x);
}
const links=Array.from(shared.values()).filter(x=>x.items.length>1).sort((a,b)=>b.items.length-a.items.length);
emit("SHARED.md",["# 共享文件影响范围","","按实机签核引用归组。每次换文件先确认 SHA，再按关联编号查使用路径。此表只覆盖记录中已引用的文件，不是全部运行依赖。","","|文件|涉及选项|编号|SHA-256|","|---|---:|---|---|",...links.map(x=>[ "",x.file,x.items.length,x.items.map(compact).join(", "),x.sha256,""].join("|"))].join("\n"));
console.log({items:rows.length,passed:index.passed,receipts:Object.keys(receipts).length,installed:rows.reduce((n,r)=>n+r.files.length,0)});
