$ErrorActionPreference='Stop'
$path=Join-Path $PSScriptRoot 'GuideVisibility.cs'
$src=[IO.File]::ReadAllText($path)
$start=$src.IndexOf('        static bool Wire(')
if ($start -lt 0) { throw 'Missing candidate methods' }
$cases=@'
using System;
using System.Collections.Generic;
namespace StudioTools {
 public class Material {
   public Shader shader;public Color color;public bool present=true;
   public Material(string n,float a=1){shader=new Shader {name=n};color=new Color{a=a};}
   public static implicit operator bool(Material m)=>m!=null;
   public bool HasProperty(int id)=>present;
   public Color GetColor(int id)=>color;
 }
 public class Shader {public string name;public static implicit operator bool(Shader s)=>s!=null; public static int PropertyToID(string s)=>1;}
 public struct Color {public float a;public static bool operator ==(Color x,Color y)=>x.a==y.a; public static bool operator !=(Color x,Color y)=>x.a!=y.a;public override int GetHashCode()=>a.GetHashCode();public override bool Equals(object o)=>o is Color c && this==c;}
 public class MaterialPropertyBlock {
   public Color color;public float token;
   public void Clear(){color=default;token=0;}
   public Color GetColor(int k)=>color;public void SetColor(int k,Color c){color=c;}
   public float GetFloat(int k)=>token;public void SetFloat(int k,float v){token=v;}
 }
 public class MeshRenderer {
   public bool enabled=true, destroyed;public Material[] ms;public Dictionary<int,MaterialPropertyBlock> map=new Dictionary<int,MaterialPropertyBlock>();
   public MeshRenderer(params Material[] m){ms=m;}
   public static implicit operator bool(MeshRenderer r)=>r!=null && !r.destroyed;
   public void GetSharedMaterials(List<Material> s)=>s.AddRange(ms);
   public bool HasPropertyBlock()=>map.Count!=0;
   public void SetPropertyBlock(MaterialPropertyBlock b,int i){if(b==null)map.Remove(i);else map[i]=new MaterialPropertyBlock{color=b.color,token=b.token};}
   public void GetPropertyBlock(MaterialPropertyBlock b,int i){if(map.TryGetValue(i,out var existing)){b.color=existing.color;b.token=existing.token;}}
 }
 public class GameObject {public List<MeshRenderer> meshes=new List<MeshRenderer>(); public void GetComponentsInChildren<T>(bool inactive,List<MeshRenderer> list){list.Clear();list.AddRange(meshes);}}
 public class Config {public string Value; public Config(string s){Value=s;}}
 public static class Logger {public static void LogMessage(string s){} public static void LogWarning(string s){throw new Exception(s);}}
 public class GuideVisibility {
  Config projector=new Config("xukmi/Effects/Projector"),wire=new Config("Wireframe-Transparent"),color=new Config("_WireColor");
  struct Hidden {public MeshRenderer Renderer; public int Index,ColorId; public Color Mask;}
  List<Hidden> hidden=new List<Hidden>(); List<Material> slots=new List<Material>(); List<MeshRenderer> renderers=new List<MeshRenderer>();
  MaterialPropertyBlock block=new MaterialPropertyBlock(); int owner=2;
  public int Execute(){
   int checks=0;
   void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
   var root=new GameObject();var p=new Material("xukmi/Effects/ProjectorAdd");var w=new Material("SuperSystems/Wireframe-Transparent",0.35f);
   var v=new Material("SuperSystems/Wireframe-Transparent-Culled",0.72f);var zero=new Material(w.shader.name,0f);
   var normal=new MeshRenderer(p,w,null,v,zero);var other=new MeshRenderer(w);var busy=new MeshRenderer(p,w);busy.map[1]=new MaterialPropertyBlock {token=81};
   var bad=new MeshRenderer(null,p,new Material(w.shader.name){present=false});var stale=new MeshRenderer(p,v);
   root.meshes.AddRange(new[]{normal,other,busy,bad,stale});Hide(root);
   Check(normal.map.Count==2 && normal.map[1].color.a==0 && normal.map[3].color.a==0,"slots");
   Check(other.map.Count==0 && w.color.a==.35f,"unrelated shared material");Check(v.color.a==.72f && !normal.map.ContainsKey(4),"preserve alpha");
   Check(busy.map[1].token==81 && bad.map.Count==0,"foreign or invalid slot");
   normal.map[3]=new MaterialPropertyBlock{token=99}; stale.destroyed=true;w.color.a=.53f; Restore();
   Check(normal.map.Count==1 && normal.map[3].token==99,"new writer");Check(w.color.a==.53f && !normal.map.ContainsKey(1),"later material edits");
   Check(hidden.Count==0 && busy.map[1].token==81,"cleanup");Restore();Check(normal.map[3].token==99,"idempotent");
   return checks;
  }
'@
Add-Type -TypeDefinition ($cases+[Environment]::NewLine+$src.Substring($start))
$n=[StudioTools.GuideVisibility]::new().Execute()
$proof=[ordered]@{scope='Synthetic renderer and property blocks with candidate Wire, Hide and Restore source methods';checks=$n;studio=$false;sha256=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant();candidate=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'KKS.ProjectorGuideVisibility.dll')).Hash.ToLowerInvariant()}
$proof | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath (Join-Path $PSScriptRoot 'offline.json')
$proof | ConvertTo-Json
