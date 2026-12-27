using NOAvionics;
using NOAvionics.Ui;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace WingCommand
{
    /// <summary>Coordinates the in-flight wingman status display and HUD compass markers across Nuclear Option 0.35's
    /// 3D Physical HUD (<see cref="WingPhysicalHud"/>) and legacy 2D HUD fallback. Driven in LateUpdate at execution
    /// order 12 so collimation, visor docking, and compass tracking stay locked to the current frame.</summary>
    internal sealed class WingHudPanel : IWingService
    {
        private const float LegacyWidth = 176f, LegacyLineHeight = 16f, LegacyTextX = 8f;

        [DefaultExecutionOrder(12)]
        private sealed class WingHudLateDriver : MonoBehaviour
        {
            public WingHudPanel Owner;

// Unity calls LateUpdate by reflection.
#pragma warning disable IDE0051
            private void LateUpdate() => Owner?.LateTick();
#pragma warning restore IDE0051
        }

        public string Name => "HUD";

        private readonly WingHudMesh meshKit = new WingHudMesh();
        private readonly WingPhysicalHud physicalHud = new WingPhysicalHud();
        private readonly WingCompassMarkers compassMarkers = new WingCompassMarkers();
        private GameObject driverGo;

        private RectTransform legacyRoot;
        private Canvas legacyCanvas;
        private Image legacyBacking, legacyRail, legacyTopTick, legacyBottomTick, legacyRule;
        private TMP_Text legacyTitle, legacyAutopilot;
        private readonly TMP_Text[] legacyRows = new TMP_Text[FormationCatalog.MaxSlots];
        private float nextLegacyRefresh;
        private bool lateFaulted;

        public void Activate()
        {
            Reset();
            driverGo = new GameObject("WingCommand_HudLateDriver") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(driverGo);
            WingHudLateDriver driver = driverGo.AddComponent<WingHudLateDriver>();
            driver.Owner = this;
        }

        public void Deactivate() => Reset();

        public void FixedTick(float dt)
        {
        }

        public void Tick(float dt)
        {
        }

        private void LateTick()
        {
            if (lateFaulted) return;
            try
            {
                CombatHUD hud = SceneSingleton<CombatHUD>.i;
                WingService wing = WingService.Instance;
                PlayerAutopilot ap = PlayerAutopilot.Instance;
                bool hasWing = wing != null && wing.Members.Count > 0;
                bool hasAp = ap != null && ap.Session.Engaged;
                bool showPanel = Plugin.Settings.ShowHud.Value && (hasWing || hasAp);
                bool showCompass = Plugin.Settings.ShowCompassMarkers.Value && hasWing;

                HUDModeManager modeMgr = SceneSingleton<HUDModeManager>.i;
                PhysicalHUDRoot physRoot = SceneSingleton<PhysicalHUDRoot>.i;
                bool physicalActive = (modeMgr == null || modeMgr.IsPhysical3D)
                    && physRoot != null
                    && physRoot.HUDCenter != null
                    && physRoot.gameObject.activeInHierarchy;

                if (physicalActive)
                {
                    SetLegacyVisible(false);
                    Camera hudCam = physRoot.HUDOverlayCamera;
                    if (hudCam == null || !hudCam.enabled)
                    {
                        physicalHud.SetVisible(false);
                        compassMarkers.HideAll();
                        return;
                    }
                    if (showPanel) physicalHud.Update(physRoot, wing, ap, meshKit);
                    else physicalHud.SetVisible(false);

                    if (showCompass) compassMarkers.UpdatePhysical(physRoot, wing, meshKit);
                    else compassMarkers.HideAll();
                    return;
                }

                physicalHud.SetVisible(false);
                bool allowLegacy = hud != null && hud.isActiveAndEnabled && !DynamicMap.mapMaximized;
                if (showPanel && allowLegacy) UpdateLegacy(hud, wing, ap);
                else SetLegacyVisible(false);

                if (showCompass && !DynamicMap.mapMaximized) compassMarkers.UpdateLegacy(wing, meshKit);
                else compassMarkers.HideAll();
            }
            catch (System.Exception e)
            {
                lateFaulted = true;
                Plugin.Logger.LogError("[HUD] LateTick failed and HUD updates paused until mission reset: " + e);
            }
        }

        private void UpdateLegacy(CombatHUD hud, WingService wing, PlayerAutopilot ap)
        {
            Canvas c = hud.GetComponentInParent<Canvas>();
            if (c == null) return;
            if (legacyRoot == null || legacyCanvas != c)
            {
                ResetLegacy();
                BuildLegacy(hud, c);
            }
            if (!legacyRoot.gameObject.activeSelf)
            {
                legacyRoot.gameObject.SetActive(true);
                nextLegacyRefresh = 0f;
            }
            legacyRoot.anchoredPosition = new Vector2(24f + Plugin.Settings.HudX.Value, 180f + Plugin.Settings.HudY.Value);
            if (Time.unscaledTime < nextLegacyRefresh) return;
            nextLegacyRefresh = Time.unscaledTime + 0.2f;
            RefreshLegacy(wing, ap);
        }

        private void BuildLegacy(CombatHUD hud, Canvas c)
        {
            TMP_Text template = hud.GetComponentInChildren<TMP_Text>(includeInactive: true);
            if (template != null) WingUi.Font = template.font;
            legacyCanvas = c;

            var go = new GameObject("WingCommand_HudPanel", typeof(RectTransform));
            legacyRoot = go.GetComponent<RectTransform>();
            legacyRoot.SetParent(c.transform, worldPositionStays: false);
            legacyRoot.SetAsLastSibling();
            legacyRoot.anchorMin = legacyRoot.anchorMax = Vector2.zero;
            legacyRoot.pivot = Vector2.zero;

            legacyBacking = MakeRectImage(legacyRoot, "Backing", new Color(0.03f, 0.08f, 0.06f, 0.35f));
            legacyRail = MakeRectImage(legacyRoot, "LeftRail", AvTheme.Accent);
            legacyTopTick = MakeRectImage(legacyRoot, "TopTick", AvTheme.Accent);
            legacyBottomTick = MakeRectImage(legacyRoot, "BottomTick", AvTheme.Accent);
            legacyRule = MakeRectImage(legacyRoot, "HeaderRule", AvTheme.Accent);

            legacyTitle = WingUi.Label(legacyRoot, "", new Rect(LegacyTextX, -2f, LegacyWidth - 12f, LegacyLineHeight),
                AvTheme.Accent, AvTokens.FontSmall, FontStyles.Bold, TextAlignmentOptions.Left);
            legacyAutopilot = WingUi.Label(legacyRoot, "", new Rect(LegacyTextX, -2f - LegacyLineHeight, LegacyWidth - 12f, LegacyLineHeight),
                AvTheme.Accent, AvTokens.FontSmall, FontStyles.Normal, TextAlignmentOptions.Left);
            for (int i = 0; i < legacyRows.Length; i++)
                legacyRows[i] = WingUi.Label(legacyRoot, "", new Rect(LegacyTextX, -2f - LegacyLineHeight * (i + 2), LegacyWidth - 12f, LegacyLineHeight),
                    AvTheme.Accent, AvTokens.FontSmall, FontStyles.Normal, TextAlignmentOptions.Left);
        }

        private void RefreshLegacy(WingService wing, PlayerAutopilot ap)
        {
            ColorTheme ct = ThemeManager.Active != null ? ThemeManager.Active.ColorTheme : null;
            Color primary = ct != null ? new Color(ct.AllClear.r, ct.AllClear.g, ct.AllClear.b, 1f) : AvTheme.Accent;
            Color warning = ct != null ? ct.Warning : AvTheme.Warning;
            Color alert = ct != null ? ct.Alert : AvTheme.Alert;

            int n = wing != null ? Mathf.Min(wing.Members.Count, legacyRows.Length) : 0;
            FormationSelection sel = wing?.Selection;
            legacyTitle.text = WingHudText.HudHeader(sel?.Current?.Id, sel?.Current?.Name,
                sel?.Spacing.ToString(), n, Plugin.Settings?.SquadronName?.Value);
            legacyTitle.color = primary;

            string apText = ap != null && ap.Session.Engaged
                ? WingHudText.Autopilot(ap.Session.Spec, ap.Session.LateralOverride, ap.Session.VerticalOverride, ap.Nav.Index, ap.Nav.Count)
                : "";
            bool hasAp = apText.Length > 0;
            legacyAutopilot.gameObject.SetActive(hasAp);
            legacyAutopilot.text = apText;
            legacyAutopilot.color = primary;

            float cursorY = -2f - LegacyLineHeight;
            bool showRule = hasAp || n > 0;
            legacyRule.gameObject.SetActive(showRule);
            if (showRule)
            {
                PlaceTopLeft(legacyRule.rectTransform, 0f, cursorY, LegacyWidth, 1f);
                cursorY -= 3f;
            }
            if (hasAp)
            {
                PlaceTopLeft(legacyAutopilot.rectTransform, LegacyTextX, cursorY, LegacyWidth - 12f, LegacyLineHeight);
                cursorY -= LegacyLineHeight;
            }

            for (int i = 0; i < legacyRows.Length; i++)
            {
                bool active = i < n;
                legacyRows[i].gameObject.SetActive(active);
                if (!active)
                {
                    legacyRows[i].text = "";
                    continue;
                }
                WingMember m = wing.Members[i];
                string badge = WingMarkers.Badge(wing.ElementOf(m), m.Number) ?? ("A" + m.Number);
                bool behind = m.Brain.LastRejoin.FallingBehind;
                bool awacs = wing.IsAwacs(m) && !m.OnGround && m.Brain.Mind.Current != BehaviourId.Defend && m.Brain.Mind.Current != BehaviourId.React;
                string phase = WingHudText.Duty(m.Engaged, m.Recovery != null, m.Recovery != null ? m.Recovery.Intent : RecoveryIntent.Rtb, awacs)
                               ?? (m.Settle != null ? WingHudText.Settle(m.Settle.Phase) : null)
                               ?? WingHudText.Phase(m.Brain.Mind.Current, behind);
                BindingReport report = m.Brain.Pipeline.Report;
                string alertText = WingHudText.CriticalAlert(report, WingHudText.BingoTime(m.Bingo.SecondsToBingo));
                WingFrame f = wing.FrameOf(m);
                float error = f != null && m.Brain.Slot < f.Count ? (f.Slots[m.Brain.Slot].Ref.Pos - m.Last.Pos).Length : 0f;
                legacyRows[i].text = WingHudText.HudMember(badge, phase, error, alertText);
                bool isAlert = report.GcasActive || report.CollisionActive;
                bool isWarn = behind || phase == "DEFEND";
                legacyRows[i].color = isAlert ? alert : isWarn ? warning : primary;
                PlaceTopLeft(legacyRows[i].rectTransform, LegacyTextX, cursorY, LegacyWidth - 12f, LegacyLineHeight);
                cursorY -= LegacyLineHeight;
            }

            float totalHeight = Mathf.Abs(cursorY) + 2f;
            legacyRoot.sizeDelta = new Vector2(LegacyWidth, totalHeight);
            PlaceTopLeft(legacyBacking.rectTransform, 0f, 0f, LegacyWidth, totalHeight);
            PlaceTopLeft(legacyRail.rectTransform, 0f, 0f, 1.5f, totalHeight);
            PlaceTopLeft(legacyTopTick.rectTransform, 0f, 0f, 10f, 1.5f);
            PlaceTopLeft(legacyBottomTick.rectTransform, 0f, -(totalHeight - 1.5f), 10f, 1.5f);
            legacyRail.color = primary;
            legacyTopTick.color = primary;
            legacyBottomTick.color = primary;
            legacyRule.color = primary;
        }

        private void SetLegacyVisible(bool visible)
        {
            if (legacyRoot != null && legacyRoot.gameObject.activeSelf != visible) legacyRoot.gameObject.SetActive(visible);
        }

        private void ResetLegacy()
        {
            if (legacyRoot != null) Object.Destroy(legacyRoot.gameObject);
            legacyRoot = null;
            legacyCanvas = null;
            legacyBacking = null;
            legacyRail = null;
            legacyTopTick = null;
            legacyBottomTick = null;
            legacyRule = null;
            legacyTitle = null;
            legacyAutopilot = null;
            for (int i = 0; i < legacyRows.Length; i++) legacyRows[i] = null;
            nextLegacyRefresh = 0f;
        }

        private void Reset()
        {
            lateFaulted = false;
            if (driverGo != null) Object.Destroy(driverGo);
            driverGo = null;
            physicalHud.Reset();
            compassMarkers.Reset();
            ResetLegacy();
            meshKit.Dispose();
        }

        private static Image MakeRectImage(RectTransform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, worldPositionStays: false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
