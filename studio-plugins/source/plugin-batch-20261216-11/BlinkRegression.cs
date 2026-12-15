using System;
using System.Collections;
using BepInEx.Bootstrap;
using UnityEngine;
public sealed partial class BatchHarness {
    IEnumerator BlinkEdge(){
        var t=typeof(Blink.BlinkCharaController).Assembly.GetType("Blink.BlinkEffector",true);
        var effect=Activator.CreateInstance(t,true);var calc=t.GetMethod("OnCalcBlink",All);
        float Eval(float rate)=>(float)calc.Invoke(effect,new object[]{rate});
        var before=UnityEngine.Random.state;
        try{
            Check(Time.time>1f,"Blink trigger window available");
            Eval(1f);float value=Eval(.45f);Check(value==.45f,"Uninitialized effector preserves native blink",value);
            t.GetField("_blinkTime",All).SetValue(effect,.3f);t.GetMethod("Blink",All).Invoke(effect,null);
            t.GetField("_blinkTimeStamp",All).SetValue(effect,Time.time+.2f);
            value=Eval(.4f);Check(!float.IsNaN(value)&&value>=0f&&value<=1.01f,"Backwards clock stays within curve",value);
        }finally{UnityEngine.Random.state=before;}
        yield break;
    }
    IEnumerator Check251()
    {
        Require(actor?.charInfo != null, "251 needs the temporary character");
        try { CheckKokyu251(); }
        catch (Exception ex) { Fail(ex); }
        CheckBlink251();
        yield break;
    }

    void CheckKokyu251()
    {
        var control = actor.charInfo.GetComponent<Kokyu.KokyuCharaController>();
        Require(Chainloader.PluginInfos.ContainsKey("koik.kokyu") && control != null, "251 Kokyu controller absent");
        var effect = ReadField(control, "_effector");
        float factor = Kokyu.KokyuPlugin.SettingGlobalMagnitude.Value;
        Require(effect != null && factor > 0, "251 Kokyu effector or global magnitude unavailable");
        float Magnitude() => (float)ReadField(ReadField(effect, "_breath"), "magnitude");
        float before = control.BreathMagnitude, original = Magnitude();
        float target = before < 0.9f ? 1f : 0.75f;
        Require(Mathf.Approximately(original, before * factor), "251 unsynchronized Kokyu magnitude");
        try
        {
            control.BreathMagnitude = target;
            float applied = Magnitude();
            Check(control.BreathMagnitude == target && applied != original && Mathf.Approximately(applied, target * factor),
                "251 Kokyu magnitude", new { before, target, factor, original, applied });
        }
        finally
        {
            control.BreathMagnitude = before;
            Check(control.BreathMagnitude == before && Magnitude() == original, "251 Kokyu restored");
        }
    }

    void CheckBlink251()
    {
        var control = actor.charInfo.GetComponent<Blink.BlinkCharaController>();
        Require(Chainloader.PluginInfos.ContainsKey("koik.blink") && control != null, "251 Blink controller absent");
        var effect = ReadField(control, "effector");
        Require(effect != null, "251 Blink effector unavailable");
        float Duration() => (float)ReadField(effect, "_blinkTime");
        float before = control.BlinkLength;
        float target = before < 0.4f ? 0.5f : 0.3f;
        Require(Duration() == before, "251 unsynchronized Blink length");
        try
        {
            control.BlinkLength = target;
            float applied = Duration();
            Check(control.BlinkLength == target && applied == target, "251 Blink length", new { before, target, applied });
        }
        finally
        {
            control.BlinkLength = before;
            Check(control.BlinkLength == before && Duration() == before, "251 Blink restored");
        }
    }

}
