"""Typed control of the existing ZZZ editor bridge through the user's CDP driver."""
from __future__ import annotations

import base64
from contextlib import contextmanager
from datetime import datetime, timezone
import hashlib
import json
import math
import os
from pathlib import Path
import re
import struct
import subprocess
import time
from urllib.parse import urlsplit
import uuid

DEFAULT_URL = 'https://kks-arcane.top/zzz-ui/editor/'
SCOPES = {'dialogue', 'time', 'layout', 'audio'}
ID = re.compile(r'^[A-Za-z0-9_-]{1,80}$')


class ControlError(RuntimeError):
    pass


def encoded(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False)


def digest(value):
    return hashlib.sha256(encoded(value).encode('utf-8')).hexdigest()


def need(condition, message):
    if not condition:
        raise ControlError(message)


def write_json(path, value):
    temporary = path.with_name(path.name + '.' + uuid.uuid4().hex + '.tmp')
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + '\n', encoding='utf-8')
    os.replace(temporary, path)


class EditorControl:
    def __init__(self, data_root=None, driver=None, allowed_urls=None):
        self.root = Path(data_root or os.environ.get('ZZZ_UI_DATA_ROOT') or Path(__file__).parent / 'local-data').resolve()
        self.driver = Path(driver or os.environ.get('ZZZ_UI_CDP_DRIVER') or Path.home() / '.agents/tools/cdp.mjs')
        self.allowed_urls = allowed_urls or json.loads(os.environ.get('ZZZ_UI_ALLOWED_URLS', json.dumps([DEFAULT_URL])))
        self.port = int(os.environ.get('CDP_PORT', '9223'))
        self.node = os.environ.get('ZZZ_UI_NODE', 'node')
        for folder in ('sessions', 'receipts', 'exports'):
            (self.root / folder).mkdir(parents=True, exist_ok=True)

    def allowed(self, url):
        actual = urlsplit(url)
        return any((actual.scheme, actual.netloc, actual.path) ==
                   (urlsplit(value).scheme, urlsplit(value).netloc, urlsplit(value).path)
                   for value in self.allowed_urls) and not actual.username and not actual.password

    def driver_call(self, *args):
        need(self.driver.is_file(), 'CDP driver missing; set ZZZ_UI_CDP_DRIVER.')
        result = subprocess.run([self.node, str(self.driver), *args], capture_output=True,
                                text=True, encoding='utf-8', timeout=30)
        need(result.returncode == 0, (result.stderr or result.stdout)[-1200:])
        try:
            return json.loads(result.stdout)
        except ValueError as exc:
            raise ControlError('CDP returned an invalid response.') from exc

    def targets(self):
        return [target for target in self.driver_call('list', '--json', 'true') if self.allowed(target['url'])]

    def evaluate(self, target, expression):
        wrapper = Path(__file__).with_name('cdp_stdin.mjs')
        result = subprocess.run([self.node, str(wrapper), str(self.driver), target], input=expression,
                                capture_output=True, text=True, encoding='utf-8', timeout=30)
        need(result.returncode == 0, (result.stderr or result.stdout)[-1200:])
        try:
            return json.loads(result.stdout)
        except ValueError as exc:
            raise ControlError('CDP returned an invalid response.') from exc

    def attach(self, target_id=None, new_tab=False, url=DEFAULT_URL):
        need(isinstance(new_tab, bool), 'new_tab must be a boolean.')
        need(not (new_tab and target_id), 'Select an existing tab or create one, not both.')
        if new_tab:
            need(self.allowed(url), 'Editor URL is not in the exact allowlist.')
            target = self.driver_call('newtab', url, '--json', 'true')
            target_id = target['id']
        else:
            candidates = self.targets()
            if target_id:
                candidates = [target for target in candidates if target['id'] == target_id]
            need(len(candidates) == 1, 'Select one exact target_id from editor_list; multiple/zero tabs found.')
            target_id = candidates[0]['id']
        # Tag the document, not only the tab: a reload invalidates the session.
        expression = """(async()=>{
          for(let n=0;n<100 && !window.ZzzUiEditorBridge;n++) await new Promise(r=>setTimeout(r,100));
          const b=window.ZzzUiEditorBridge;
          if(!b) return {ok:false,error:'Editor bridge is not ready'};
          const c=b.getCapabilities();
          if(c.protocol!=='zzz-ui-ai/1') return {ok:false,error:'Unsupported editor protocol'};
          window.__zzzMcpDocumentId ||= crypto.randomUUID();
          return {ok:true,documentId:window.__zzzMcpDocumentId,url:location.href,
                  webdriver:navigator.webdriver,capabilities:c,state:b.getState()};
        })()"""
        ownership = self.root / 'sessions' / ('opening-' + target_id + '.json')
        if new_tab:
            write_json(ownership, {'target_id': target_id, 'url': url, 'status': 'opening'})
        try:
            for attempt in range(3):
                try:
                    observed = self.evaluate(target_id, expression)
                    break
                except ControlError as exc:
                    if attempt == 2 or 'Execution context was destroyed' not in str(exc):
                        raise
                    time.sleep(0.3)
            need(observed.get('ok'), observed.get('error', 'Attach failed.'))
            need(self.allowed(observed['url']), 'Editor navigated outside the allowlist.')
            need(observed['webdriver'] is False, 'Use the existing normal Chrome on CDP 9223.')
        except Exception as exc:
            if new_tab:
                write_json(ownership, {'target_id': target_id, 'url': url, 'status': 'attach_failed',
                                      'error': str(exc), 'closed': False,
                                      'reason': 'Unknown document state retained; inspect this exact target before cleanup.'})
            raise
        session_id = uuid.uuid4().hex
        session = {'session_id': session_id, 'target_id': target_id,
                   'document_id': observed['documentId'], 'owned_tab': new_tab,
                   'url': observed['url'], 'created_at': datetime.now(timezone.utc).isoformat()}
        write_json(self.root / 'sessions' / (session_id + '.json'), session)
        if new_tab:
            write_json(ownership, {'target_id': target_id, 'status': 'attached', 'session_id': session_id})
        return {'session_id': session_id, 'target_id': target_id, 'owned_tab': new_tab, 'adapter_version': '1.0.1',
                'capabilities': observed['capabilities'], 'state': observed['state']}

    def session(self, session_id):
        need(isinstance(session_id, str) and ID.fullmatch(session_id), 'Invalid session_id.')
        path = self.root / 'sessions' / (session_id + '.json')
        need(path.is_file(), 'Unknown session; attach again.')
        value = json.loads(path.read_text(encoding='utf-8'))
        need(not value.get('closed'), 'Session is closed.')
        return value

    def call(self, session_id, method, arguments=None, expected_revision=None):
        session = self.session(session_id)
        need(any(t['id'] == session['target_id'] for t in self.targets()), 'Target closed or navigated; attach again.')
        payload = {'documentId': session['document_id'], 'method': method,
                   'args': arguments or {}, 'revision': expected_revision}
        expression = """(async(p)=>{
          const b=window.ZzzUiEditorBridge;
          if(!b || window.__zzzMcpDocumentId!==p.documentId)
            return {ok:false,error:'Document changed; attach again'};
          const before=b.getState();
          if(p.revision!==null && before.revision!==p.revision)
            return {ok:false,error:'Revision changed; read state again',actualRevision:before.revision};
          let result;
          if(p.method==='state') result=before;
          else if(['validateProposal','previewProposal','applyProposal'].includes(p.method))
            result=b[p.method](p.args.proposal,{authorizedScopes:p.args.scopes});
          else if(['undo','redo','cancelPreview'].includes(p.method)) result=b[p.method]();
          else if(p.method==='scopes') {
            b.cancelPreview();
            document.querySelectorAll('.ai-scope-cb').forEach(e=>{
              e.checked=p.args.scopes.includes(e.value);e.dispatchEvent(new Event('change',{bubbles:true}));
            });result={ok:true,scopes:b.getState().userAuthorizedScopes};
          } else if(p.method==='seek') {
            const s=document.getElementById('scrubber');
            if(p.args.time<0 || p.args.time>before.config.meta.durationSec)
              return {ok:false,error:'Time exceeds committed duration'};
            const play=document.getElementById('playBtn');
            if(play && /暂停/.test(play.textContent)) play.click();
            s.value=String(p.args.time);s.dispatchEvent(new Event('input',{bubbles:true}));
            await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)));
            const actual=b.getState().currentTime;
            result={ok:true,requestedTime:p.args.time,time:actual,
                    frame:Math.round(actual*before.config.meta.fps),fps:before.config.meta.fps};
          } else if(p.method==='png') {
            await document.fonts.ready;
            const original=HTMLAnchorElement.prototype.click;let image=null;
            try {
              HTMLAnchorElement.prototype.click=function(){
                if(this.download && this.href.startsWith('data:image/png;base64,')) image=this.href;
                else return original.call(this);
              };
              document.getElementById('exportPngBtn').click();
            } finally {HTMLAnchorElement.prototype.click=original;}
            if(!image) return {ok:false,error:document.getElementById('exportStatus').textContent};
            result={ok:true,image};
          } else return {ok:false,error:'Unknown method'};
          return {ok:true,result,state:b.getState()};
        })(PAYLOAD)""".replace('PAYLOAD', encoded(payload))
        result = self.evaluate(session['target_id'], expression)
        need(result.get('ok'), result.get('error', 'Editor call failed.'))
        return result

    @contextmanager
    def lock(self):
        path = self.root / 'write.lock'
        try:
            fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
        except FileExistsError as exc:
            raise ControlError('Another write is active. Inspect receipt/state before retrying.') from exc
        try:
            os.write(fd, encoded({'pid': os.getpid(), 'time': time.time()}).encode())
            os.close(fd)
            yield
        finally:
            path.unlink(missing_ok=True)

    def mutate(self, session_id, request_id, method, arguments, expected_revision):
        need(isinstance(request_id, str) and ID.fullmatch(request_id), 'request_id must be 1-80 ASCII letters/digits/_/-.')
        need(type(expected_revision) is int and expected_revision >= 0, 'expected_revision must be a nonnegative integer.')
        fingerprint = digest([session_id, method, arguments, expected_revision])
        path = self.root / 'receipts' / (request_id + '.json')
        with self.lock():
            if path.exists():
                receipt = json.loads(path.read_text(encoding='utf-8'))
                need(receipt['fingerprint'] == fingerprint, 'request_id already used for a different request.')
                need(receipt['status'] == 'completed', 'Previous outcome uncertain/rejected; inspect receipt and editor state. Do not repeat.')
                return {**receipt['response'], 'replayed': True}
            receipt = {'request_id': request_id, 'fingerprint': fingerprint, 'session_id': session_id,
                       'method': method, 'status': 'pending', 'created_at': datetime.now(timezone.utc).isoformat()}
            write_json(path, receipt)
            try:
                response = self.call(session_id, method, arguments, expected_revision)
            except Exception as exc:
                receipt.update(status='uncertain', error=str(exc))
                write_json(path, receipt)
                raise
            receipt.update(status='completed', response=response)
            write_json(path, receipt)
            return {**response, 'request_id': request_id, 'replayed': False}

    def state(self, session_id):
        return self.call(session_id, 'state')['state']

    def proposal(self, session_id, proposal, action='validate', scopes=None, request_id=None):
        need(action in ('validate', 'preview', 'apply'), 'Unknown proposal action.')
        need(isinstance(proposal, dict), 'proposal must be a JSON object.')
        allowed = proposal.get('allowedScopes', ['dialogue', 'time']) if scopes is None else scopes
        need(isinstance(allowed, list) and all(isinstance(s, str) and s in SCOPES for s in allowed), 'Unknown scope.')
        method = action + 'Proposal'
        arguments = {'proposal': proposal, 'scopes': allowed}
        if action == 'validate':
            return self.call(session_id, method, arguments)
        return self.mutate(session_id, request_id, method, arguments, proposal.get('baseRevision'))

    def history(self, session_id, action, expected_revision, request_id):
        need(action in ('undo', 'redo', 'cancelPreview'), 'Unknown history action.')
        return self.mutate(session_id, request_id, action, {}, expected_revision)

    def configure(self, session_id, action, value, expected_revision, request_id):
        if action == 'scopes':
            need(isinstance(value, list) and all(isinstance(s, str) and s in SCOPES for s in value), 'Unknown scope.')
            arguments = {'scopes': value}
        elif action == 'seek':
            need(type(value) in (float, int) and math.isfinite(value) and value >= 0, 'time must be finite and nonnegative.')
            arguments = {'time': value}
        else:
            raise ControlError('Unknown configure action.')
        return self.mutate(session_id, request_id, action, arguments, expected_revision)

    def export(self, session_id, kind='config'):
        need(kind in ('config', 'png'), 'kind must be config or png.')
        with self.lock():
            observed = self.call(session_id, 'png' if kind == 'png' else 'state')
            state = observed['state']
            destination = self.root / 'exports' / (uuid.uuid4().hex + ('.png' if kind == 'png' else '.json'))
            if kind == 'png':
                data = base64.b64decode(observed['result']['image'].split(',', 1)[1], validate=True)
                need(data[:8] == b'\x89PNG\r\n\x1a\n', 'Export was not a PNG.')
                detail = {'dimensions': list(struct.unpack('>II', data[16:24])), 'draft': state['previewingDraft']}
            else:
                data = (json.dumps(state['config'], ensure_ascii=False, indent=2) + '\n').encode('utf-8')
                detail = {'config_hash': digest(state['config'])}
            with destination.open('xb') as stream:
                stream.write(data)
            receipt = {'path': str(destination), 'sha256': hashlib.sha256(data).hexdigest(),
                       'revision': state['revision'], 'time': state['currentTime'], 'kind': kind, **detail}
            write_json(destination.with_suffix(destination.suffix + '.receipt.json'), receipt)
            if kind == 'config':
                session = self.session(session_id)
                session['last_export_config_hash'] = detail['config_hash']
                session['last_export'] = str(destination)
                write_json(self.root / 'sessions' / (session_id + '.json'), session)
            return receipt

    def receipt(self, request_id):
        need(isinstance(request_id, str) and ID.fullmatch(request_id), 'Invalid request_id.')
        path = self.root / 'receipts' / (request_id + '.json')
        need(path.is_file(), 'Receipt not found.')
        return json.loads(path.read_text(encoding='utf-8'))

    def close(self, session_id):
        with self.lock():
            session = self.session(session_id)
            need(session['owned_tab'], 'Only a tab created by this tool may be closed.')
            state = self.state(session_id)
            need(not state['previewingDraft'], 'Apply or cancel the active draft before closing.')
            need(not state['unsaved'] or session.get('last_export_config_hash') == digest(state['config']),
                 'Save current configuration with editor_export(kind=config) before closing.')
            saved = None
            if session.get('last_export'):
                exported = Path(session['last_export'])
                need(exported.is_relative_to(self.root / 'exports') and exported.is_file(), 'Saved export missing.')
                saved = json.loads(exported.read_text(encoding='utf-8'))
                need(digest(saved) == session['last_export_config_hash'], 'Saved export changed; export again.')
            payload = {'documentId': session['document_id'], 'url': session['url'],
                       'revision': state['revision'], 'savedConfig': saved}
            source = Path(__file__).with_name('close_guard.js').read_text(encoding='utf-8')
            try:
                execution = subprocess.run([self.node, str(Path(__file__).with_name('close_cdp.mjs')), session['target_id']],
                                           input=source + '\ncloseEditorDocument(' + encoded(payload) + ')',
                                           capture_output=True, text=True, encoding='utf-8', timeout=20)
                need(execution.returncode == 0, (execution.stderr or execution.stdout)[-1200:])
                response = json.loads(execution.stdout)
                need(response.get('ok'), response.get('error', 'Close refused.'))
            except ControlError:
                if any(t['id'] == session['target_id'] for t in self.driver_call('list', '--json', 'true')):
                    raise
            for attempt in range(5):
                if not any(t['id'] == session['target_id'] for t in self.driver_call('list', '--json', 'true')):
                    break
                time.sleep(0.1)
            else:
                raise ControlError('Browser did not allow document-close; tab retained. Close this owned tab manually.')
            session['closed'] = True
            write_json(self.root / 'sessions' / (session_id + '.json'), session)
            return {'closed': True, 'target_id': session['target_id'], 'saved_config': session.get('last_export')}
