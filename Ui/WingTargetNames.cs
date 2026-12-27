using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine.UI;

// Harmony calls postfixes by reflection.
#pragma warning disable IDE0051

namespace WingCommand
{
    /// <summary>Shows each wingman's element badge and callsign wherever Nuclear Option shows a multiplayer player's
    /// name: 3D Physical HUD hover and selected target, legacy 2D HUD hover and selected target, Target Cam MFD, map
    /// TargetMarker, and map icon tooltip. Real multiplayer player aircraft are never overridden.</summary>
    internal static class WingTargetNames
    {
        private static readonly AccessTools.FieldRef<PhysicalAllyInfo, Aircraft> physHoveredAlly =
            AccessTools.FieldRefAccess<PhysicalAllyInfo, Aircraft>("hoveredAlly");
        private static readonly AccessTools.FieldRef<PhysicalAllyInfo, bool> physHoverExists =
            AccessTools.FieldRefAccess<PhysicalAllyInfo, bool>("hoverIconExists");
        private static readonly AccessTools.FieldRef<PhysicalAllyInfo, TextMeshPro> physHoveredText =
            AccessTools.FieldRefAccess<PhysicalAllyInfo, TextMeshPro>("hoveredAllyInfo");

        private static readonly AccessTools.FieldRef<AllyInfo, Aircraft> legacyHoveredAlly =
            AccessTools.FieldRefAccess<AllyInfo, Aircraft>("hoveredAlly");
        private static readonly AccessTools.FieldRef<AllyInfo, bool> legacyHoverExists =
            AccessTools.FieldRefAccess<AllyInfo, bool>("hoverIconExists");
        private static readonly AccessTools.FieldRef<AllyInfo, TextMeshProUGUI> legacyHoveredText =
            AccessTools.FieldRefAccess<AllyInfo, TextMeshProUGUI>("hoveredAllyInfo");

        private static readonly AccessTools.FieldRef<PhysicalHMDCenter, Unit> hmdCachedTarget =
            AccessTools.FieldRefAccess<PhysicalHMDCenter, Unit>("cachedTarget");
        private static readonly AccessTools.FieldRef<PhysicalHMDCenter, string> hmdCachedHeader =
            AccessTools.FieldRefAccess<PhysicalHMDCenter, string>("cachedHeader");
        private static readonly AccessTools.FieldRef<PhysicalHMDCenter, TextMeshPro> hmdTargetInfo =
            AccessTools.FieldRefAccess<PhysicalHMDCenter, TextMeshPro>("targetInfo");

        private static readonly AccessTools.FieldRef<CombatHUD, List<Unit>> hudTargetList =
            AccessTools.FieldRefAccess<CombatHUD, List<Unit>>("targetList");
        private static readonly AccessTools.FieldRef<CombatHUD, TextMeshProUGUI> hudTargetInfo =
            AccessTools.FieldRefAccess<CombatHUD, TextMeshProUGUI>("targetInfo");

        private static readonly AccessTools.FieldRef<TargetScreenUI, List<Unit>> screenTargetList =
            AccessTools.FieldRefAccess<TargetScreenUI, List<Unit>>("targetList");
        private static readonly AccessTools.FieldRef<TargetScreenUI, TextMeshProUGUI> screenPilotText =
            AccessTools.FieldRefAccess<TargetScreenUI, TextMeshProUGUI>("pilotText");
        private static readonly AccessTools.FieldRef<TargetScreenUI, TextMeshProUGUI> screenTypeText =
            AccessTools.FieldRefAccess<TargetScreenUI, TextMeshProUGUI>("typeText");

        private static readonly AccessTools.FieldRef<TargetMarker, Text> markerInfoPlayer =
            AccessTools.FieldRefAccess<TargetMarker, Text>("infoPlayer");

        internal static string NameFor(Unit unit)
        {
            if (!(unit is Aircraft a) || a.Player != null) return null;
            WingService w = WingService.Instance;
            WingMember m = w?.MemberOf(a);
            if (m == null || m.Released) return null;
            string badge = WingMarkers.Badge(w.ElementOf(m), m.Number);
            WingPilot pilot = PersonnelFacade.Roster.Of(a);
            return WingTargetLabel.Format(badge, pilot?.Callsign, pilot?.Name, Plugin.Settings?.SquadronName?.Value, m.Number);
        }

