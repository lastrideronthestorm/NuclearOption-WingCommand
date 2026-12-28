using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    /// <summary>Floating vanilla-styled map HUD overlays parented to <see cref="DynamicMap.maximizedMapCanvas"/>:
    /// (1) top-center Armed Order Cue pill when a map mode or plan tool is armed, and
    /// (2) cursor quick-order context pill (<c>MOVE | ORBIT | CAP | ×</c>) opened by unarmed right-click on open map.</summary>
    internal sealed class WmcMapHud
    {
        private const float CueW = 440f, CueAwacsW = 544f, CueH = 30f, CueTop = -18f;
        private const float MenuW = 276f, MenuH = 28f;

        private Canvas hostCanvas;
        private RectTransform canvasRect;

        // Top-center floating armed cue
        private GameObject cueGo;
        private RectTransform cueRt;
        private Image cueFill, cueRail;
        private Image[] cueBorder;
        private TMP_Text cueText, cueRadText;
        private AvButton cueHere, cueCancel, cueRadMinus, cueRadPlus;
        private string lastCueText, lastCueRadText;
        private bool lastCueHere, lastCueAwacs;

        // Cursor quick-order context pill
        private GameObject menuGo;
        private RectTransform menuRect;
        private Image menuFill;
        private Image[] menuBorder;
        private AvButton menuMove, menuOrbit, menuCap, menuAwacs, menuClose;
        private bool menuOpen;
        private WmcContext menuContext;
        private GlobalPosition menuPoint;
        private float menuOpenedAt;

        public bool QuickMenuOpen => menuOpen;

        public void ShowQuickMenu(WmcContext c, GlobalPosition point, Vector2 screenPos)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.maximizedMapCanvas == null || c == null || !c.CanOrder) return;
            EnsureBuilt(map);
            menuContext = c;
            menuPoint = point;
            menuOpen = true;
            menuOpenedAt = Time.unscaledTime;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos,
                hostCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hostCanvas.worldCamera, out Vector2 local);
            Rect r = canvasRect.rect;
            float x = Mathf.Clamp(local.x + 10f, r.xMin + 8f, r.xMax - MenuW - 8f);
            float y = Mathf.Clamp(local.y - 6f, r.yMin + MenuH + 8f, r.yMax - 8f);
            menuRect.anchorMin = menuRect.anchorMax = new Vector2(0.5f, 0.5f);
            menuRect.pivot = new Vector2(0f, 1f);
            menuRect.anchoredPosition = new Vector2(x, y);

            RefreshPalette();
            if (menuAwacs != null)
            {
                WmcTactical.ScopeAwacsState(c, out bool canAwacs, out _, out _);
                menuAwacs.SetEnabled(canAwacs);
            }
            menuGo.SetActive(true);
            menuGo.transform.SetAsLastSibling();
        }

        public void HideQuickMenu()
        {
            menuOpen = false;
            menuContext = null;
            if (menuGo != null && menuGo.activeSelf) menuGo.SetActive(false);
        }

        public void Tick(WmcContext c, bool wmcVisible)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (!wmcVisible || map == null || !DynamicMap.mapMaximized || map.maximizedMapCanvas == null)
            {
                HideAll();
                return;
            }
            if (!ReferenceEquals(hostCanvas, map.maximizedMapCanvas)) EnsureBuilt(map);

            // Top-center floating Armed Order Cue pill
            bool armed = c != null && (c.Map.Mode != MapMode.Off || c.Map.Tool != PlanTool.Off);
            if (armed)
            {
                HideQuickMenu();
                string prompt = c.Map.Prompt(c.ScopeLabel) ?? "";
                bool showAwacsRad = c.Map.Tool == PlanTool.Off && c.Map.Mode == MapMode.Awacs;
                bool showHere = c.Map.Tool == PlanTool.Off && (c.Map.Mode == MapMode.Orbit || c.Map.Mode == MapMode.Hold || c.Map.Mode == MapMode.Awacs);
                if (!cueGo.activeSelf)
                {
                    cueGo.SetActive(true);
                    cueGo.transform.SetAsLastSibling();
                    RefreshPalette();
                }
                if (prompt != lastCueText)
                {
                    lastCueText = prompt;
                    cueText.text = prompt;
                }
                if (showAwacsRad)
                {
                    string radLabel = AwacsRules.OrbitShortLabel(WmcTactical.CurrentAwacsOrbitRadius(c));
                    if (radLabel != lastCueRadText)
                    {
                        lastCueRadText = radLabel;
                        cueRadText.text = radLabel;
                    }
                }
                if (showHere != lastCueHere || showAwacsRad != lastCueAwacs)
                {
                    lastCueHere = showHere;
                    lastCueAwacs = showAwacsRad;
                    float w = showAwacsRad ? CueAwacsW : CueW;
                    cueRt.sizeDelta = new Vector2(w, CueH);
                    UpdateCueBorder(w);
                    cueRadMinus.gameObject.SetActive(showAwacsRad);
                    cueRadText.gameObject.SetActive(showAwacsRad);
                    cueRadPlus.gameObject.SetActive(showAwacsRad);
                    cueHere.gameObject.SetActive(showHere);
                    AvKit.Place((RectTransform)cueCancel.transform, new Rect(w - 58f, -4f, 52f, CueH - 8f));
                    AvKit.Place((RectTransform)cueHere.transform, new Rect(w - 114f, -4f, 52f, CueH - 8f));
                    if (showAwacsRad)
                    {
                        AvKit.Place((RectTransform)cueRadMinus.transform, new Rect(w - 216f, -4f, 24f, CueH - 8f));
                        AvKit.Place(cueRadText.rectTransform, new Rect(w - 190f, 0f, 46f, CueH));
                        AvKit.Place((RectTransform)cueRadPlus.transform, new Rect(w - 142f, -4f, 24f, CueH - 8f));
                    }
                    float textRight = showAwacsRad ? 222f : showHere ? 118f : 62f;
                    AvKit.Place(cueText.rectTransform, new Rect(12f, 0f, w - 12f - textRight, CueH));
                }
            }
            else if (cueGo != null && cueGo.activeSelf)
            {
                cueGo.SetActive(false);
            }

            // Auto-close cursor quick-order pill on Esc or left-click outside
            if (menuOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    HideQuickMenu();
                }
                else if (Time.unscaledTime - menuOpenedAt > 0.08f && Input.GetMouseButtonDown(0))
                {
                    Camera cam = hostCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hostCanvas.worldCamera;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(menuRect, Input.mousePosition, cam))
                        HideQuickMenu();
                }
            }
        }

        public void HideAll()
        {
            HideQuickMenu();
            if (cueGo != null && cueGo.activeSelf) cueGo.SetActive(false);
        }

        public void RefreshPalette()
        {
            if (cueFill != null) cueFill.color = WmcVanillaTheme.Ground.WithAlpha(0.94f);
            if (cueRail != null) cueRail.color = WmcVanillaTheme.Warning;
            if (cueBorder != null)
                foreach (Image e in cueBorder)
                    if (e != null) e.color = WmcVanillaTheme.Warning.WithAlpha(0.85f);
            if (cueText != null) cueText.color = WmcVanillaTheme.TextPrimary;
            if (cueRadText != null) cueRadText.color = WmcVanillaTheme.TextAccent;
            if (cueRadMinus != null) WmcVanillaTheme.ApplyButton(cueRadMinus, WmcBtnTone.Quiet);
            if (cueRadPlus != null) WmcVanillaTheme.ApplyButton(cueRadPlus, WmcBtnTone.Quiet);
            if (cueHere != null) WmcVanillaTheme.ApplyButton(cueHere, WmcBtnTone.Primary);
            if (cueCancel != null) WmcVanillaTheme.ApplyButton(cueCancel, WmcBtnTone.Caution);

            if (menuFill != null) menuFill.color = WmcVanillaTheme.Ground.WithAlpha(0.96f);
            if (menuBorder != null)
                foreach (Image e in menuBorder)
                    if (e != null) e.color = WmcVanillaTheme.Frame;
            if (menuMove != null) WmcVanillaTheme.ApplyButton(menuMove, WmcBtnTone.Primary);
            if (menuOrbit != null) WmcVanillaTheme.ApplyButton(menuOrbit, WmcBtnTone.Default);
            if (menuCap != null) WmcVanillaTheme.ApplyButton(menuCap, WmcBtnTone.Default);
            if (menuAwacs != null) WmcVanillaTheme.ApplyButton(menuAwacs, WmcBtnTone.Default);
            if (menuClose != null) WmcVanillaTheme.ApplyButton(menuClose, WmcBtnTone.Quiet);
        }

        public void Destroy()
        {
            if (cueGo != null) Object.Destroy(cueGo);
            if (menuGo != null) Object.Destroy(menuGo);
            cueGo = null;
            cueRt = null;
            menuGo = null;
            cueFill = cueRail = menuFill = null;
            cueBorder = menuBorder = null;
            cueText = cueRadText = null;
            cueHere = cueCancel = cueRadMinus = cueRadPlus = menuMove = menuOrbit = menuCap = menuAwacs = menuClose = null;
            hostCanvas = null;
            canvasRect = null;
            menuOpen = false;
            menuContext = null;
            lastCueText = lastCueRadText = null;
            lastCueHere = lastCueAwacs = false;
        }

        private void StepAwacsRadius(int dir)
        {
            if (Plugin.Settings == null) return;
            WmcContext c = WmcPanel.Instance?.Context;
            float next = AwacsRules.StepOrbitPreset(WmcTactical.CurrentAwacsOrbitRadius(c), dir);
            Plugin.Settings.AwacsOrbitRadius.Value = next;
            Plugin.Instance?.Config.Save();
            WingService.Instance?.SetAwacsOrbitRadius(next, WmcTactical.ActiveAwacsTargetElement(c));
            lastCueRadText = null;
            WingToast.Show("AWACS orbit size: " + AwacsRules.OrbitLabel(next));
        }

        private void UpdateCueBorder(float w)
        {
            if (cueBorder == null || cueBorder.Length < 4) return;
            AvKit.Place(cueBorder[0].rectTransform, new Rect(0f, 0f, w, 1f));
            AvKit.Place(cueBorder[1].rectTransform, new Rect(0f, -(CueH - 1f), w, 1f));
            AvKit.Place(cueBorder[2].rectTransform, new Rect(0f, 0f, 1f, CueH));
            AvKit.Place(cueBorder[3].rectTransform, new Rect(w - 1f, 0f, 1f, CueH));
        }

        private void EnsureBuilt(DynamicMap map)
        {
            Destroy();
            hostCanvas = map.maximizedMapCanvas;
            canvasRect = (RectTransform)hostCanvas.transform;

            // Floating top-center cue pill
            cueGo = new GameObject("WmcArmedCuePill", typeof(RectTransform), typeof(Image));
            cueRt = (RectTransform)cueGo.transform;
            cueRt.SetParent(canvasRect, false);
            cueRt.anchorMin = cueRt.anchorMax = new Vector2(0.5f, 1f);
            cueRt.pivot = new Vector2(0.5f, 1f);
            cueRt.anchoredPosition = new Vector2(0f, CueTop);
            cueRt.sizeDelta = new Vector2(CueW, CueH);
            cueFill = cueGo.GetComponent<Image>();
            cueFill.raycastTarget = true;
            cueBorder = AvKit.Outline(cueRt, new Rect(0f, 0f, CueW, CueH), WmcVanillaTheme.Warning);
            cueRail = AvKit.Rule(cueRt, new Rect(0f, 0f, 3f, CueH), WmcVanillaTheme.Warning);
            cueText = AvKit.Label(cueRt, "", new Rect(12f, 0f, CueW - 130f, CueH),
                WmcVanillaTheme.TextPrimary, AvTokens.FontSmall, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, wrap: false);
            cueText.enableAutoSizing = true;
            cueText.fontSizeMin = 9f;
            cueText.fontSizeMax = AvTokens.FontSmall;
            cueRadMinus = AvKit.Button(cueRt, "-", new Rect(CueW - 216f, -4f, 24f, CueH - 8f), () => StepAwacsRadius(-1), 11f);
            cueRadText = AvKit.Label(cueRt, "", new Rect(CueW - 190f, 0f, 46f, CueH),
                WmcVanillaTheme.TextAccent, AvTokens.FontSmall, FontStyles.Bold, TextAlignmentOptions.Center, wrap: false);
            cueRadPlus = AvKit.Button(cueRt, "+", new Rect(CueW - 142f, -4f, 24f, CueH - 8f), () => StepAwacsRadius(1), 11f);
            cueHere = AvKit.Button(cueRt, "HERE", new Rect(CueW - 114f, -4f, 52f, CueH - 8f),
                () => WmcPanel.Instance?.Tactical?.ExecuteHere(), 10f);
            cueCancel = AvKit.Button(cueRt, "ESC", new Rect(CueW - 58f, -4f, 52f, CueH - 8f),
                () => WmcPanel.Instance?.Context?.Map.Disarm(), 10f);
            cueRadMinus.gameObject.SetActive(false);
            cueRadText.gameObject.SetActive(false);
            cueRadPlus.gameObject.SetActive(false);
            cueHere.gameObject.SetActive(false);
            cueGo.SetActive(false);

            // Cursor quick-order context pill
            menuGo = new GameObject("WmcQuickOrderPill", typeof(RectTransform), typeof(Image));
            menuRect = (RectTransform)menuGo.transform;
            menuRect.SetParent(canvasRect, false);
            menuRect.sizeDelta = new Vector2(MenuW, MenuH);
            menuFill = menuGo.GetComponent<Image>();
            menuFill.raycastTarget = true;
            menuBorder = AvKit.Outline(menuRect, new Rect(0f, 0f, MenuW, MenuH), WmcVanillaTheme.Frame);
            menuMove = AvKit.Button(menuRect, "MOVE", new Rect(4f, -3f, 58f, MenuH - 6f), () => IssueQuick(MapClick.Move), 10f);
            menuOrbit = AvKit.Button(menuRect, "ORBIT", new Rect(66f, -3f, 58f, MenuH - 6f), () => IssueQuick(MapClick.Orbit), 10f);
            menuCap = AvKit.Button(menuRect, "CAP", new Rect(128f, -3f, 52f, MenuH - 6f), () => IssueQuick(MapClick.Cap), 10f);
            menuAwacs = AvKit.Button(menuRect, "AWACS", new Rect(184f, -3f, 58f, MenuH - 6f), () => IssueQuick(MapClick.Awacs), 10f);
            menuAwacs.WithTooltip("Place AWACS orbit here (or right-drag map to set center + radius).");
            menuClose = AvKit.Button(menuRect, "×", new Rect(246f, -3f, 26f, MenuH - 6f), HideQuickMenu, 11f);
            menuGo.SetActive(false);

            RefreshPalette();
        }

        private void IssueQuick(MapClick kind)
        {
            WmcContext c = menuContext;
            GlobalPosition pt = menuPoint;
            HideQuickMenu();
            if (c == null || !c.CanOrder) return;
            WmcUi.Order(c, () =>
            {
                Waypoint at = Waypoint.At(pt.x, pt.z);
                at.Altitude = kind == MapClick.Awacs ? float.NaN : c.Draft.Altitude;
                at.Speed = c.Draft.Speed;
                WingTask task = kind == MapClick.Orbit ? WingTask.Orbit(at)
                    : kind == MapClick.Cap ? WingTask.Cap(at, AreaGuard.CapRadius)
                    : kind == MapClick.Awacs ? WingTask.AwacsOrbit(at, orbitRadius: WmcTactical.CurrentAwacsOrbitRadius(c))
                    : WingTask.Move(at);
                if (WingOrders.Run(WingOrder.Tasked(task, c.Scope)).Accepted)
                    WmcPanel.Instance?.Overlay.Ping(pt);
            });
        }
    }
}
