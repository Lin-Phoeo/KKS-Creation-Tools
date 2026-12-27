using System.Collections;
using System.Linq;
using UnityEngine;

public sealed partial class BatchHarness
{
    static bool IsCharacterLight186(ListInfoBase info)
    {
        return info != null && info.Category == 129 &&
            info.GetInfo(ChaListDefine.KeyType.MainAB) == "chara/syzyx_light.unity3d" &&
            info.GetInfo(ChaListDefine.KeyType.MainData) == "light__point_char";
    }

    IEnumerator Check186()
    {
        const int none = (int)ChaListDefine.CategoryNo.ao_none;
        const int hands = 129;
        var cha = actor.charInfo;
        var hand = cha.GetReferenceInfo(ChaReference.RefObjKey.a_n_hand_L)?.transform;
        Require(hand != null, "186 missing left hand anchor");
        var catalog = cha.lstCtrl.GetCategoryInfo((ChaListDefine.CategoryNo)hands);
        Require(catalog != null, "186 missing hand accessory list");
        var matches = catalog.Where(p => IsCharacterLight186(p.Value)).ToArray();
        Check(matches.Length == 1, "186 unique Syzyx Character Light", matches.Select(p => p.Key).ToArray());
        int id = matches[0].Key;

        var parts = cha.nowCoordinate.accessory.parts;
        var visibility = actor.charFileStatus.showAccessory;
        int count = new[] { 20, parts.Length, cha.objAccessory.Length, visibility.Length }.Min();
        int slot = Enumerable.Range(0, count).Where(i => parts[i].type == none && cha.objAccessory[i] == null)
            .DefaultIfEmpty(-1).First();
        Require(slot >= 0, "186 no empty native accessory slot");
        var original = parts[slot];
        bool shown = visibility[slot];
        int children = hand.childCount;
        var scene = Studio.Studio.Instance.dicObjectCtrl;
        var keys = scene.Keys.OrderBy(k => k).ToArray();
        GameObject root = null;
        Light point = null;

        IEnumerator Probe()
        {
            cha.SetAccessoryState(slot, true);
            cha.ChangeAccessory(slot, hands, id, "a_n_hand_L", true);
            yield return Settle(4);
            root = cha.objAccessory[slot];
            var info = root == null ? null : root.GetComponent<ListInfoComponent>()?.data;
            Check(IsCharacterLight186(info) && info.Id == id && parts[slot].type == hands &&
                parts[slot].id == id && root.transform.parent == hand,
                "186 equipped Character Light on left hand", new { slot, id, actualId = info?.Id });
            point = root.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.type == LightType.Point);
            Require(point != null, "186 equipped accessory has no point light");
            Check(point.isActiveAndEnabled && point.range > 0f && point.intensity > 0f && point.cullingMask != 0,
                "186 live accessory point light", new { point.name, point.isActiveAndEnabled, point.range,
                    point.intensity, point.cullingMask, point.color, shadows = point.shadows.ToString() });

            Vector3 before = hand.InverseTransformPoint(point.transform.position);
            Require(cha.SetAccessoryPos(slot, 0, 23f, false, 1), "186 accessory X adjustment failed");
            yield return Settle(3);
            Vector3 after = hand.InverseTransformPoint(point.transform.position);
            Check(point.isActiveAndEnabled && (after - before).sqrMagnitude > 0.000001f,
                "186 point moved relative to hand", new { before, after });
            cha.SetAccessoryState(slot, false);
            yield return Settle(3);
            Check(point != null && !point.isActiveAndEnabled, "186 hiding accessory deactivates light");
            cha.SetAccessoryState(slot, true);
            yield return Settle(3);
            Check(point != null && point.isActiveAndEnabled, "186 showing accessory reactivates same light");
        }

        // ChangeAccessory mutates PartsInfo on both equip and removal.
        parts[slot] = new ChaFileAccessory.PartsInfo { type = hands, id = id, parentKey = "a_n_hand_L" };
        try
        {
            // Record probe failures while still allowing the post-removal checks to run.
            yield return Guard(Probe());
        }
        finally
        {
            try { cha.ChangeAccessory(slot, none, 0, "", true); }
            finally
            {
                parts[slot] = original;
                cha.SetAccessoryState(slot, shown);
            }
        }
        yield return Settle(4);
        bool slotRestored = cha.objAccessory[slot] == null &&
            ReferenceEquals(cha.nowCoordinate.accessory.parts[slot], original) && original.type == none &&
            actor.charFileStatus.showAccessory[slot] == shown;
        bool sceneRestored = Studio.Studio.Instance.dicObjectCtrl.Keys.OrderBy(k => k).SequenceEqual(keys);
        Check(slotRestored && sceneRestored && root == null && point == null && hand.childCount == children,
            "186 removed light and restored slot, visibility, hand and scene", new { slot, shown, slotRestored,
                sceneRestored, rootGone = root == null, lightGone = point == null, children, after = hand.childCount });
    }
}
