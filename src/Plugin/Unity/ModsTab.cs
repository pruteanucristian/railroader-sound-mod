using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UI.Builder;
using UI.PreferencesWindow;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// Our section in Preferences &gt; Mods. The tab is shared with other mods through the convention they use: a list
    /// of draw actions in an AppDomain slot ("ashenmare.preferences-mods.v1"), and a postfix on
    /// PreferencesBuilder.BuildTabs that adds the tab once, from the mod whose action is first in the list.
    /// </summary>
    internal static class ModsTab
    {
        private const string SlotKey = "ashenmare.preferences-mods.v1";
        private const string TabId = "ashenmare.mods";

        private static readonly List<Action<UIPanelBuilder>> Mine = new List<Action<UIPanelBuilder>>();
        private static Action<string> _warn;
        private static bool _warned;

        public static void Add(Harmony harmony, Action<UIPanelBuilder> draw, Action<string> warn)
        {
            _warn = warn;
            try
            {
                MethodInfo target = AccessTools.Method(typeof(PreferencesBuilder), "BuildTabs", new[] { typeof(UITabbedPanelBuilder) });
                MethodInfo postfix = AccessTools.Method(typeof(ModsTab), nameof(BuildTabsPostfix));
                if (target == null || postfix == null)
                {
                    warn?.Invoke("the game's Preferences window changed: no Preferences > Mods section (the hotkey still works)");
                    return;
                }
                var info = Harmony.GetPatchInfo(target);
                if (info == null || info.Postfixes.All(p => p.PatchMethod != postfix))
                    harmony.Patch(target, null, new HarmonyMethod(postfix));
                var list = Slot(true);
                lock (list) list.Add(draw);
                Mine.Add(draw);
            }
            catch (Exception e)
            {
                warn?.Invoke("couldn't add the settings to Preferences > Mods: " + e.Message);
            }
        }

        public static void RemoveAll()
        {
            try
            {
                var list = Slot(false);
                if (list != null)
                    lock (list)
                        foreach (var draw in Mine) list.Remove(draw);
            }
            catch (Exception e)
            {
                _warn?.Invoke("couldn't take the settings out of Preferences > Mods: " + e.Message);
            }
            Mine.Clear();
        }

        private static List<Action<UIPanelBuilder>> Slot(bool create)
        {
            var domain = AppDomain.CurrentDomain;
            var list = domain.GetData(SlotKey) as List<Action<UIPanelBuilder>>;
            if (list == null && create)
            {
                list = new List<Action<UIPanelBuilder>>();
                domain.SetData(SlotKey, list);
            }
            return list;
        }

        private static void BuildTabsPostfix(UITabbedPanelBuilder builder)
        {
            try
            {
                var list = Slot(false);
                if (list == null || Mine.Count == 0) return;
                lock (list)
                    if (list.Count == 0 || !Mine.Contains(list[0])) return; // another mod adds the tab
                builder.AddTab("Mods", TabId, Draw);
            }
            catch (Exception e)
            {
                WarnOnce("couldn't add the Mods tab to Preferences: " + e.Message);
            }
        }

        private static void Draw(UIPanelBuilder builder)
        {
            builder.VScrollView(scroll =>
            {
                scroll.ConfigureLayout(null, new UnityEngine.RectOffset(0, 4, 0, 0));
                scroll.AddLabel("<style=Footnote>Settings for the mods you have that offer them, saved on this computer.</style>");
                var list = Slot(false);
                if (list == null) return;
                Action<UIPanelBuilder>[] draws;
                lock (list) draws = list.ToArray();
                foreach (var draw in draws)
                {
                    try { draw(scroll); }
                    catch (Exception e) { WarnOnce("a mod's settings didn't draw in Preferences > Mods: " + e.Message); }
                }
            });
        }

        private static void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            _warn?.Invoke(message);
        }
    }
}
