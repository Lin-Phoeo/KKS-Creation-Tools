using System;
using System.IO;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using BepInEx;
using BepInEx.Bootstrap;
using Studio;
public sealed partial class BatchHarness {
    static readonly Dictionary<int,string> Id10=new Dictionary<int,string>{
        {119,"starstorm.accmover"},
        {134,"starstorm.aaaaaaaaaaaa"},
        {252,"com.joan6694.illusionplugins.moreaccessories"},
        {221,"com.aktymel.advancedaccessoriesmenu"},
        {142,"org.njaecha.plugins.anal"},
        {245,"com.dreamhana.anbl"},
        {260,"org.njaecha.plugins.StudioItemIK"},
        {277,"org.njaecha.plugins.studioitemskeleton"},
        {242,"com.shallty.blendshapecreator"},
        {254,"AniMorph.ABMX"}
    };
    static BaseUnityPlugin Plugin10(int n)=>Chainloader.PluginInfos[Id10[n]].Instance;
    static bool Use10(string id){var list=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(list)||list.Split(',').Contains(id);}
    static Type Type10(int n,string name)=>Plugin10(n).GetType().Assembly.GetTypes().Single(t=>t.Name==name);
    IEnumerator Logic10(){
        var t=Type10(142,"AnalCharaController");var comp=actor.charInfo.GetComponent(t);Require(comp,"Accessory condition controller on actor");
        var set=t.GetMethod("setAccessoryState",All);var flags=actor.charInfo.fileStatus.showAccessory;var old=flags.ToArray();var bad=new List<int>();
        try{
            foreach(int i in new[]{0,flags.Length-1}){
                set.Invoke(comp,new object[]{i,!old[i]});Check(flags[i]!=old[i],"Valid accessory output",i);set.Invoke(comp,new object[]{i,old[i]});
            }
            foreach(int i in new[]{-1,flags.Length,flags.Length+1}){
                try{set.Invoke(comp,new object[]{i,false});}catch(TargetInvocationException e)when(e.InnerException is IndexOutOfRangeException){bad.Add(i);}
            }
            Check(bad.Count==0&&old.SequenceEqual(flags),"Invalid slots ignored without changing valid slots",bad);
        }finally{Array.Copy(old,flags,old.Length);}
        yield break;
    }
    IEnumerator Bone10(){
        var t=Type10(245,"AnblCharaController");var comp=actor.charInfo.GetComponent(t);Require(comp,"Bone condition controller");var coord=actor.charInfo.fileStatus.coordinateType;
        var map=(IDictionary)t.GetField("boneEdits",All).GetValue(comp);var old=map[coord];var et=Type10(245,"BoneEffectEdit");var edit=Activator.CreateInstance(et);var key=(string)et.GetProperty("Id").GetValue(edit,null);
        var list=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(et));list.Add(edit);
        string bone="cf_J_Hand_L",other="cf_J_Hand_R";
        foreach(var f in new Dictionary<string,object>{{"BoneName",bone},{"LinkedBoneName",other},{"IsLinked",true},{"LinkPosition",true}})et.GetProperty(f.Key).SetValue(edit,f.Value,null);
        var data=et.GetProperty("Modifier").GetValue(edit,null);var v=new Vector3(.01f,.02f,0);var pos=data.GetType().GetField("PositionModifier");pos.SetValue(data,v);
        object Get(string b)=>t.GetMethod("GetAggregateModifier",All).Invoke(comp,new object[]{b,coord});
        void On(bool b)=>t.GetMethod("SetBoneEditActive",All).Invoke(comp,new object[]{key,b});
        try{map[coord]=list;Check(Get(bone)==null,"Inactive edit excluded");On(true);
            Check((Vector3)pos.GetValue(Get(bone))==v && (Vector3)pos.GetValue(Get(other))==new Vector3(-v.x,v.y,v.z),"Active ABMX offsets mirror only X on linked bone");On(false);Check(Get(other)==null&&Get(bone)==null,"Disabled modifier released");}
        finally{On(false);if(old==null)map.Remove(coord);else map[coord]=old;}
        yield break;
    }
    IEnumerator Inertia10(){
        var t=Type10(254,"BoneModifier");var ctor=t.GetConstructors(All).First(c=>c.GetParameters().Length==6);var node=new GameObject("Batch10Motion");
        try{var data=Activator.CreateInstance(ctor.GetParameters()[4].ParameterType);var m=ctor.Invoke(new object[]{node.transform,null,null,null,data,false});
            foreach(var k in new[]{"_linearLimitPositive","_linearLimitNegative"})t.GetField(k,All).SetValue(m,Vector3.one);
            Vector3 Step()=>(Vector3)t.GetMethod("GetLinearOffset",All).Invoke(m,new object[]{1f/60,Vector3.zero,0f});
            Check(Step()==Vector3.zero,"Resting offset zero");node.transform.position=new Vector3(.05f,0,0);var v=Step();Check(Mathf.Abs(v.x)>1e-6f&&v.y==0&&v.z==0,"Linear spring responds on displacement axis",v);
            t.GetMethod("ResetSimulation",All).Invoke(m,null);Check(Step()==Vector3.zero,"Simulation reset clears displacement");
        }finally{Destroy(node);}yield break;
    }
    IEnumerator Shape10(){
        var p=Plugin10(242);var t=p.GetType();var first=t.GetField("firstObject",All);var selected=t.GetField("selectedRenderer",All);var oldFirst=first.GetValue(p);var oldSelected=selected.GetValue(null);
        var folder=AddObjectFolder.Add();var go=new GameObject("TestSurface10");go.transform.SetParent(folder.guideObject.transformTarget,false);var skin=go.AddComponent<SkinnedMeshRenderer>();var m=new Mesh{name="Surface10",vertices=new[]{Vector3.zero,Vector3.right,Vector3.up},triangles=new[]{0,1,2}};skin.sharedMesh=m;
        try{
            first.SetValue(p,folder);selected.SetValue(null,skin);var path=Path.Combine(output,"surface.dae");
            string Geo(string id,int height)=>$"<geometry id='{id}' name='{id}'><mesh><source id='positions'><float_array count='9'>0 0 0 1 0 0 0 {height} 0</float_array></source></mesh></geometry>";
            File.WriteAllText(path,"<COLLADA xmlns='http"+"://www.collada.org/2005/11/COLLADASchema'><library_geometries>"+Geo("base",1)+Geo("morph",2)+"</library_geometries></COLLADA>");
            t.GetMethod("ImportBlendshapesFromDAE",All).Invoke(p,new object[]{m,path,false});yield return Settle(4);
            var shape=skin.sharedMesh;var idx=shape.GetBlendShapeIndex("BS-C: morph");Check(idx>=0,"DAE shape registered on temporary renderer");var dv=new Vector3[3];shape.GetBlendShapeFrameVertices(idx,0,dv,null,null);Check(dv[0]==Vector3.zero && dv[1]==Vector3.zero && dv[2]==Vector3.up,"Same-topology delta isolated to third vertex",dv);
        }finally{first.SetValue(p,oldFirst);selected.SetValue(null,oldSelected);if(skin&&skin.sharedMesh!=m)Destroy(skin.sharedMesh);Destroy(m);Studio.Studio.Instance.treeNodeCtrl.DeleteNode(folder.treeNodeObject);}
    }
}
