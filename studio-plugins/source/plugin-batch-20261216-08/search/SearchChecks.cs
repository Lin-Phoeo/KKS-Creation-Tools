using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed partial class BatchHarness
{
    IEnumerator Check249()
    {
        var box = Chainloader.PluginInfos["KKS_QuickAccessBox"].Instance;
        var type = box.GetType();
        var uiProperty = AccessTools.Property(type, "Interface");
        var show = AccessTools.Property(type, "ShowBox");
        float deadline = Time.realtimeSinceStartup + 60f;
        object ui;
        while ((ui = uiProperty.GetValue(box)) == null)
        {
            Require(Time.realtimeSinceStartup < deadline, "#249 item index/UI load timeout");
            yield return null;
        }

        var input = (InputField)AccessTools.Field(ui.GetType(), "_inputField").GetValue(ui);
        var filter = (UnityEngine.UI.Dropdown)AccessTools.Field(ui.GetType(), "_filterDropdown").GetValue(ui);
        var list = AccessTools.Field(ui.GetType(), "_simpleVirtualList").GetValue(ui);
        var results = (IList)AccessTools.Field(list.GetType(), "_items").GetValue(list);
        var rows = (IList)AccessTools.Field(list.GetType(), "_cachedEntries").GetValue(list);
        var scroll = (ScrollRect)AccessTools.Field(list.GetType(), "ScrollRect").GetValue(list);
        var catalog = (IEnumerable)AccessTools.Property(type, "ItemList").GetValue(box);
        var target = catalog.Cast<object>().FirstOrDefault(item =>
        {
            var name = (string)AccessTools.Property(item.GetType(), "ItemName").GetValue(item);
            return !string.IsNullOrEmpty(name) && name.Length >= 3 && name.Length <= 24 &&
                name.All(char.IsLetterOrDigit);
        });
        Require(target != null, "#249 no searchable item in loaded catalog");
        var term = ((string)AccessTools.Property(target.GetType(), "ItemName").GetValue(target)).ToLowerInvariant();
        var searchText = AccessTools.Property(target.GetType(), "SearchString");
        var oldText = input.text;
        int oldFilter = filter.value;
        bool oldVisible = (bool)show.GetValue(box);
        var oldPosition = scroll.content.anchoredPosition;
        var oldVelocity = scroll.velocity;
        var events = EventSystem.current;
        var oldFocus = events.currentSelectedGameObject;
        var mode = AccessTools.Property(ui.GetType(), "ListFilteringType").PropertyType;
        int allItems = (int)Enum.Parse(mode, "All");
        try
        {
            show.SetValue(box, true);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
            input.text = term;
            filter.value = allItems;
            yield return Settle(3);
            var visible = rows.Cast<Component>().Where(row => row.gameObject.activeInHierarchy).ToArray();
            bool rendered = visible.Length > 0 && visible.All(row =>
                results.Contains(AccessTools.Property(row.GetType(), "CurrentItem").GetValue(row)) &&
                !string.IsNullOrEmpty(((Text)AccessTools.Field(row.GetType(), "TextItem").GetValue(row)).text));
            Check(input.gameObject.activeInHierarchy && filter.value == allItems && results.Contains(target) &&
                results.Cast<object>().All(item => ((string)searchText.GetValue(item)).Contains(term)) && rendered,
                "#249 catalog search and visible item rows", new { term, matches = results.Count, rows = visible.Length });

            input.text = term + " -" + term;
            yield return Settle(2);
            Check(results.Count == 0 && !rows.Cast<Component>().Any(row => row.gameObject.activeInHierarchy),
                "#249 exclude matching items and clear visible rows", new { matches = results.Count });
            input.text = term;
            yield return Settle(2);
            Check(results.Contains(target) && rows.Cast<Component>().Any(row => row.gameObject.activeInHierarchy),
                "#249 removing exclusion restores matches", new { matches = results.Count });
        }
        finally
        {
            filter.value = oldFilter;
            input.text = oldText;
            show.SetValue(box, oldVisible);
            events.SetSelectedGameObject(oldFocus);
            scroll.content.anchoredPosition = oldPosition;
            scroll.velocity = oldVelocity;
        }
        yield return Settle(2);
        Check((bool)show.GetValue(box) == oldVisible && input.text == oldText && filter.value == oldFilter &&
            events.currentSelectedGameObject == oldFocus, "#249 restore search box, filter and focus");
    }

    IEnumerator Check218()
    {
        var plugin = Chainloader.PluginInfos["kky.aihs2.studiocharasort"].Instance.GetType();
        var direction = AccessTools.Field(plugin, "sortAscend");
        bool wasAscending = (bool)direction.GetValue(null);
        var config = (BepInEx.Configuration.ConfigEntryBase)AccessTools.Field(plugin, "ConfigSType").GetValue(null);
        int kind = Convert.ToInt32(config.BoxedValue);
        var patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(CharaList), "InitCharaList"));
        Require(patches != null && patches.Postfixes.Any(p => p.PatchMethod.DeclaringType == plugin),
            "#218 StudioCharaSort postfix missing from CharaList.InitCharaList");
        var sex = AccessTools.Field(typeof(CharaList), "sex");
        var panel = Resources.FindObjectsOfTypeAll<CharaList>().FirstOrDefault(candidate =>
            candidate.gameObject.scene.isLoaded && Convert.ToInt32(sex.GetValue(candidate)) == 1);
        Require(panel != null, "#218 female card panel absent");
        if (!panel.isInit) {panel.InitCharaList(false);yield return Settle(10);}
        var sort = (CharaFileSort)AccessTools.Field(typeof(CharaList), "charaFileSort").GetValue(panel);
        var cards = sort.cfiList;
        var original = cards.ToArray();
        var oldKind = sort.sortKind;
        var oldSelection = sort.select;
        var flags = (bool[])AccessTools.Field(typeof(CharaFileSort), "sortType").GetValue(sort);
        var oldFlags = flags.ToArray();
        var icons = sort.imageSort.Select(image => image.sprite).ToArray();
        var children = sort.root.Cast<Transform>().ToArray();
        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("ja-JP"), false);
        int distinct = kind == 0 ? cards.Select(card => card.name).Distinct(comparer).Count()
                                 : cards.Select(card => card.time).Distinct().Count();
        Require(distinct >= 2 && oldKind >= 0, "#218 need two distinct sort keys in female card list");
        try
        {
            // Name/descending is the plugin's no-op. Start there, then exercise the live postfix.
            sort.Sort(kind, false);
            var descending = cards.ToArray();
            direction.SetValue(null, true);
            panel.InitCharaList(false);
            bool ordered = cards.Zip(cards.Skip(1), (a, b) => kind == 0
                ? comparer.Compare(a.name, b.name) <= 0 : a.time <= b.time).All(ok => ok);
            bool rows = cards.Select((card, i) => card.index == i && card.node.transform.GetSiblingIndex() == i).All(ok => ok);
            Check(cards.Count == original.Length && !cards.SequenceEqual(descending) && ordered && rows &&
                sort.sortKind == kind && flags[kind] && sort.imageSort[kind].enabled &&
                sort.imageSort[kind].sprite == sort.spriteSort[0], "#218 card list enters ascending order via Studio initialization",
                new { key = config.BoxedValue.ToString(), count = cards.Count, distinct, ordered, rows, wasAscending });
        }
        finally
        {
            direction.SetValue(null, wasAscending);
            sort.Sort(oldKind, oldFlags[oldKind]);
            oldFlags.CopyTo(flags, 0);
            for (int i = 0; i < icons.Length; i++) sort.imageSort[i].sprite = icons[i];
            // Equal keys can be reordered by List.Sort. Restore exact references and sibling order.
            sort.select = -1;
            for (int i = 0; i < original.Length; i++)
            {
                cards[i] = original[i];
                cards[i].index = i;
            }
            for (int i = 0; i < children.Length; i++) children[i].SetSiblingIndex(i);
            sort.select = oldSelection;
        }
        yield return Settle(1);
        Check(cards.SequenceEqual(original) && sort.select == oldSelection && sort.sortKind == oldKind &&
            flags.SequenceEqual(oldFlags) && sort.root.Cast<Transform>().SequenceEqual(children) &&
            (bool)direction.GetValue(null) == wasAscending, "#218 restore card order, selection and sort direction");
    }
}
