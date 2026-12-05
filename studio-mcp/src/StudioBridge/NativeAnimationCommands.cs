using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Studio;

namespace StudioMcp.Bridge
{
    internal static class NativeAnimationCommands
    {
        private static int Integer(JToken value, string name, int min, int max)
        {
            if (value == null || value.Type != JTokenType.Integer || (long)value < min || (long)value > max)
                throw new ArgumentException(name + " must be an integer in " + min + ".." + max + ".");
            return (int)value;
        }

        private static float Number(JToken value, string name, float min, float max)
        {
            if (value == null || value.Type != JTokenType.Integer && value.Type != JTokenType.Float)
                throw new ArgumentException(name + " must be a finite number.");
            var number = (float)value;
            if (float.IsNaN(number) || float.IsInfinity(number) || number < min || number > max)
                throw new ArgumentException(name + " must be in " + min + ".." + max + ".");
            return number;
        }

        private static Info CatalogInfo()
        {
            var info = Info.Instance;
            if (info == null || info.dicAnimeLoadInfo == null) throw new InvalidOperationException("Studio animation catalog is not ready.");
            return info;
        }

        internal static JObject Catalog(JObject args)
        {
            var info = CatalogInfo();
            if (args["query"] != null && args["query"].Type != JTokenType.String) throw new ArgumentException("query must be text.");
            var query = ((string)args["query"] ?? "").Trim();
            if (query.Length > 200) throw new ArgumentException("query is too long.");
            int? groupFilter = args["group"] == null ? (int?)null : Integer(args["group"], "group", 0, int.MaxValue);
            int? categoryFilter = args["category"] == null ? (int?)null : Integer(args["category"], "category", 0, int.MaxValue);
            var offset = args["offset"] == null ? 0 : Integer(args["offset"], "offset", 0, int.MaxValue);
            var limit = args["limit"] == null ? 50 : Integer(args["limit"], "limit", 1, 200);
            var matches = new List<JObject>();
            foreach (var group in info.dicAnimeLoadInfo.OrderBy(p => p.Key))
            {
                if (groupFilter.HasValue && group.Key != groupFilter.Value) continue;
                Info.GroupInfo groupInfo;
                info.dicAGroupCategory.TryGetValue(group.Key, out groupInfo);
                foreach (var category in group.Value.OrderBy(p => p.Key))
                {
                    if (categoryFilter.HasValue && category.Key != categoryFilter.Value) continue;
                    string categoryName = null;
                    if (groupInfo != null) groupInfo.dicCategory.TryGetValue(category.Key, out categoryName);
                    foreach (var item in category.Value.OrderBy(p => p.Key))
                    {
                        var name = item.Value.name ?? "";
                        var searchable = name + " " + (groupInfo == null ? "" : groupInfo.name) + " " + categoryName;
                        if (query.Length > 0 && searchable.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        matches.Add(new JObject { ["group"] = group.Key, ["category"] = category.Key, ["animationId"] = item.Key,
                            ["groupName"] = groupInfo == null ? null : groupInfo.name, ["categoryName"] = categoryName,
                            ["name"] = name, ["clip"] = item.Value.clip,
                            ["bundle"] = item.Value.bundlePath, ["asset"] = item.Value.fileName });
                    }
                }
            }
            return new JObject { ["total"] = matches.Count, ["offset"] = offset, ["limit"] = limit,
                ["items"] = new JArray(matches.Skip(offset).Take(limit)),
                ["idScope"] = "Current loaded catalog; reacquire mod IDs after changing the installed asset set." };
        }

        internal static JObject Get(OCIChar character)
        {
            var animation = character.oiCharInfo.animeInfo;
            return new JObject { ["objectId"] = character.objectInfo.dicKey,
                ["group"] = animation.group, ["category"] = animation.category, ["animationId"] = animation.no,
                ["speed"] = character.animeSpeed, ["normalizedTime"] = character.charAnimeCtrl.normalizedTime,
                ["loadEnd"] = character.charInfo.loadEnd,
                ["fkEnabled"] = character.oiCharInfo.enableFK, ["ikEnabled"] = character.oiCharInfo.enableIK,
                ["controller"] = character.charInfo.animBody.runtimeAnimatorController == null ? null : character.charInfo.animBody.runtimeAnimatorController.name,
                ["clips"] = new JArray(character.charInfo.animBody.GetCurrentAnimatorClipInfo(0)
                    .Where(c => c.clip != null).Select(c => new JObject { ["name"] = c.clip.name, ["length"] = c.clip.length, ["weight"] = c.weight })),
                ["note"] = "Animator/FK/IK and other plugins may override the pose; application does not change kinematic modes." };
        }

        internal static JObject Set(OCIChar character, JObject args)
        {
            if (!character.charInfo.loadEnd) throw new InvalidOperationException("Wait until the target character has finished loading.");
            var haveAnyId = args["group"] != null || args["category"] != null || args["animationId"] != null;
            if (haveAnyId && (args["group"] == null || args["category"] == null || args["animationId"] == null))
                throw new ArgumentException("Supply group, category and animationId together.");
            if (!haveAnyId && args["speed"] == null && args["normalizedTime"] == null)
                throw new ArgumentException("Supply an animation, speed or normalizedTime.");
            var current = character.oiCharInfo.animeInfo;
            var group = haveAnyId ? Integer(args["group"], "group", 0, int.MaxValue) : current.group;
            var category = haveAnyId ? Integer(args["category"], "category", 0, int.MaxValue) : current.category;
            var id = haveAnyId ? Integer(args["animationId"], "animationId", 0, int.MaxValue) : current.no;
            float? speed = args["speed"] == null ? (float?)null : Number(args["speed"], "speed", 0, 3);
            float? time = args["normalizedTime"] == null ? (float?)null : Number(args["normalizedTime"], "normalizedTime", 0, 1);
            var load = haveAnyId || time.HasValue;
            if (load)
            {
                Dictionary<int, Dictionary<int, Info.AnimeLoadInfo>> categories;
                Dictionary<int, Info.AnimeLoadInfo> animations;
                if (!CatalogInfo().dicAnimeLoadInfo.TryGetValue(group, out categories)
                    || !categories.TryGetValue(category, out animations) || !animations.ContainsKey(id))
                    throw new ArgumentException("Animation is absent from the loaded Studio catalog; search again.");
            }
            var before = Get(character);
            if (load) character.LoadAnime(group, category, id, time ?? 0f);
            if (speed.HasValue) character.animeSpeed = speed.Value;
            var after = Get(character);
            if (load && ((int)after["group"] != group || (int)after["category"] != category || (int)after["animationId"] != id))
                throw new InvalidOperationException("Native animation ID readback differs; inspect the character before retrying.");
            return new JObject { ["before"] = before, ["after"] = after, ["renderSettled"] = false,
                ["persistence"] = "Native Studio character animation data; use scene_checkpoint for saved recovery." };
        }
    }
}
