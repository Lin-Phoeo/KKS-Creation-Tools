from pathlib import Path
import hashlib, re, os, subprocess, sys, json
here = Path(__file__).resolve().parent
os.chdir(here)
game = Path(os.environ['KKS_GAME_ROOT']).resolve(strict=True)
source = Path(os.environ['RAGDOLL_SOURCE']).resolve(strict=True)
files = {'KKRagdollController':'a7bd16e34bb0ed7b27b8b39c1857e4edccccdbd09f066aa0e64956158f3d2d9f',
'KKRagdollRevampBase':'0184d62c379a952962ac544e1bd4fd60660e06f1e34040657ea93ddecadb7cb9',
'PluginInfo':'ccc95323582321639f8141571030cbab07da4cccdd723a315f6326d040a3d7fc',
'AssemblyInfo':'c86c597fbb065ec869ebaf789ee0d6eab334392ae33d3a1825f2c3df70617f2e'}
def digest(p):
    with p.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()
def read(p): return p.read_text(encoding='utf-8-sig')
def write(p, text): p.write_text(text,encoding='utf-8',newline='\n')
out = Path('src')
out.mkdir(exist_ok=True)
def part(name): return read(Path(name+'.part'))
def span(s, start, end): return s[s.index(start):s.index(end, s.index(start))]
inputs = {}
for name, sha in files.items():
    p = source / ('Properties' if name=='AssemblyInfo' else 'KKRagdollPlugin') / (name+'.cs')
    if digest(p)!=sha: sys.exit('Unexpected original: '+name)
    inputs[str(p)] = sha
    s = read(p)
    if name=='KKRagdollController':
        c = 'using System;\nusing System.Collections;\nusing System.Collections.Generic;\nusing System.Linq;\nusing KKAPI;\nusing KKAPI.Chara;\nusing KKAPI.Studio;\nusing UnityEngine;\nusing UniRx.Triggers;\nusing static KKRagdollPlugin.KKRagdollRevampBase;\n'
        c += span(s,'namespace KKRagdollPlugin;', '\tprivate bool ready').replace('public CharacterJoint joint;', 'public CharacterJoint joint;\n        public Rigidbody body;')
        c += part('Controller') + span(s,'\tprivate void AssignBones()', '\tprivate void Cleanup()')
        c += span(s,'\tprivate void BuildBodies()', '\tprivate void AddHeadCollider()')
        c += '\tprivate void AddHeadCollider()\n\t{\n' + span(s[s.index('private void AddHeadCollider()'):], '\t\tfloat num =', '\tprivate void AddBenisColliders()') + '}\n'
        c = c.replace('bone.anchor.gameObject.AddComponent<Rigidbody>();','bone.body = Create<Rigidbody>(bone.anchor);').replace('.anchor.GetComponent<Rigidbody>()','.body')
        s, n = re.subn(r'([\w.]+)\.gameObject\.AddComponent<(CapsuleCollider|CharacterJoint|BoxCollider|SphereCollider)>\(\)',r'Create<\2>(\1)',c)
        if n != 8: sys.exit('Creation site count '+str(n))
    if name=='KKRagdollRevampBase':
        b = 'using BepInEx;\nusing BepInEx.Configuration;\nusing KKAPI.Chara;\nusing KKAPI.Studio;\nusing KKAPI.Utilities;\nusing Studio;\nusing System.Collections.Generic;\nusing UnityEngine;\nusing Timeline;\nusing System.Xml;\n'
        b += span(s,'namespace KKRagdollPlugin;', '    private bool ragdollUiActive')
        b += span(s,'    public static ConfigEntry', '    const bool k_Attach')
        b += span(s,'    private void Awake()', '        //We ignore') + span(s,'        ActivateRagdoll =', '        CDRotationSpeed =') + '    }\n    void Start() { PopulateTimeline(); }\n'
        b += span(s,'    private void PopulateTimeline()', '    private static KKRagdollController GetController')
        s = '\n'.join(l for l in b.splitlines() if not re.search(r'\b(Explode\w*|RotateinPlace\w*|CDRotationSpeed|AutoIKToggle|CollidersFix)\b',l)) + '\n' + part('Drag')
        labels=json.loads(read(Path('zh-CN.json')))
        groups={'Keyboard Shortcuts':'快捷键','Click and Drag':'鼠标拖动','Debug':'兼容设置'}
        def localize(m):
            before,group,key,tail=m.groups()
            title,desc=labels.pop(key)
            attrs='new ConfigurationManagerAttributes { '
            if attrs not in tail:
                assert tail.endswith('null));')
                tail=tail[:-3]+', '+attrs+'Order = '+('1' if key=='Activate Ragdoll' else '2')+' }));'
            return before+desc+tail.replace(attrs,attrs+'DispName = "'+title+'", Category = "'+groups[group]+'", ')
        s=re.sub(r'(?m)^(.*?Config[.]Bind[(]"([^"]+)", "([^"]+)".*?new ConfigDescription[(]")[^"]*(".*)$',localize,s)
        assert not labels
        s=s.replace('new KeyboardShortcut(KeyCode.F8)','new KeyboardShortcut(KeyCode.F8, KeyCode.LeftShift)').replace('new KeyboardShortcut(KeyCode.F10)','new KeyboardShortcut(KeyCode.F10, KeyCode.LeftShift)')
        s=s.replace('"Toggle Ragdoll"','"布娃娃开关"').replace('parameter.fireRagdoll = (bool)leftValue;', 'if (parameter) parameter.fireRagdoll = (bool)leftValue;').replace('=> parameter.fireRagdoll,','=> parameter && parameter.fireRagdoll,')
    if name=='AssemblyInfo': s=s.replace('Debug','Local candidate 273').replace('AssemblyInformationalVersion("0.5.3")','AssemblyInformationalVersion("0.5.3-local.273")')
    if name!='AssemblyInfo': s=s.replace('namespace KKRagdollPlugin;', 'namespace KKRagdollPlugin\n{')+'\n}\n'
    write(out/p.name, '// 2026-12-16 local revision #273, derived from JusMahBASSCannon 0.5.3\n'+s)
