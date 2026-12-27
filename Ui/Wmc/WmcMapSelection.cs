using HarmonyLib;
using UnityEngine;

// Harmony calls prefixes by reflection.
#pragma warning disable IDE0051

namespace WingCommand
{
    /// <summary>Selecting wingmen on the map (spec WMC program §5): while the WMC panel is open, clicking a wing
    /// member's icon updates WMC's scope (shift toggles) and still lets Nuclear Option select/highlight the unit like
    /// any vanilla target so it can be tracked on the HUD and map; Shift+clicking a wing member off cleanly deselects
    /// it on both HUD and map.</summary>
    internal static class WmcMapSelection
    {
        private static readonly AccessTools.FieldRef<MapIcon, bool> nativeSelected =
            AccessTools.FieldRefAccess<MapIcon, bool>("isSelected");

        /// <summary>True when WMC suppresses the game's click handler.</summary>
        public static bool Take(UnitMapIcon icon, MapIcon.ClickSource source)
        {
            WmcPanel panel = WmcPanel.Instance;
            WingService w = WingService.Instance;
            if (panel == null || !panel.Visible || w == null || icon == null || !(icon.unit is Aircraft a)) return false;
            bool member = false;
            foreach (WingMember m in w.Members) member |= ReferenceEquals(m.Aircraft, a);
            if (!member) return false;
            // A click through a foreground panel is nobody's.
            if (!WmcMapPointer.TryGet(SceneSingleton<DynamicMap>.i, out _, out _, out bool overIcon)) return true;
            // One physical click reaches here twice (Rewired's Select on press, the icon's click on release): wait for the mouse.
            bool mouse = Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0);
            if (MapSelectionPolicy.DeferToMouseClick(source == MapIcon.ClickSource.Controller, mouse, overIcon)) return true;
            WmcContext c = panel.Context;
            uint id = a.persistentID.Id;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (shift) c.Selection.Toggle(id);
            else c.Selection.SelectOnly(id);
            c.Rescope();
            panel.Refresh();

            if (shift && nativeSelected(icon))
            {
                if (!c.Selection.Contains(id))
                {
                    CombatHUD hud = SceneSingleton<CombatHUD>.i;
                    if (hud != null && hud.aircraft != null && !hud.aircraft.disabled)
                        hud.DeSelectUnit(a);
                    else
                        SceneSingleton<DynamicMap>.i?.DeselectIcon(a);
                }
                // Suppress vanilla <ClickIcon>g__Deselect, which skips CombatHUD.DeSelectUnit while flying.
                return true;
            }
            return false;
        }

        [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
        internal static class ClickIconPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(UnitMapIcon __instance, MapIcon.ClickSource clickSource) => !Take(__instance, clickSource);
        }
    }
}
