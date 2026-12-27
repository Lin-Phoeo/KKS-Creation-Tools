from pathlib import Path
import shutil, os, subprocess, sys, tempfile, json, hashlib
here=Path(__file__).resolve().parent
src=Path(sys.argv[1]).resolve(strict=True)
seven=Path(sys.argv[2]).resolve(strict=True)
patch=here/'KKAFIO-v2.0.1.patch'
meta=json.loads((here/'receipt.json').read_bytes())
sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
assert sha(patch)==meta['patch_sha256']
for f,h in meta['source_sha256_before_equals_after'].items():assert sha(src/f)==h
with tempfile.TemporaryDirectory(prefix='kks20-') as folder:
    temp=Path(folder);project=temp/'source';game=temp/'测试 KKS'; out=temp/'备份'; restore=temp/'恢复'
    for f in [*meta['source_sha256_before_equals_after'],'utils/config.py','utils/constants.py','utils/special_tasks.py']:
        (project/f).parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src/f,project/f)
    def apply(*args):subprocess.run(['git','-c','core.autocrlf=false','apply','--whitespace=nowarn',*args,str(patch)],cwd=project,check=True)
    apply('--check');apply()
    (project/'utils/logger.py').write_text('import logging'+chr(10)+'logger=logging.getLogger("test")'+chr(10)+'logger.disabled=True','utf8')
    for d in ('UserData/chara/male','UserData/chara/female','UserData/coordinate','UserData/Overlays','BepInEx/config','mods/Sideloader Modpack','mods/测试'):(game/d).mkdir(parents=True,exist_ok=True)
    samples={'UserData/chara/male/测试.png':b'male','UserData/chara/female/测试.png':b'female','UserData/coordinate/日常 1.png':b'coordinate','BepInEx/config/配置.cfg':b'fixture','mods/测试/cloth.zipmod':b'mod'}
    for f,data in samples.items():(game/f).write_bytes(data)
    (game/'mods/Sideloader Modpack/ignored.zipmod').write_bytes(b'excluded')
    out.mkdir(); config=temp/'config.json'
    config.write_text(json.dumps({'instances':[{'name':'fixture','globalOptionValues':{'GamePath':{'type':'folder','path':str(game)},'GameType':{'type':'select','caseName':'KoikatsuSunshine'}},'tasks':[]}]}),'utf8')
    env=dict(os.environ,APPDATA=str(temp/'appdata'),PYTHONDONTWRITEBYTECODE='1',PYTHONUTF8='1')
    entry=project/'run.py'; entry.write_text('import runpy,sys'+chr(10)+'from utils.file_manager import FileManager'+chr(10)+'FileManager._path_to_7zip=sys.argv.pop(1)'+chr(10)+'runpy.run_path("kkafio_cli.py",run_name="__main__")','utf8')
    def cli(*args):
        return subprocess.run([sys.executable,'-B','-X','utf8',str(entry),str(seven),'--config',str(config),*args],env=env,cwd=project,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=20)
    opts=['create-backup','--output',str(out),'--filename','独立 恢复','--mods','--userdata','--bepinex']
    result=cli(*opts)
    if result.returncode:raise RuntimeError(result.stdout.decode('utf8','replace')[-480:]+((project/'traceback.log').read_text('utf8',errors='replace')[-540:] if (project/'traceback.log').exists() else ''))
    archive=out/'独立 恢复.7z';original=sha(archive)
    subprocess.run([str(seven),'x',str(archive),'-o'+str(restore),'-y'],check=True,stdout=subprocess.PIPE,timeout=20)
    restored={f.relative_to(restore).as_posix():f.read_bytes() for f in restore.rglob('*') if f.is_file()}
    assert restored==samples, list(restored)
    collision=cli(*opts);assert collision.returncode==1 and sha(archive)==original
    uninstall=cli('uninstall-contents','--input',str(restore));assert uninstall.returncode==1 and '已禁用按同名卸载' in uninstall.stdout.decode('utf8','replace')
    assert all((game/f).read_bytes()==data for f,data in samples.items())
    apply('-R','--check'); apply('-R')
    assert all(sha(project/f)==h==sha(src/f) for f,h in meta['source_sha256_before_equals_after'].items())
    proof=dict(source='KKAFIO v2.0.1',mode='patched CLI, test-only logger and explicit archiver location, synthetic KKS directory, no packaged EXE',sha256_7z=sha(seven),patch=sha(patch),restoredFiles=len(restored),exactBytesAndPaths=True,modpackExcluded=True,archiveCollisionRefused=True,uninstallRefused=True,patchReversible=True,studioStarted=False)
    (here/'roundtrip.json').write_text(json.dumps(proof,indent=2)+chr(10),'utf8');print(proof)