write(Path('LICENSE'),read(source/'LICENSE'))
managed = game/'CharaStudio_Data/Managed'
refs = [managed/(n+'.dll') for n in 'mscorlib netstandard System System.Core System.Xml Assembly-CSharp Assembly-CSharp-firstpass UniRx UnityEngine UnityEngine.CoreModule UnityEngine.AnimationModule UnityEngine.PhysicsModule UnityEngine.InputLegacyModule UnityEngine.UI'.split()]
refs += [game/'BepInEx'/(n+'.dll') for n in 'core/BepInEx plugins/KKSAPI plugins/Timeline plugins/KKS_BepisPlugins/KKS_ExtensibleSaveFormat'.split()]
csc=Path(os.environ['RAGDOLL_CSC']).resolve(strict=True)
dll = Path('KKSRagdollRevamp.dll')
args = [str(csc),'/noconfig','/nostdlib','/target:library','/define:KKS','/langversion:latest','/optimize+','/deterministic','/parallel-','/utf8output','/warnaserror+','/out:'+str(dll)] + ['/r:'+str(r) for r in refs] + [str(p) for p in [out/(name+'.cs') for name in sorted(files)]]
env = dict(os.environ,TEMP=str(here),TMP=str(here))
proc=subprocess.run(args,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
log=proc.stdout.decode('utf-8-sig',errors='replace')
write(Path('build.log'),log+'exit='+str(proc.returncode)+'\n')
print(log)
if proc.returncode: sys.exit(proc.returncode)
for p in refs+[csc,source/'LICENSE']:
    inputs[str(p)]=digest(p)
write(Path('inputs.json'),json.dumps(inputs,indent=2))
print(digest(dll))