        [HarmonyPatch(typeof(PhysicalAllyInfo), "UpdateAllyInfoOnHover")]
        internal static class PhysicalAllyHoverPatch
        {
            [HarmonyPostfix]
            private static void Postfix(PhysicalAllyInfo __instance)
            {
                if (!physHoverExists(__instance)) return;
                Aircraft a = physHoveredAlly(__instance);
                TextMeshPro tmp = physHoveredText(__instance);
                if (a == null || tmp == null) return;
                string label = NameFor(a);
                if (label == null) return;
                string code = a.definition != null ? a.definition.code : string.Empty;
                string wanted = label + "\n" + code + "\n\n\n ";
                if (tmp.text != wanted) tmp.text = wanted;
            }
        }

        [HarmonyPatch(typeof(AllyInfo), "UpdateAllyInfoOnHover")]
        internal static class AllyHoverPatch
        {
            [HarmonyPostfix]
            private static void Postfix(AllyInfo __instance)
            {
                if (!legacyHoverExists(__instance)) return;
                Aircraft a = legacyHoveredAlly(__instance);
                TextMeshProUGUI tmp = legacyHoveredText(__instance);
                if (a == null || tmp == null) return;
                string label = NameFor(a);
                if (label == null) return;
                string code = a.definition != null ? a.definition.code : string.Empty;
                string wanted = label + "\n" + code + "\n\n\n ";
                if (tmp.text != wanted) tmp.text = wanted;
            }
        }

        [HarmonyPatch(typeof(PhysicalHMDCenter), "UpdateTargetInfo")]
        internal static class PhysicalTargetInfoPatch
        {
            [HarmonyPostfix]
            private static void Postfix(PhysicalHMDCenter __instance)
            {
                Unit u = hmdCachedTarget(__instance);
                TextMeshPro tmp = hmdTargetInfo(__instance);
                if (u == null || tmp == null || !tmp.enabled) return;
                string label = NameFor(u);
                if (label == null) return;
                string code = u.definition != null ? u.definition.code : string.Empty;
                string wantHeader = label + "\n" + code + "\n\n\n";
                string curHeader = hmdCachedHeader(__instance);
                if (curHeader == wantHeader) return;
                string updated = WingTargetLabel.ReplaceHeader(tmp.text, curHeader, wantHeader);
                hmdCachedHeader(__instance) = wantHeader;
                tmp.text = updated;
            }
        }

        [HarmonyPatch(typeof(CombatHUD), "ShowTargetInfo")]
        internal static class LegacyTargetInfoPatch
        {
            [HarmonyPostfix]
            private static void Postfix(CombatHUD __instance, bool __result)
            {
                if (!__result) return;
                List<Unit> list = hudTargetList(__instance);
                TextMeshProUGUI info = hudTargetInfo(__instance);
                if (list == null || list.Count == 0 || info == null) return;
                string label = NameFor(list[0]);
                if (label == null) return;
                string wanted = WingTargetLabel.PrependLine(label, info.text);
                if (info.text != wanted) info.text = wanted;
            }
        }

        [HarmonyPatch(typeof(TargetScreenUI), "UpdateTargetInfo")]
        internal static class TargetScreenPatch
        {
            [HarmonyPostfix]
            private static void Postfix(TargetScreenUI __instance)
            {
                List<Unit> list = screenTargetList(__instance);
                TextMeshProUGUI pilotText = screenPilotText(__instance);
                if (list == null || list.Count == 0 || pilotText == null) return;
                string label = NameFor(list[0]);
                if (label == null) return;
                pilotText.gameObject.SetActive(true);
                string wanted = "Pilot : " + label;
                if (pilotText.text != wanted) pilotText.text = wanted;
                TextMeshProUGUI typeText = screenTypeText(__instance);
                if (typeText != null) pilotText.color = typeText.color;
            }
        }

        [HarmonyPatch(typeof(TargetMarker), "ExtraSetup")]
        internal static class MapTargetMarkerPatch
        {
            [HarmonyPostfix]
            private static void Postfix(TargetMarker __instance)
            {
                Text infoPlayer = markerInfoPlayer(__instance);
                if (infoPlayer == null) return;
                string label = NameFor(__instance.GetUnit());
                if (label == null) return;
                infoPlayer.enabled = true;
                infoPlayer.text = label;
            }
        }

        [HarmonyPatch(typeof(UnitMapIcon), "GetInfoText")]
        internal static class MapInfoTextPatch
        {
            [HarmonyPostfix]
            private static void Postfix(UnitMapIcon __instance, ref string __result)
            {
                string label = NameFor(__instance.unit);
                if (label != null) __result = (__result ?? string.Empty) + "\n" + label;
            }
        }
    }
}
