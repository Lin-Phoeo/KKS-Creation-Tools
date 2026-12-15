const fs=require('node:fs'),p=require('node:path'),a=require('node:assert/strict'),h=require('node:crypto');
const ledger=require('./ledger.json'),ev=require('./evidence.json'),src=require('./source-index.json');
a.equal(ledger.rows.length,338);a.equal(new Set(ledger.rows.map(r=>r.id)).size,338);
a.equal(ledger.passed,ledger.rows.filter(r=>r.decision==='通过').length);
a(ledger.rows.filter(r=>r.lane==='batch').length<=10);
ledger.rows.forEach((r,i)=>{
 a.equal(r.n,i+1);
 if(r.decision==='通过')a(r.files.length&&r.proof.length);
 for(const path of r.proof)a(/^[a-f0-9]{64}$/.test(ev[path])&&path.startsWith('records/'));
 for(const file of r.files)a(/^[a-f0-9]{64}$/.test(file.sha256));
});
for(const row of src){
 const bytes=fs.readFileSync(p.join(__dirname,row.retained));
 a.equal(h.createHash('sha256').update(bytes).digest('hex'),row.retainedSHA,row.retained);
}
console.log(ledger.rows.length,ledger.passed,Object.keys(ev).length,src.length);
const links=new Map();
for(const r of ledger.rows)for(const f of r.files){
 const list=links.get(f.file)||[];
 list.push(String(r.n).padStart(3,'0'));
 links.set(f.file,list);
}
const impact=fs.readFileSync(p.join(__dirname,'SHARED.md'),'utf8');
for(const [file,ids] of links)if(ids.length>1)a(impact.includes('|'+file+'|'+ids.length+'|'+ids.join(', ')+'|'));
