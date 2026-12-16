$ErrorActionPreference='Stop'
$controller = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src/KKRagdollController.cs'))
$plugin = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src/KKRagdollRevampBase.cs'))
function Get-MethodText([string] $body, [string] $start) {
    $i=$body.IndexOf($start,[StringComparison]::Ordinal)
    if($i -lt 0){throw $start}
    $end=$body.IndexOf('{',$i)
    $semicolon=$body.IndexOf(';',$i)
    if($semicolon -ge 0 -and $semicolon -lt $end){return $body.Substring($i,$semicolon-$i+1)}
    $depth=0
    for(;$end -lt $body.Length;$end++){
        if($body[$end] -eq '{'){$depth++}
        if($body[$end] -eq '}'){$depth--;if(!$depth){return $body.Substring($i,$end-$i+1)}}
    }
    throw $start
}
$members=foreach($m in 'public bool fireRagdoll','protected override void OnReload','void OnDisable()','protected override void OnDestroy','void Pause(Behaviour','internal void Cleanup()'){Get-MethodText $controller $m}
$drag=foreach($m in 'void EndDrag()','void OnApplicationFocus(bool focus)','internal static void CancelDrag','internal static void Attempt'){Get-MethodText $plugin $m}
$code=@'
using System;
using System.Collections.Generic;
using static OwnerReplay;
public class Component {public bool dead; public static implicit operator bool(Component c)=>c!=null&&!c.dead;}
public class Rigidbody:Component {public float drag, angularDrag; public bool isKinematic;}
public class Collider:Component {public bool enabled=true;}
public class Behaviour:Component {public bool enabled=true;}
public class Joint:Component {public Rigidbody connectedBody;}
public class Base:Behaviour {
    public bool destroyed;
    public enum GameMode{Studio}
    protected virtual void OnReload(GameMode mode){}
    protected virtual void OnDestroy(){destroyed=true;}
}
public class Transform {public Transform Find(string s)=>this;}
public class Time {public static float time=1;}
public class Debug {public static void LogException(Exception e){throw e;}}
public class KKRagdollController:Base {
    enum Phase {Idle,Pending,Active}
    Phase phase;
    float due;
    Transform rig,transform=new Transform();
    public int rigChecks;
    void CheckRig(){rigChecks++;}
    void Reject(Exception e){throw e;}
    bool stopping,rejected;
    bool isActiveAndEnabled=>true;
    public List<Component> owned=new List<Component>();
    public List<Behaviour> paused=new List<Behaviour>();
    public object bones,rootBone;
    public void Suspend(Behaviour b){Pause(b);}
    public void Reload(){OnReload(GameMode.Studio);}
    public void Disable(){OnDisable();}
    public void Delete(){OnDestroy();}
    /*CONTROLLER*/
}
public class OwnerReplay:Component {
    public static HashSet<KKRagdollController> Pending=new HashSet<KKRagdollController>();
    static OwnerReplay instance=new OwnerReplay();
    public static bool Available=>true;
    Behaviour locked;
    Rigidbody target;
    Component handle;
    KKRagdollController dragOwner;
    Joint spring;
    public object view;
    float dragSet=11,angularSet=12,dragBefore=4,angularBefore=5;
    static List<Component> removed=new List<Component>();
    public static void Destroy(Component c){removed.Add(c);c.dead=true;}
    /*DRAG*/
    public static int Run(){
        int checks=0;
        void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        var d=instance;var c=new KKRagdollController();var other=new KKRagdollController();
        c.Reload();c.Reload();Check(c.rigChecks==0 && !c.fireRagdoll && Pending.Count==0,"idle reload");
        c.fireRagdoll=true;c.fireRagdoll=true;other.fireRagdoll=true;
        Check(c.rigChecks==1 && Pending.Count==2,"duplicate requests");
        var preOff=new Behaviour{enabled=false};var preOn=new Behaviour();c.Suspend(preOff);c.Suspend(preOn);
        var foreign=new Collider();other.owned.Add(foreign);
        var col=new Collider();var body=new Rigidbody{drag=11,angularDrag=12};var j=new Joint();c.owned.AddRange(new Component[]{col,body,j});
        var cam=new Behaviour{enabled=false};var go=new Component();var spring=new Joint{connectedBody=body};
        d.target=body;d.handle=go;d.dragOwner=c;d.spring=spring;d.locked=cam;
        c.Reload();Check(!c.fireRagdoll && other.fireRagdoll && Pending.Count==1,"per character");
        Check(!foreign.dead && !removed.Contains(foreign) && foreign.enabled,"foreign component");
        Check(col.dead && !col.enabled && body.dead && body.isKinematic && j.dead && removed.IndexOf(j)<removed.IndexOf(body),"owned cleanup");
        Check(!preOff.enabled && preOn.enabled && c.paused.Count==0,"initial disabled state");
        Check(cam.enabled && go.dead && spring.connectedBody==null && body.drag==4 && body.angularDrag==5,"interrupted drag");
        var saved=removed.Count;c.Disable();c.Delete();Check(c.destroyed && removed.Count==saved,"idempotent exit");
        var external=new Rigidbody{drag=77,angularDrag=12};d.target=external;d.OnApplicationFocus(false);
        Check(external.drag==77 && external.angularDrag==5,"later writer");
        other.Disable();Check(foreign.dead && Pending.Count==0,"second owner");return checks;
    }
}
'@
$code=$code.Replace('/*CONTROLLER*/',($members -join [Environment]::NewLine)).Replace('/*DRAG*/',($drag -join [Environment]::NewLine))
Add-Type -TypeDefinition $code -ErrorAction Stop
$count=[OwnerReplay]::Run()
$receipt=[ordered]@{checks=$count; scope='Extracted candidate C# methods with synthetic Unity objects. No game runtime.';studio=$false; controller=(Get-FileHash (Join-Path $PSScriptRoot 'src/KKRagdollController.cs')).Hash; drag=(Get-FileHash (Join-Path $PSScriptRoot 'src/KKRagdollRevampBase.cs')).Hash}
$receipt|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'cleanup-test.json') -Encoding utf8
Write-Output "Passed $count isolation and cleanup checks"
