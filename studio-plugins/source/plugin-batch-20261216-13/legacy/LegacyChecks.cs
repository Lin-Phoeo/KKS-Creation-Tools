using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using ExtensibleSaveFormat;
using MessagePack;
using UnityEngine;

public sealed partial class BatchHarness
{
    IEnumerator Check148()
    {
        var plugin = Chainloader.PluginInfos["com.dreamhana.KKS_WTFix"].Instance;
        VerifyLegacyCoordinate(plugin.GetType());
        yield break;
    }

    // Encode the legacy wire keys independently of the reader's current rule class.
    static byte[] LegacyRules(int target, int outside)
    {
        using (var stream = new MemoryStream())
        {
            MessagePackBinary.WriteArrayHeader(stream, 2);
            foreach (int slot in new[] { outside, target })
            {
                MessagePackBinary.WriteMapHeader(stream, 5);
                MessagePackBinary.WriteString(stream, "Coordinate");
                MessagePackBinary.WriteInt32(stream, 0);
                MessagePackBinary.WriteString(stream, "Slot");
                MessagePackBinary.WriteInt32(stream, slot);
                MessagePackBinary.WriteString(stream, "SrcGUID");
                MessagePackBinary.WriteString(stream, "");
                MessagePackBinary.WriteString(stream, "SrcCategoryNo");
                MessagePackBinary.WriteInt32(stream, (int)ChaListDefine.CategoryNo.co_top);
                MessagePackBinary.WriteString(stream, "SrcItemID");
                MessagePackBinary.WriteInt32(stream, 7);
            }
            return stream.ToArray();
        }
    }

    void VerifyLegacyCoordinate(Type plugin)
    {
        const int target = 1;
        var coordinate = new ChaFileCoordinate();
        var parts = coordinate.accessory.parts;
        parts[target].type = (int)ChaListDefine.CategoryNo.ao_head;
        parts[target].id = 2;
        parts[0].type = (int)ChaListDefine.CategoryNo.ao_hair;
        parts[0].id = 3;
        var before = parts.Select(part => MessagePackSerializer.Serialize(part)).ToArray();
        var rules = LegacyRules(target, parts.Length);
        var data = new PluginData();
        data.data["WhateverTheFuckRules"] = rules;
        ExtendedSave.SetExtendedDataById(coordinate, "madevil.kk.wtf", data);

        var hook = plugin.GetNestedType("Hooks").GetMethod("CoordLoadFileHook");
        var field = plugin.GetField("CoordSlotsToPort");
        var previous = field.GetValue(null);
        var pending = new HashSet<int>();
        try
        {
            field.SetValue(null, pending);
            byte[] first = null;
            for (int pass = 1; pass <= 2; pass++)
            {
                pending.Add(0);
                hook.Invoke(null, new object[] { coordinate });
                var current = coordinate.accessory.parts;
                var changed = Enumerable.Range(0, current.Length)
                    .Where(i => !before[i].SequenceEqual(MessagePackSerializer.Serialize(current[i]))).ToArray();
                var converted = MessagePackSerializer.Serialize(current[target]);
                Check(current.Length == before.Length && changed.SequenceEqual(new[] { target }) &&
                    current[target].type == (int)ChaListDefine.CategoryNo.co_top && current[target].id == 7 &&
                    pending.SetEquals(new[] { target }) && (first == null || first.SequenceEqual(converted)),
                    "#148 legacy coordinate conversion, pass " + pass,
                    new { bytes = rules.Length, changed, current[target].type, current[target].id,
                        otherSlots = current.Length - 1, queued = pending.ToArray() });
                first = converted;
            }
        }
        finally { field.SetValue(null, previous); }
    }

    IEnumerator Check157()
    {
        var plugin = Chainloader.PluginInfos["com.ziglo.striptease2.lite"].Instance;
        Require(plugin.enabled, "#157 Lite disabled");
        VerifyLegacyFrames(plugin.GetType().Assembly);
        yield break;
    }

    void VerifyLegacyFrames(Assembly assembly)
    {
        var store = assembly.GetType("StripTease2.Serialization.TimelineDeformationStore", true);
        var records = (IDictionary)store.GetField("Recordings", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Require(records.Count == 0, "#157 requires an empty Timeline recording store");
        var begin = store.GetMethod("BeginRecording");
        var lookup = store.GetMethod("TryGetFrame");
        const string key = "batch13/triangle";
        var expected = new[]
        {
            new[] { Vector3.zero, Vector3.right, Vector3.up },
            new[] { new Vector3(-0.125f, 0, 0), new Vector3(1, 0.25f, 0), new Vector3(0, 1, -0.375f) }
        };
        try
        {
            var recording = begin.Invoke(null, new object[] { key, 3 });
            var id = (string)ReadField(recording, "Id");
            var frames = (List<Vector3[]>)ReadField(recording, "Frames");
            foreach (var frame in expected) frames.Add((Vector3[])frame.Clone());
            var blob = (byte[])store.GetMethod("WriteBlob").Invoke(null, null);
            records.Remove(id);
            Require(blob != null && blob.Length > 0 && records.Count == 0 &&
                !(bool)lookup.Invoke(null, new object[] { id, 0, null, null }), "#157 failed to isolate encoded frames");

            var other = begin.Invoke(null, new object[] { "batch13/control", 3 });
            var otherId = (string)ReadField(other, "Id");
            var control = new[] { Vector3.forward, Vector3.right, Vector3.up };
            ((List<Vector3[]>)ReadField(other, "Frames")).Add((Vector3[])control.Clone());
            store.GetMethod("ReadBlob").Invoke(null, new object[] { blob, true });
            var sentinel = new object[] { otherId, 0, null, null };
            Check(records.Count == 2 && ReferenceEquals(records[otherId], other) &&
                (bool)lookup.Invoke(null, sentinel) && (string)sentinel[2] == "batch13/control" &&
                control.SequenceEqual((Vector3[])sentinel[3]), "#157 merge preserved control recording",
                new { bytes = blob.Length, count = records.Count });
            for (int index = 0; index < expected.Length; index++)
            {
                var args = new object[] { id, index, null, null };
                bool found = (bool)lookup.Invoke(null, args);
                var actual = (Vector3[])args[3];
                Check(found && (string)args[2] == key && actual != null && expected[index].SequenceEqual(actual),
                    "#157 decoded triangle frame " + index, new { garment = args[2], vertices = actual });
            }
            Check(!(bool)lookup.Invoke(null, new object[] { id, 2, null, null }), "#157 rejected missing third frame");
        }
        finally { records.Clear(); }
    }
}
