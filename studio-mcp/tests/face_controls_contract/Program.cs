using Newtonsoft.Json.Linq;
using StudioMcp.Bridge;

var passed=0;
void Check(bool b){if(!b)throw new Exception("Contract failed");}
void Refused(Action call){try{call();}catch(ArgumentException){return;}catch(InvalidOperationException){return;}throw new Exception("Invalid write was accepted");}
void Test(string n,Action a){a();passed++;Console.WriteLine("PASS "+n);}
Test("catalog uses actual sparse eye IDs and current morph counts",()=>{
    var c=new Studio.OCIChar();c.charInfo.mouthCtrl.Count=9;var v=CharacterFaceCommands.Catalog(c);
    Check(v["eyePatterns"].Values<int>().SequenceEqual(new[]{0,7,103}) && v["mouthPatterns"].Count()==9);
});
Test("partial face edit preserves all omitted fields",()=>{
    var c=new Studio.OCIChar();CharacterFaceCommands.SetFace(c,new JObject{["mouthOpen"]=.4});
    Check(c.oiCharInfo.mouthOpen==.4f&&c.oiCharInfo.lipSync&&c.charInfo.blink&&c.charInfo.writes==1);
});
Test("false is applied through native blink and lip sync",()=>{
    var c=new Studio.OCIChar();CharacterFaceCommands.SetFace(c,new JObject{["blink"]=false,["lipSync"]=false,["eyesOpen"]=.2});
    Check(!c.charInfo.blink&&!c.oiCharInfo.lipSync&&c.charInfo.fileStatus.eyesOpenMax==.2f);
});
Test("all fields validate before any native call",()=>{
    var c=new Studio.OCIChar();Refused(()=>CharacterFaceCommands.SetFace(c,new JObject{["eyePattern"]=7,["mouthOpen"]=1.1}));Check(c.charInfo.writes==0);
});
foreach(var invalid in new JToken[]{new JValue("false"),new JValue(0),JValue.CreateNull()})
    Test("strict bool refuses "+invalid.Type,()=>{var c=new Studio.OCIChar();Refused(()=>CharacterFaceCommands.SetFace(c,new JObject{["blink"]=invalid}));Check(c.charInfo.writes==0);});
Test("pattern gaps and fractional IDs rejected",()=>{var c=new Studio.OCIChar();foreach(var x in new JToken[]{new JValue(1),new JValue(7.0),new JValue(-1)})Refused(()=>CharacterFaceCommands.SetFace(c,new JObject{["eyePattern"]=x}));Check(c.charInfo.writes==0);});
Test("null, NaN, infinity and out of range openings rejected",()=>{var c=new Studio.OCIChar();foreach(var x in new JToken[]{JValue.CreateNull(),new JValue(double.NaN),new JValue(double.PositiveInfinity),new JValue(-.1)})Refused(()=>CharacterFaceCommands.SetFace(c,new JObject{["mouthOpen"]=x}));Check(c.charInfo.writes==0);});
Test("empty changes and unloaded characters rejected",()=>{var c=new Studio.OCIChar();Refused(()=>CharacterFaceCommands.SetFace(c,new()));c.charInfo.loadEnd=false;Refused(()=>CharacterFaceCommands.SetFace(c,new JObject{["blink"]=false}));Check(c.charInfo.writes==0);});
Test("target requires operative eye mode before any mutation",()=>{var c=new Studio.OCIChar();Refused(()=>CharacterFaceCommands.SetGaze(c,new JObject{["neckMode"]=1,["target"]=new JArray(1,2,3)}));Check(c.charInfo.writes==0);});
Test("local gaze targets use saved guide and native binding",()=>{var c=new Studio.OCIChar();var v=CharacterFaceCommands.SetGaze(c,new JObject{["eyeMode"]=4,["target"]=new JArray(1,2,3)});Check(c.oiCharInfo.lookAtTarget.changeAmount.pos.x==1&&(bool)v["after"]["eyeTargetBound"]);});
Test("world gaze uses native world conversion",()=>{var c=new Studio.OCIChar();CharacterFaceCommands.SetGaze(c,new JObject{["eyeMode"]=4,["target"]=new JArray(12,2,3),["space"]="world"});Check(c.lookAtInfo.guideObject.WorldCalls==1&&c.oiCharInfo.lookAtTarget.changeAmount.pos.x==2);});
Test("detached guide refuses unsafe transient write",()=>{var c=new Studio.OCIChar();c.lookAtInfo.guideObject.changeAmount=new();Refused(()=>CharacterFaceCommands.SetGaze(c,new JObject{["eyeMode"]=4,["target"]=new JArray(1,2,3)}));Check(c.charInfo.writes==0);});
Test("unsupported neck mode rejects mixed request before write",()=>{var c=new Studio.OCIChar();Refused(()=>CharacterFaceCommands.SetGaze(c,new JObject{["eyeMode"]=0,["neckMode"]=2}));Check(c.charInfo.writes==0);});
Test("host keeps false and omits absent controls",()=>{var b=new StudioMcp.Host.BridgeClient();StudioMcp.Host.FaceTools.CharacterFaceSet(b,"s",7,blink:false).GetAwaiter().GetResult();Check(b.Method=="character.face_set"&&!b.Args["blink"].GetValue<bool>()&&!b.Args.ContainsKey("eyePattern"));});
Console.WriteLine($"{passed} passed. Offline adapter contracts; not native rendering/persistence.");
