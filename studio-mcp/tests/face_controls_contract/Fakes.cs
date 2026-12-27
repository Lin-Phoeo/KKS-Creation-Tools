using Newtonsoft.Json.Linq;

// Offline boundary doubles. No rendering, game files or native serialization.
namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; } }
    public class Transform { public Vector3 position; }
}
public static class ChaListDefine { public enum CategoryNo { cha_eyeset } }
namespace Studio
{
    public class ListCtrl { public Dictionary<int, object> GetCategoryInfo(ChaListDefine.CategoryNo _) => new() { [0]=new(), [7]=new(), [103]=new() }; }
    public class ShapeCtrl { public int Count=4; public float FixedRate; public int GetMaxPtn()=>Count; }
    public class Status { public float eyesOpenMax=1; }
    public class EyeLook { public UnityEngine.Transform target; }
    public class Character
    {
        public bool loadEnd=true, blink=true;
        public int brow, eye, mouth, eyeMode=1, neckMode=3, writes;
        public ShapeCtrl eyebrowCtrl=new(), mouthCtrl=new();
        public ListCtrl lstCtrl=new(); public Status fileStatus=new(); public EyeLook eyeLookCtrl=new();
        public int GetEyebrowPtn()=>brow; public int GetEyesPtn()=>eye; public int GetMouthPtn()=>mouth;
        public bool GetEyesBlinkFlag()=>blink; public int GetLookEyesPtn()=>eyeMode; public int GetLookNeckPtn()=>neckMode;
        public void ChangeEyebrowPtn(int n,bool b){brow=n;writes++;}
        public void ChangeEyesPtn(int n,bool b){eye=n;writes++;}
        public void ChangeMouthPtn(int n,bool b){mouth=n;writes++;}
    }
    public class Amount { public UnityEngine.Vector3 pos; }
    public class TargetInfo { public Amount changeAmount=new(); }
    public class Guide
    {
        public Amount changeAmount; public int WorldCalls;
        public void SetWorldPos(UnityEngine.Vector3 p){ WorldCalls++; changeAmount.pos=new(p.x-10,p.y,p.z); }
    }
    public class Look { public Guide guideObject=new(); public UnityEngine.Transform target=new(); public bool active; }
    public class Info { public float mouthOpen; public bool lipSync=true,enableFK,enableIK; public TargetInfo lookAtTarget=new(); }
    public class ObjectInfo { public int dicKey=7; }
    public class OCIChar
    {
        public Character charInfo=new(); public ObjectInfo objectInfo=new(); public Info oiCharInfo=new(); public Look lookAtInfo=new();
        public OCIChar(){lookAtInfo.guideObject.changeAmount=oiCharInfo.lookAtTarget.changeAmount;}
        public void ChangeEyesOpen(float n){charInfo.fileStatus.eyesOpenMax=n;charInfo.writes++;}
        public void ChangeBlink(bool b){charInfo.blink=b;charInfo.writes++;}
        public void ChangeMouthOpen(float n){oiCharInfo.mouthOpen=n;charInfo.mouthCtrl.FixedRate=n;charInfo.writes++;}
        public void ChangeLipSync(bool b){oiCharInfo.lipSync=b;charInfo.writes++;}
        public void ChangeLookEyesPtn(int n){charInfo.eyeMode=n;lookAtInfo.active=n==4;charInfo.eyeLookCtrl.target=n==4?lookAtInfo.target:null;charInfo.writes++;}
        public void ChangeLookNeckPtn(int n){charInfo.neckMode=n;charInfo.writes++;}
    }
}
namespace StudioMcp.Bridge
{
    internal static class SceneCommands
    {
        internal static float Number(JToken v) { if(v==null || v.Type!=JTokenType.Float && v.Type!=JTokenType.Integer)throw new ArgumentException(); var x=(float)v; if(float.IsNaN(x)||float.IsInfinity(x))throw new ArgumentException(); return x; }
        internal static UnityEngine.Vector3 Vector(JToken v){if(v is not JArray a||a.Count!=3)throw new ArgumentException();return new(Number(a[0]),Number(a[1]),Number(a[2]));}
        internal static JArray Json(UnityEngine.Vector3 v)=>new(v.x,v.y,v.z);
    }
}
namespace ModelContextProtocol.Server
{
    public class McpServerToolTypeAttribute:Attribute { }
    public class McpServerToolAttribute:Attribute { }
}
namespace StudioMcp.Host
{
    public class BridgeClient
    {
        public string Method; public System.Text.Json.Nodes.JsonObject Args;
        public Task<System.Text.Json.Nodes.JsonObject> Call(string m,System.Text.Json.Nodes.JsonObject a){Method=m;Args=a;return Task.FromResult(new System.Text.Json.Nodes.JsonObject());}
    }
    public static class StudioTools
    {
        internal static System.Text.Json.Nodes.JsonObject Args(object v)=>System.Text.Json.JsonSerializer.SerializeToNode(v,new System.Text.Json.JsonSerializerOptions{DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull}).AsObject();
    }
}
