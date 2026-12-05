#if KKS
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace StudioMcp.Bridge
{
    internal sealed partial class VideoExportCommands
    {
        private Harmony _captureObserver;

        partial void AttachCaptureObserver(object builtin)
        {
            if (_captureObserver != null) return;
            var method = builtin.GetType().GetMethod("CaptureTexture", BindingFlags.Public | BindingFlags.Instance,
                null, Type.EmptyTypes, null);
            if (method == null || method.ReturnType != typeof(Texture2D))
                throw new NotSupportedException("VideoExport Builtin capture observer contract changed.");
            var observer = new Harmony("com.tomtom.studiomcp.videoexport.trace");
            observer.Patch(method, postfix: new HarmonyMethod(typeof(VideoExportCommands), nameof(CaptureCompleted)));
            _captureObserver = observer;
        }

        private static void CaptureCompleted(object __instance, Texture2D __result)
        {
            var plugin = Plugin.Instance;
            if (plugin != null && plugin.VideoExport != null)
                plugin.VideoExport.ObserveCapture(__instance, __result != null);
        }

        partial void DetachCaptureObserver()
        {
            if (_captureObserver == null) return;
            _captureObserver.UnpatchSelf();
            _captureObserver = null;
        }
    }
}
#endif
