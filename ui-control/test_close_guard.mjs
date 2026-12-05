import fs from 'node:fs';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const source = fs.readFileSync(new URL('./close_guard.js', import.meta.url), 'utf8');
const expected = { documentId:'a', url:'https://example.test/editor/', revision:4, savedConfig:{a:1,b:2} };
function run(changes={}, documentId='a', url=expected.url, p=expected) {
  let closed=0;
  const state={ revision:4, unsaved:true, previewingDraft:false, config:{b:2,a:1}, ...changes };
  const context={window:{__zzzMcpDocumentId:documentId,ZzzUiEditorBridge:{getState:()=>state},close:()=>closed++},location:{href:url},payload:p};
  const result=vm.runInNewContext(source+'\ncloseEditorDocument(payload)',context);
  return {result,closed};
}
assert.equal(run().closed,1);
assert.equal(run({revision:5}).closed,0);
assert.equal(run({config:{a:2,b:2}}).closed,0);
assert.equal(run({previewingDraft:true}).closed,0);
assert.equal(run({},'b').closed,0);
assert.equal(run({},'a','https://other.test/').closed,0);
assert.equal(run({},'a',expected.url,{...expected,savedConfig:null}).closed,0);
assert.equal(run({unsaved:false},'a',expected.url,{...expected,savedConfig:null}).closed,1);
console.log('PASS 8 document-close boundary cases');
