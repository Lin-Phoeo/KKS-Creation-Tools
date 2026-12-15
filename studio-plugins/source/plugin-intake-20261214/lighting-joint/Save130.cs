using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using ExtensibleSaveFormat;
using LightSettings.Koikatu;
using MessagePack;
using Studio;
using UnityEngine;
using StudioApp = Studio.Studio;
public sealed partial class BatchHarness
{
    const string LightGuid="starstorm.lightsettings";
    static Type Type130 => Chainloader.PluginInfos[LightGuid].Instance.GetType();
    static System.Reflection.FieldInfo Cache130 => Type130.Assembly.GetType("LightSettings.Koikatu.SceneDataController",true).GetField("itemLightDatas",All);
    static List<LightSaveData> Block130(bool allowEmpty)
    {
        var d=ExtendedSave.GetSceneExtendedDataById("LightSettingsData");
        if (allowEmpty && d==null) return new List<LightSaveData>();
        if (d==null || !d.data.ContainsKey("LightSettingsData_cookies") || !d.data.ContainsKey("LightSettingsData_lights")) throw new InvalidDataException("missing light data");
        return MessagePackSerializer.Deserialize<List<LightSaveData>>((byte[])d.data["LightSettingsData_lights"]);
    }
    IEnumerator EmptySave130()
    {
        var app=StudioApp.Instance;
        Require(app.dicObjectCtrl.Count==0,"expected blank scene");
        var path=Path.Combine(output,"empty-130.png");
        Require(!File.Exists(path),"existing file");
        Cache130.SetValue(null,null);
        app.sceneInfo.cameraSaveData=app.cameraCtrl.Export();
        Check(app.sceneInfo.Save(path) && new FileInfo(path).Length>1000,"130 empty scene save without prior snapshot",path);
        var list=Block130(true);
        Check(list.All(row=>row!=null && row.ObjectId<0) && Cache130.GetValue(null)==null,"130 no stale rows or null records",new{ids=list.Select(row=>row.ObjectId).ToArray(),sha=Sha(path)});
        yield return Settle(4);
    }
    static readonly int[] Res130={8192,2048,4096};
    static readonly float[] Bias130={.001f,.019f,.035f};
    static readonly float[] Strength130={1f,.55f,.8f};
    static readonly float[] Normal130={.04f,.23f,.17f};
    static bool Near130(float a,float b) => Mathf.Abs(a-b)<.00001f;
    void ApplyShadow130(params OCILight[] lamps)
    {
        var set=Type130.GetMethods(All).Single(m=>m.Name=="SetLightSetting" && m.IsGenericMethodDefinition);
        var kind=set.GetParameters()[0].ParameterType;
        for(int i=0;i<lamps.Length;i++)
        {
            var lamp=lamps[i];
            void Apply(string key, object v) => set.MakeGenericMethod(v.GetType()).Invoke(null,new object[]{Enum.Parse(kind,key),v,lamp.light});
            lamp.SetShadow(true,true);
            Apply("ShadowType","Soft");Apply("Resolution","VeryHigh");Apply("CustomResolution",Res130[i].ToString());
            Apply("ShadowStrength",Strength130[i]);Apply("Bias",Bias130[i]);Apply("NormalBias",Normal130[i]);
            VerifyShadow130(lamp.light,i,"setter");
        }
        Cache130.SetValue(null,null);
    }
    void VerifyShadow130(Light l,int i,string at)
    {
        Audit147(l.shadows==LightShadows.Soft && l.shadowResolution==UnityEngine.Rendering.LightShadowResolution.VeryHigh &&
            l.shadowCustomResolution==Res130[i] && Near130(l.shadowBias,Bias130[i]) && Near130(l.shadowNormalBias,Normal130[i]) && Near130(l.shadowStrength,Strength130[i]),
            "130 "+at+" real light "+i,new{l.shadows,l.shadowResolution,l.shadowCustomResolution,l.shadowBias,l.shadowNormalBias,l.shadowStrength,l.intensity});
    }
    void SavedLights130(string at,params OCILight[] lamps)
    {
        var records=Block130(false);
        var lights=records.Where(x=>x!=null && x.ObjectId>=0).OrderBy(x=>x.intensity).ToArray();
        Check(records.All(x=>x!=null) && lights.Length==3 && lights.Select(x=>x.ObjectId).Distinct().Count()==3,"130 "+at+" independent extension records",new { count=records.Count,ids=lights.Select(x=>x.ObjectId).ToArray()});
        for(int i=0;i<3;i++)
        {
            var l=lights[i];
            Audit147(l.shadows==LightShadows.Soft && l.shadowResolution==UnityEngine.Rendering.LightShadowResolution.VeryHigh && l.shadowCustomResolution==Res130[i] && Near130(l.shadowBias,Bias130[i]) && Near130(l.shadowNormalBias,Normal130[i]) && Near130(l.shadowStrength,Strength130[i]) && Near130(l.intensity,lamps[i].light.intensity),"130 "+at+" serialized shadow data "+i,new{l.ObjectId,l.state,l.intensity,l.shadows,l.shadowResolution,l.shadowCustomResolution,l.shadowBias,l.shadowNormalBias,l.shadowStrength});
            VerifyShadow130(lamps[i].light,i,at);
        }
    }
    IEnumerator Show130()
    {
        var app=StudioApp.Instance;
        var lamp=app.dicObjectCtrl.Values.OfType<OCILight>().OrderBy(l=>l.lightInfo.intensity).First();
        app.treeNodeCtrl.SelectSingle(null,false);
        app.treeNodeCtrl.SelectSingle(lamp.treeNodeObject,true,true);
        app.manipulatePanelCtrl.active=true;
        yield return Settle(10);
        yield return LightSettings130UI.Run(Audit147,output);
        yield return Settle(8);
        VerifyShadow130(lamp.light,0,"after UI");
    }
}
