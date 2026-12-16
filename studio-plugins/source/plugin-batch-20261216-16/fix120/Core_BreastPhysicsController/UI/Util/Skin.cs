using UnityEngine;

namespace BreastPhysicsController.UI.Util
{
    public static class Skin
    {
        public static GUISkin defaultSkin;

        static Skin()
        {
            defaultSkin = GetDefaultSkin();
        }

        private static GUISkin GetDefaultSkin()
        {
            var getter = typeof(GUIUtility).GetMethod("GetDefaultSkin", System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, System.Type.EmptyTypes, null);
            return (GUISkin)getter.Invoke(null, null);
        }
    }
}
