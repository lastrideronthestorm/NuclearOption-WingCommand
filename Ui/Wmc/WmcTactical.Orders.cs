using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    /// <summary>COMMAND's streamlined deck (3-tab redesign): target/cue bar, 6 core command buttons (2×3), 3 utility buttons +
    /// <c>MORE ▾</c> popover (specialist &amp; rotary orders only when applicable, plus RTB/RDR/EJ with 2-press confirmation), and a
    /// compact 1-row quick <c>FORM</c> / <c>SPACE</c> cycler.</summary>
    internal sealed partial class WmcTactical
    {
        private static readonly WmcBtnTone[] CoreTones =
        {
            WmcBtnTone.Primary, WmcBtnTone.Danger, WmcBtnTone.Default,
            WmcBtnTone.Default, WmcBtnTone.Caution, WmcBtnTone.Quiet,
        };

        private static readonly string[] CoreIconKeys =
        {
            "rejoin", "attack", "move", "orbit", "engage", "rtb",
        };

        private static readonly string[] SpacingShort = { "CLOSE 40m", "STD 80m", "OPEN 160m", "SPRD 350m" };

        private RectTransform cueRoot, deckRoot;
        private Image bannerRail;
        private TMP_Text bannerText, bannerHint;
        private AvButton bannerHit, here, cancel;

        private readonly AvButton[] coreBtns = new AvButton[6];
        private readonly Image[] coreIcons = new Image[6];
        private readonly bool[] coreEnabled = new bool[6];
        private readonly bool[] coreLatched = new bool[6];
        private readonly string[] coreTips = new string[6];

        private readonly AvButton[] utilBtns = new AvButton[3];
        private readonly bool[] utilEnabled = new bool[3];
        private readonly bool[] utilLatched = new bool[3];
        private readonly string[] utilTips = new string[3];
        private AvButton moreBtn;
        private AvKit.Popup morePopup;
        private readonly List<AvKit.PopupEntry> moreEntries = new List<AvKit.PopupEntry>(12);
        private readonly List<GridCell> moreCells = new List<GridCell>(12);
        private readonly ConfirmGate rtbGate = new ConfirmGate();
        private readonly ConfirmGate ejGate = new ConfirmGate();

        private AvButton formPrev, formNext, spacePrev, spaceNext;
        private TMP_Text formVal, spaceVal;
        private readonly List<FormationDefinition> shapeScratch = new List<FormationDefinition>(24);
        private int quickBarKey = int.MinValue;

        private GameObject awacsBarRoot;
        private AvButton awacsArmBtn, awacsMinusBtn, awacsPlusBtn;
        private readonly AvButton[] awacsPresetBtns = new AvButton[AwacsRules.OrbitPresets.Length];
        private TMP_Text awacsRadText;
        private int awacsBarKey = int.MinValue;

        private int bannerKey = int.MinValue;
        private uint bannerAlertId;

        // ---------------------------------------------------------------- cue / target bar

        private void BuildCue()
        {
            cueRoot = Container(page, "TacticalCue", new Rect(x, listTop, width, BezelLayout.Cue));
            float h = BezelLayout.Cue;
            bannerHit = WmcUi.Card(cueRoot, new Rect(0f, 0f, width, h), BannerClick, out _, out bannerRail);
            bannerText = WmcKit.Text(cueRoot, new Rect(10f, -2f, width - 110f, h - 4f), "row-name");
            bannerText.fontSize = 10.5f;
            bannerHint = WmcKit.Text(cueRoot, new Rect(width - 96f, -2f, 88f, h - 4f), "row-sub", TextAlignmentOptions.MidlineRight);
            bannerHint.text = "R-CLICK MAP";
            bannerHint.fontSize = 9.5f;
            bannerHint.color = WmcVanillaTheme.TextMuted;

            here = AvStyled.Button(cueRoot, new Rect(width - 122f, -2f, 56f, h - 4f), "HERE", "btn", Here);
            WmcVanillaTheme.ApplyButton(here, WmcBtnTone.Primary);
            here.WithTooltip("Orbit or hold where the scope is now.");
            ids["tac.orders.here"] = here;

            cancel = AvStyled.Button(cueRoot, new Rect(width - 62f, -2f, 58f, h - 4f), "ESC", "btn", () => last?.Map.Disarm());
            WmcVanillaTheme.ApplyButton(cancel, WmcBtnTone.Caution);
            cancel.WithTooltip("Disarm the map order (Esc does too).");
            ids["tac.orders.cancel"] = cancel;
        }

        // ---------------------------------------------------------------- streamlined deck

        private void BuildDeck()
        {
            deckRoot = Container(page, "TacticalDeck", new Rect(x, listTop, width, BezelLayout.CmdDeckH));
            RectTransform s = deckRoot;
            const float gap = 4f;

            // 6 core command buttons (2 × 3)
            float cw = (width - gap * 2f) / 3f;
            for (int i = 0; i < OrderGrid.Core.Length; i++)
            {
                int k = i;
                int row = i / 3, col = i % 3;
                GridCell cell = OrderGrid.Core[i];
                float y = -row * (BezelLayout.CmdCoreRowH + gap);
                coreBtns[i] = AvStyled.Button(s, new Rect(col * (cw + gap), y, cw, BezelLayout.CmdCoreRowH), cell.Label, "btn",
                    () => ExecuteCell(cell), AvButtonStyle.Toggle);
                coreBtns[i].WithTooltip(cell.Tip);
                WmcVanillaTheme.ApplyButton(coreBtns[i], CoreTones[k], latched: false);
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                var iconRt = (RectTransform)iconGo.transform;
                iconRt.SetParent(coreBtns[i].transform, false);
                iconRt.anchorMin = iconRt.anchorMax = iconRt.pivot = new Vector2(0f, 0.5f);
                iconRt.anchoredPosition = new Vector2(10f, 0f);
                iconRt.sizeDelta = new Vector2(13f, 13f);
                Image iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = IconFactory.Get(CoreIconKeys[i]);
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                iconImg.color = CoreIconColor(CoreTones[k], enabled: true, latched: false);
                coreIcons[i] = iconImg;
                TMP_Text btnLabel = coreBtns[i].GetComponentInChildren<TMP_Text>();
                if (btnLabel != null) btnLabel.margin = new Vector4(24f, 0f, 6f, 0f);
                coreEnabled[i] = true;
                ids[cell.Id] = coreBtns[i];
            }

            // 3 utility buttons + MORE ▾ popover
            float uy = -(2f * (BezelLayout.CmdCoreRowH + gap));
            float uw = (width - gap * 3f) / 4f;
            for (int i = 0; i < OrderGrid.Utility.Length; i++)
            {
                GridCell cell = OrderGrid.Utility[i];
                utilBtns[i] = AvStyled.Button(s, new Rect(i * (uw + gap), uy, uw, BezelLayout.CmdUtilRowH), cell.Label, "btn",
                    () => ExecuteCell(cell), AvButtonStyle.Toggle);
                utilBtns[i].WithTooltip(cell.Tip);
                WmcVanillaTheme.ApplyButton(utilBtns[i], WmcBtnTone.Quiet, latched: false);
                utilEnabled[i] = true;
                ids[cell.Id] = utilBtns[i];
            }
            moreBtn = AvStyled.Button(s, new Rect(3f * (uw + gap), uy, uw, BezelLayout.CmdUtilRowH), "MORE ›", "btn", OpenMore);
            moreBtn.WithTooltip("Specialist orders: AWACS, RTB, SPLASH, SWEEP/SCOUT, HOLD, ECM, RADAR, EJECT, and helo tasks.");
            WmcVanillaTheme.ApplyButton(moreBtn, WmcBtnTone.Quiet);
            ids["tac.orders.more"] = moreBtn;

            // Compact 1-row Formation / Spacing quick cycler
            float fy = uy - BezelLayout.CmdUtilRowH - 8f;
            BuildQuickBar(s, fy);

            // Contextual 1-click AWACS control bar (visible when AWACS-capable or active)
            float ay = fy - BezelLayout.CmdFormBarH - 6f;
            BuildAwacsBar(s, ay);

            // Popover parented to page root (never clipped)
            morePopup = new AvKit.Popup(page, width + AvScreen.SpineInset + AvTokens.Space2);
        }

        private void BuildQuickBar(RectTransform s, float y)
        {
            float h = BezelLayout.CmdFormBarH;
            Image barBg = AvKit.Panel(s, new Rect(0f, y, width, h), WmcVanillaTheme.SurfaceInert);
            barBg.raycastTarget = false;
            AvKit.Outline(s, new Rect(0f, y, width, h), WmcVanillaTheme.Hairline);

            // FORM ‹ FNGR R ›
            AvStyled.Label(s, new Rect(8f, y, 42f, h), "FORM", "metric-key");
            formPrev = AvStyled.Button(s, new Rect(50f, y - 3f, 24f, h - 6f), "‹", "btn", () => StepShape(-1), AvButtonStyle.Quiet);
            formPrev.WithTooltip("Previous formation shape in the current family.");
            WmcVanillaTheme.ApplyButton(formPrev, WmcBtnTone.Quiet);
            ids["tac.form.prev"] = formPrev;

            formVal = WmcKit.Text(s, new Rect(76f, y, 134f, h), "row-name", TextAlignmentOptions.Center);
            formVal.fontSize = 11f;

            formNext = AvStyled.Button(s, new Rect(212f, y - 3f, 24f, h - 6f), "›", "btn", () => StepShape(1), AvButtonStyle.Quiet);
            formNext.WithTooltip("Next formation shape in the current family.");
            WmcVanillaTheme.ApplyButton(formNext, WmcBtnTone.Quiet);
            ids["tac.form.next"] = formNext;

            // Divider
            AvKit.Rule(s, new Rect(244f, y - 5f, 1f, h - 10f), WmcVanillaTheme.Hairline);

            // SPACE ‹ STD 80m ›
            AvStyled.Label(s, new Rect(252f, y, 46f, h), "SPACE", "metric-key");
            spacePrev = AvStyled.Button(s, new Rect(298f, y - 3f, 24f, h - 6f), "‹", "btn", () => StepSpacing(-1), AvButtonStyle.Quiet);
            spacePrev.WithTooltip("Tighter wing spacing preset.");
            WmcVanillaTheme.ApplyButton(spacePrev, WmcBtnTone.Quiet);
            ids["tac.space.prev"] = spacePrev;

            spaceVal = WmcKit.Text(s, new Rect(324f, y, 102f, h), "row-name", TextAlignmentOptions.Center);
            spaceVal.fontSize = 11f;

            spaceNext = AvStyled.Button(s, new Rect(428f, y - 3f, 24f, h - 6f), "›", "btn", () => StepSpacing(1), AvButtonStyle.Quiet);
            spaceNext.WithTooltip("Wider wing spacing preset.");
            WmcVanillaTheme.ApplyButton(spaceNext, WmcBtnTone.Quiet);
            ids["tac.space.next"] = spaceNext;
        }

        private void BuildAwacsBar(RectTransform s, float y)
        {
            float h = BezelLayout.CmdAwacsBarH;
            RectTransform rt = Container(s, "TacticalAwacsBar", new Rect(0f, y, width, h));
            awacsBarRoot = rt.gameObject;
            Image barBg = AvKit.Panel(rt, new Rect(0f, 0f, width, h), WmcVanillaTheme.SurfaceInert);
            barBg.raycastTarget = false;
            AvKit.Outline(rt, new Rect(0f, 0f, width, h), WmcVanillaTheme.Hairline);

            awacsArmBtn = AvStyled.Button(rt, new Rect(4f, -3f, 104f, h - 6f), "AWACS", "btn", () => ExecuteCell(OrderGrid.Awacs),
                AvButtonStyle.Toggle);
            awacsArmBtn.WithTooltip("Arm AWACS placement: right-click map to place, or right-drag to set center and radius.");
            WmcVanillaTheme.ApplyButton(awacsArmBtn, WmcBtnTone.Default, latched: false);
            ids["tac.awacs.arm"] = awacsArmBtn;

            AvKit.Rule(rt, new Rect(112f, -5f, 1f, h - 10f), WmcVanillaTheme.Hairline);

            awacsRadText = WmcKit.Text(rt, new Rect(116f, 0f, 54f, h), "row-sub", TextAlignmentOptions.Center);
            awacsRadText.fontSize = 10f;
            awacsRadText.text = "ORBIT";
            awacsRadText.color = WmcVanillaTheme.TextMuted;

            for (int i = 0; i < AwacsRules.OrbitPresets.Length; i++)
            {
                int k = i;
                float radius = AwacsRules.OrbitPresets[i];
                awacsPresetBtns[i] = AvStyled.Button(rt, new Rect(172f + i * 55f, -3f, 52f, h - 6f),
                    AwacsRules.OrbitPresetLabels[i], "btn", () => SetAwacsOrbitRadius(radius), AvButtonStyle.Toggle);
                awacsPresetBtns[i].WithTooltip("Set AWACS orbit radius to " + AwacsRules.OrbitLabel(radius) + " (resizes active orbits live).");
                WmcVanillaTheme.ApplyButton(awacsPresetBtns[i], WmcBtnTone.Pill, latched: false);
                ids["tac.awacs.r" + i] = awacsPresetBtns[i];
            }

            awacsMinusBtn = AvStyled.Button(rt, new Rect(396f, -3f, 26f, h - 6f), "-", "btn", () => NudgeAwacsOrbitRadius(-1),
                AvButtonStyle.Quiet);
            awacsMinusBtn.WithTooltip("Decrease AWACS orbit radius by 1 km.");
            WmcVanillaTheme.ApplyButton(awacsMinusBtn, WmcBtnTone.Quiet);
            ids["tac.awacs.minus"] = awacsMinusBtn;

            awacsPlusBtn = AvStyled.Button(rt, new Rect(425f, -3f, 26f, h - 6f), "+", "btn", () => NudgeAwacsOrbitRadius(1),
                AvButtonStyle.Quiet);
            awacsPlusBtn.WithTooltip("Increase AWACS orbit radius by 1 km.");
            WmcVanillaTheme.ApplyButton(awacsPlusBtn, WmcBtnTone.Quiet);
            ids["tac.awacs.plus"] = awacsPlusBtn;

            awacsBarRoot.SetActive(false);
        }

        private void StepShape(int dir)
        {
            if (last == null) return;
            WmcUi.Order(last, () =>
            {
                if (dir > 0 && last.Scope.Kind == ScopeKind.Wing)
                {
                    WingCommands.NextShape();
                    return;
                }
                FormationSelection sel = last.Wing?.Selection;
                if (sel == null) return;
                sel.Suitable(shapeScratch);
                string family = sel.Current.Family;
                int count = 0;
                for (int i = 0; i < shapeScratch.Count; i++)
                    if (shapeScratch[i].Family == family) count++;
                if (count <= 0) return;
                var inFamily = new List<FormationDefinition>(count);
                for (int i = 0; i < shapeScratch.Count; i++)
                    if (shapeScratch[i].Family == family) inFamily.Add(shapeScratch[i]);
                int idx = inFamily.IndexOf(sel.Current);
                if (idx < 0) idx = 0;
                FormationDefinition target = inFamily[(idx + dir + count) % count];
                WingOrders.Run(new WingOrder { Kind = OrderKind.SetShape, Text = target.Id, Scope = last.Scope });
            });
        }

        private void StepSpacing(int dir)
        {
            if (last == null) return;
            WmcUi.Order(last, () =>
            {
                FormationSelection sel = last.Wing?.Selection;
                if (sel == null) return;
                int next = ((int)sel.Spacing + dir + 4) % 4;
                WingCommands.SetSpacing((SpacingPreset)next);
            });
        }

        private void OpenMore()
        {
            if (last == null) return;
            bool helos = HelosInScope(last);
            GridCell[] baseMore = OrderGrid.More(helos);
            moreEntries.Clear();
            moreCells.Clear();

            // Check scope radar/jam/AWACS state for dynamic labels
            bool jamming = JammingInScope(last);
            bool allJammersAwacs = AllJammersAwacsInScope(last);
            ScopeRadarState(last, out bool hasRadar, out bool radarOn);
            ScopeAwacsState(last, out bool canAwacs, out bool awacsActive, out string awacsDetail);
            string scopeKey = string.IsNullOrEmpty(last.ScopeLabel) ? "WING" : last.ScopeLabel;
            bool rtbArmed = rtbGate.IsArmed(scopeKey, Time.unscaledTime);
            bool ejArmed = ejGate.IsArmed(scopeKey, Time.unscaledTime);

            // AWACS station entry at the top of MORE ›
            moreCells.Add(OrderGrid.Awacs);
            moreEntries.Add(new AvKit.PopupEntry(
                !canAwacs ? "AWACS · N/A" : awacsActive ? "AWACS · ON STATION" : "AWACS STATION",
                !canAwacs ? awacsDetail : awacsActive ? "reposition" : "arm map",
                selected: last.Map.Mode == MapMode.Awacs || awacsActive,
                enabled: last.CanOrder && canAwacs));

            for (int i = 0; i < baseMore.Length; i++)
            {
                GridCell cell = baseMore[i];
                bool enabled = OrderGrid.Why(cell, last.CanOrder, last.Count, last.Scope.Kind != ScopeKind.Wing) == null;
                string label = cell.Label;
                string detail = cell.Map != MapMode.Off ? "arm map" : "";
                bool selected = cell.Map != MapMode.Off && last.Map.Mode == cell.Map;
                if (cell.Order == GridOrder.Rtb)
                {
                    label = rtbArmed ? "RTB? (CONFIRM)" : "RTB (Reserve)";
                    detail = rtbArmed ? "click again" : "send home";
                }
                else if (cell.Order == GridOrder.Ecm)
                {
                    label = jamming ? "ECM JAM · ON" : "ECM JAM";
                    detail = jamming ? "stop" : allJammersAwacs ? "continuous" : "60s jam";
                    selected = jamming;
                }
                moreCells.Add(cell);
                moreEntries.Add(new AvKit.PopupEntry(label, detail, selected, enabled));
            }

            // Live Radar toggle + 2-press Eject appended to popover
            int radarIdx = moreEntries.Count;
            moreEntries.Add(new AvKit.PopupEntry(
                hasRadar ? (radarOn ? "RADAR · ON" : "RADAR · EMCON") : "RADAR · N/A",
                hasRadar ? (radarOn ? "go silent" : "turn on") : "no radar",
                selected: hasRadar && radarOn,
                enabled: last.CanOrder && hasRadar));

            int ejectIdx = moreEntries.Count;
            moreEntries.Add(new AvKit.PopupEntry(
                ejArmed ? "EJECT? (CONFIRM)" : "EJECT PILOT",
                ejArmed ? "aircraft lost!" : "bail out",
                selected: ejArmed,
                enabled: last.CanOrder && last.Count > 0));

            Rect area = WmcKit.PopupArea(page, body, (RectTransform)moreBtn.transform, moreEntries.Count, scroll: null, width: 230f);
            area.x = body.x + width - 230f;
            morePopup.Show(area, moreEntries, idx =>
            {
                if (idx == radarIdx) ToggleScopeRadar(radarOn);
                else if (idx == ejectIdx) AskScopeEject(scopeKey);
                else if (idx >= 0 && idx < moreCells.Count)
                {
                    GridCell chosen = moreCells[idx];
                    if (chosen.Order == GridOrder.Rtb) AskScopeRtb(scopeKey);
                    else ExecuteCell(chosen);
                }
            });
            Transform popupTransform = page.Find("AvPopup");
            if (popupTransform != null)
            {
                WmcKit.FitAll(popupTransform as RectTransform);
                WmcVanillaTheme.SkinPopup(popupTransform.gameObject);
            }
        }

        private void AskScopeRtb(string key)
        {
            if (last == null) return;
            WmcUi.Order(last, () =>
            {
                if (!rtbGate.Press(key, Time.unscaledTime))
                {
                    WingToast.Show("Send " + key + " home? Open MORE and click RTB again");
                    return;
                }
                WingCommands.Rtb(last.Scope);
            });
        }

        private void AskScopeEject(string key)
        {
            if (last == null) return;
            WmcUi.Order(last, () =>
            {
                if (!ejGate.Press(key, Time.unscaledTime))
                {
                    WingToast.Show("Eject " + key + "? Aircraft will be lost. Open MORE and click EJECT again");
                    return;
                }
                WingOrders.Run(new WingOrder { Kind = OrderKind.Eject, Scope = last.Scope, Flag = true });
            });
        }

        private void ToggleScopeRadar(bool currentlyOn)
        {
            if (last == null) return;
            WmcUi.Order(last, () => WingOrders.Run(new WingOrder
            {
                Kind = OrderKind.SetOverride,
                Number = (int)DoctrineAxis.Radar,
                Text = currentlyOn ? "Off" : "On",
                Scope = last.Scope,
            }));
        }

        private void ExecuteCell(in GridCell cell)
        {
            if (last == null || !cell.Built) return;
            if (cell.Map != MapMode.Off)
            {
                if (last.Map.Mode == cell.Map) last.Map.Disarm();
                else last.Map.Arm(last, cell.Map);
                return;
            }
            GridOrder order = cell.Order;
            WmcUi.Order(last, () =>
            {
                WingScope scoped = last.Scope;
                switch (order)
                {
                    case GridOrder.Splash: WingCommands.Splash(scoped); break;
                    case GridOrder.Engage: WingCommands.Engage(scoped); break;
                    case GridOrder.Scout: WingCommands.ScoutAhead(scoped); break;
                    case GridOrder.Break: WingCommands.Disengage(scoped); break;
                    case GridOrder.FormUp: WingCommands.FormUp(scoped); break;
                    case GridOrder.Detach: Detach(); break;
                    case GridOrder.Rtb: WingCommands.Rtb(scoped); break;
                    case GridOrder.Refit: WingCommands.Refit(scoped); break;
                    case GridOrder.TakeOff: WingCommands.TakeOff(scoped); break;
                    case GridOrder.Rescue: WingCommands.Rescue(scoped); break;
                    case GridOrder.Ecm: WingOrders.Run(WingOrder.Of(OrderKind.Ecm, scoped)); break;
                }
            });
        }

        private void Detach()
        {
            if (last.Scope.Kind == ScopeKind.Wing)
            {
                WingToast.Show("Select the wingmen to detach");
                return;
            }
            if (!Centroid(out Vec3 c, out _)) return;
            Waypoint at = Waypoint.At(c.X, c.Z);
            at.Altitude = c.Y;
            WingOrders.Run(WingOrder.Tasked(WingTask.Orbit(at), last.Scope));
        }

        private void Here()
        {
            if (last == null) return;
            MapMode mode = last.Map.Mode;
            if (mode != MapMode.Orbit && mode != MapMode.Hold && mode != MapMode.Awacs) return;
            WmcUi.Order(last, () =>
            {
                Vec3 c, v;
                bool ok = mode == MapMode.Awacs ? AwacsCentroid(out c, out v) || Centroid(out c, out v) : Centroid(out c, out v);
                if (!ok) return;
                Waypoint at = Waypoint.At(c.X, c.Z);
                at.Altitude = mode == MapMode.Awacs ? float.NaN : c.Y;
                WingTask task = mode == MapMode.Hold ? WingTask.Hold(at, Vec3.HeadingDeg(v))
                    : mode == MapMode.Awacs ? WingTask.AwacsOrbit(at, orbitRadius: CurrentAwacsOrbitRadius(last))
                    : WingTask.Orbit(at);
                if (WingOrders.Run(WingOrder.Tasked(task, last.Scope)).Accepted) last.Map.Disarm();
            });
        }

        internal static float CurrentAwacsOrbitRadius(WmcContext c)
        {
            if (c?.Wing != null && !c.Client)
            {
                if (c.Scope.Kind == ScopeKind.Element && c.Wing.IsAwacsElement(c.Scope.Element))
                {
                    WingPlanner p = c.Wing.PlannerOf(c.Scope.Element);
                    if (p?.Current != null && p.Current.OrbitRadius > 0f) return p.Current.OrbitRadius;
                }
                if (c.Selection.Count > 0)
                {
                    foreach (WingMember m in c.Wing.Members)
                    {
                        if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                        if (!c.Selection.Contains(m.Aircraft.persistentID.Id)) continue;
                        int e = c.Wing.ElementOf(m);
                        if (!c.Wing.IsAwacsElement(e)) continue;
                        WingPlanner p = c.Wing.PlannerOf(e);
                        if (p?.Current != null && p.Current.OrbitRadius > 0f) return p.Current.OrbitRadius;
                    }
                }
                for (int e = 0; e < ElementRoster.MaxElements; e++)
                {
                    if (!c.Wing.IsAwacsElement(e)) continue;
                    WingPlanner p = c.Wing.PlannerOf(e);
                    if (p?.Current != null && p.Current.OrbitRadius > 0f) return p.Current.OrbitRadius;
                }
            }
            return WingConfig.DefaultAwacsOrbitRadius;
        }

        internal static int ActiveAwacsTargetElement(WmcContext c) =>
            c?.Wing != null && !c.Client && c.Scope.Kind == ScopeKind.Element && c.Wing.IsAwacsElement(c.Scope.Element)
                ? c.Scope.Element
                : -1;

        private void SetAwacsOrbitRadius(float radius)
        {
            if (Plugin.Settings == null) return;
            float r = AwacsRules.ClampOrbitRadius(radius);
            Plugin.Settings.AwacsOrbitRadius.Value = r;
            Plugin.Instance?.Config.Save();
            last?.Wing?.SetAwacsOrbitRadius(r, ActiveAwacsTargetElement(last));
            awacsBarKey = int.MinValue;
            WingToast.Show("AWACS orbit size: " + AwacsRules.OrbitLabel(r));
        }

        private void NudgeAwacsOrbitRadius(int dir)
        {
            float next = AwacsRules.NudgeOrbitRadius(CurrentAwacsOrbitRadius(last), dir);
            SetAwacsOrbitRadius(next);
        }

        private bool AwacsCentroid(out Vec3 pos, out Vec3 vel)
        {
            pos = vel = Vec3.Zero;
            if (last?.Wing == null) return false;
            int n = 0;
            bool wingScope = last.Scope.Kind == ScopeKind.Wing;
            foreach (WingMember m in last.Wing.Members)
            {
                if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                uint id = m.Aircraft.persistentID.Id;
                int i = WingRows.IndexOf(last.Rows, last.Count, id);
                if (i < 0 || !InScope(last, last.Rows[i])) continue;
                AwacsCapability cap = WingService.AwacsCapabilityOf(m.Aircraft);
                if (wingScope ? cap != AwacsCapability.DedicatedAwacs : cap == AwacsCapability.None) continue;
                pos += m.Last.Pos;
                vel += m.Last.Vel;
                n++;
            }
            if (n == 0) return false;
            pos *= 1f / n;
            vel *= 1f / n;
            return true;
        }

        private bool Centroid(out Vec3 pos, out Vec3 vel)
        {
            pos = vel = Vec3.Zero;
            if (last?.Wing == null) return false;
            int n = 0;
            foreach (WingMember m in last.Wing.Members)
            {
                if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                uint id = m.Aircraft.persistentID.Id;
                int i = WingRows.IndexOf(last.Rows, last.Count, id);
                if (i < 0 || !InScope(last, last.Rows[i])) continue;
                pos += m.Last.Pos;
                vel += m.Last.Vel;
                n++;
            }
            if (n == 0) return false;
            pos *= 1f / n;
            vel *= 1f / n;
            return true;
        }

        private void BannerClick()
        {
            if (last == null || last.Map.Mode != MapMode.Off || bannerAlertId == 0u) return;
            WmcMap.Center(WmcContext.UnitOf(bannerAlertId));
            last.Selection.SelectOnly(bannerAlertId);
            last.Rescope();
        }

        private void RefreshDeck(WmcContext c)
        {
            RefreshBanner(c);
            bool scoped = c.Scope.Kind != ScopeKind.Wing;

            for (int i = 0; i < OrderGrid.Core.Length; i++)
            {
                GridCell cell = OrderGrid.Core[i];
                string why = OrderGrid.Why(cell, c.CanOrder, c.Count, scoped);
                bool on = why == null;
                bool latched = cell.Map != MapMode.Off && c.Map.Mode == cell.Map;
                string tip = why ?? cell.Tip;
                bool stateChanged = false;
                if (on != coreEnabled[i] || !ReferenceEquals(tip, coreTips[i]))
                {
                    if (on != coreEnabled[i]) stateChanged = true;
                    coreEnabled[i] = on;
                    coreTips[i] = tip;
                    coreBtns[i].SetEnabled(on);
                    coreBtns[i].WithTooltip(tip);
                }
                if (latched != coreLatched[i])
                {
                    stateChanged = true;
                    coreLatched[i] = latched;
                    coreBtns[i].SetLatched(latched);
                    WmcVanillaTheme.ApplyButton(coreBtns[i], CoreTones[i], latched);
                }
                if (stateChanged && coreIcons[i] != null)
                    coreIcons[i].color = CoreIconColor(CoreTones[i], on, latched);
            }

            for (int i = 0; i < OrderGrid.Utility.Length; i++)
            {
                GridCell cell = OrderGrid.Utility[i];
                string why = OrderGrid.Why(cell, c.CanOrder, c.Count, scoped);
                bool on = why == null;
                bool latched = cell.Map != MapMode.Off && c.Map.Mode == cell.Map;
                string tip = why ?? cell.Tip;
                if (on != utilEnabled[i] || !ReferenceEquals(tip, utilTips[i]))
                {
                    utilEnabled[i] = on;
                    utilTips[i] = tip;
                    utilBtns[i].SetEnabled(on);
                    utilBtns[i].WithTooltip(tip);
                }
                if (latched != utilLatched[i])
                {
                    utilLatched[i] = latched;
                    utilBtns[i].SetLatched(latched);
                    WmcVanillaTheme.ApplyButton(utilBtns[i], WmcBtnTone.Quiet, latched);
                }
            }

            RefreshQuickBar(c);
            RefreshAwacsBar(c);
        }

        private void RefreshAwacsBar(WmcContext c)
        {
            if (awacsBarRoot == null) return;
            ScopeAwacsState(c, out bool canAwacs, out bool awacsActive, out _);
            bool anyActive = c.Wing != null && !c.Client && c.Wing.HasActiveAwacs;
            bool show = canAwacs || awacsActive || anyActive;
            if (awacsBarRoot.activeSelf != show) awacsBarRoot.SetActive(show);
            if (!show) return;

            bool armedAwacs = c.Map.Mode == MapMode.Awacs;
            float curR = CurrentAwacsOrbitRadius(c);
            int key = (c.CanOrder ? 1 : 0) | (canAwacs ? 2 : 0) | (awacsActive ? 4 : 0)
                | (anyActive ? 8 : 0) | (armedAwacs ? 16 : 0) | (Mathf.RoundToInt(curR) << 5);
            if (key == awacsBarKey) return;
            awacsBarKey = key;

            bool canArm = c.CanOrder && canAwacs;
            awacsArmBtn.SetText(awacsActive ? "AWACS · ON" : "AWACS");
            awacsArmBtn.SetEnabled(canArm);
            awacsArmBtn.SetLatched(armedAwacs);
            WmcVanillaTheme.ApplyButton(awacsArmBtn, armedAwacs || awacsActive ? WmcBtnTone.Primary : WmcBtnTone.Default, armedAwacs);

            bool canSize = c.CanOrder && (canAwacs || awacsActive || anyActive);
            int presetIdx = AwacsRules.PresetIndex(curR);
            for (int i = 0; i < awacsPresetBtns.Length; i++)
            {
                bool activePreset = i == presetIdx;
                awacsPresetBtns[i].SetEnabled(canSize);
                awacsPresetBtns[i].SetLatched(activePreset);
                WmcVanillaTheme.ApplyButton(awacsPresetBtns[i], WmcBtnTone.Pill, activePreset);
            }

            if (presetIdx >= 0)
            {
                WmcKit.Set(awacsRadText, "ORBIT");
                awacsRadText.color = WmcVanillaTheme.TextMuted;
            }
            else
            {
                WmcKit.Set(awacsRadText, AwacsRules.OrbitShortLabel(curR));
                awacsRadText.color = WmcVanillaTheme.TextAccent;
            }
            awacsMinusBtn.SetEnabled(canSize && curR > AwacsRules.MinOrbitRadius + 50f);
            awacsPlusBtn.SetEnabled(canSize && curR < AwacsRules.MaxOrbitRadius - 50f);
        }

        private void RefreshQuickBar(WmcContext c)
        {
            FormationSelection sel = c.Wing != null && !c.Client ? c.Wing.Selection : null;
            int spacing = sel != null ? (int)sel.Spacing : -1;
            string shapeId = sel?.Current?.Id;
            string shapeName = sel?.Current?.Name;
            int key = (spacing + 2) * 100003 + (shapeId?.GetHashCode() ?? 0) + (c.CanOrder ? 1 : 0);
            if (key == quickBarKey) return;
            quickBarKey = key;

            WmcKit.Set(formVal, sel != null ? WmcWords.Shape(shapeId, shapeName) : WmcText.Unknown);
            WmcKit.Set(spaceVal, spacing >= 0 && spacing < SpacingShort.Length ? SpacingShort[spacing] : WmcText.Unknown);
            bool can = c.CanOrder && sel != null;
            formPrev.SetEnabled(can);
            formNext.SetEnabled(can);
            spacePrev.SetEnabled(can);
            spaceNext.SetEnabled(can);
        }

        private void RefreshBanner(WmcContext c)
        {
            MapMode mode = c.Map.Mode;
            bool armed = mode != MapMode.Off;
            uint alertId = !armed && alertCount > 0 ? alerts[0].Id : 0u;
            int key = armed ? 1000 + (int)mode : alertId != 0u ? 2000 + (int)alerts[0].Kind * 97 + (int)(alertId % 997u)
                : 3000 + (c.ScopeLabel?.GetHashCode() ?? 0) % 997 + WmcScopeRow.Count(c) * 13;
            here.gameObject.SetActive(armed && (mode == MapMode.Orbit || mode == MapMode.Hold || mode == MapMode.Awacs));
            cancel.gameObject.SetActive(armed);
            bannerHint.gameObject.SetActive(!armed && alertId == 0u);
            if (key == bannerKey) return;
            bannerKey = key;
            bannerAlertId = alertId;
            if (armed)
            {
                bannerText.text = WmcWords.Banner(mode);
                WmcUi.SetRail(bannerRail, "armed");
            }
            else if (alertId != 0u)
            {
                bannerText.text = AlertLine(alerts[0], c);
                WmcUi.SetRail(bannerRail, alerts[0].Kind <= AlertKind.Damaged ? "danger" : "armed");
            }
            else
            {
                bannerText.text = "ORDERS → " + WmcWords.ScopeText(c.ScopeLabel, WmcScopeRow.Count(c));
                WmcUi.SetRail(bannerRail, "ready");
            }
            bannerHit.SetEnabled(!armed && alertId != 0u);
        }

        private static Color CoreIconColor(WmcBtnTone tone, bool enabled, bool latched)
        {
            if (!enabled) return WmcVanillaTheme.TextMuted;
            if (latched) return Color.white;
            switch (tone)
            {
                case WmcBtnTone.Danger: return Color.Lerp(WmcVanillaTheme.Alert, Color.white, 0.35f);
                case WmcBtnTone.Caution: return Color.Lerp(WmcVanillaTheme.Warning, Color.white, 0.35f);
                case WmcBtnTone.Quiet: return WmcVanillaTheme.TextDim;
                default: return WmcVanillaTheme.TextPrimary;
            }
        }

        private static bool AllJammersAwacsInScope(WmcContext c)
        {
            if (c.Wing == null || c.Client) return false;
            int jammers = 0;
            foreach (WingMember m in c.Wing.Members)
            {
                if (m.Released || !m.Alive || m.OnGround || (object)m.Aircraft == null) continue;
                int i = WingRows.IndexOf(c.Rows, c.Count, m.Aircraft.persistentID.Id);
                if (i < 0 || !InScope(c, c.Rows[i]) || !m.Jammer.HasJammer(m.Aircraft)) continue;
                jammers++;
                if (!c.Wing.IsAwacs(m)) return false;
            }
            return jammers > 0;
        }

        private static bool JammingInScope(WmcContext c)
        {
            if (c.Wing == null || c.Client) return false;
            foreach (WingMember m in c.Wing.Members)
            {
                if (float.IsNaN(m.JamUntil) || (object)m.Aircraft == null) continue;
                int i = WingRows.IndexOf(c.Rows, c.Count, m.Aircraft.persistentID.Id);
                if (i >= 0 && InScope(c, c.Rows[i])) return true;
            }
            return false;
        }

        private static void ScopeRadarState(WmcContext c, out bool anyRadar, out bool anyOn)
        {
            anyRadar = false;
            anyOn = false;
            if (c.Wing == null || c.Client) return;
            foreach (WingMember m in c.Wing.Members)
            {
                if (m.Released || (object)m.Aircraft == null) continue;
                int i = WingRows.IndexOf(c.Rows, c.Count, m.Aircraft.persistentID.Id);
                if (i < 0 || !InScope(c, c.Rows[i])) continue;
                if (m.Aircraft.radar is Radar)
                {
                    anyRadar = true;
                    if (c.Wing.DoctrineFor(m).Radar == RadarPolicy.On) anyOn = true;
                }
            }
        }

        internal static bool ScopeAwacsState(WmcContext c, out bool canAssign, out bool active, out string detail)
        {
            canAssign = false;
            active = false;
            detail = "no radar";
            if (c == null || c.Wing == null || c.Client) return false;

            int inScope = 0;
            int activeCount = 0;
            int dedicatedCount = 0;
            int dedicatedActiveCount = 0;
            bool anyDedicated = false;
            bool anyDirectional = false;
            foreach (WingMember m in c.Wing.Members)
            {
                if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                int i = WingRows.IndexOf(c.Rows, c.Count, m.Aircraft.persistentID.Id);
                if (i < 0 || !InScope(c, c.Rows[i])) continue;
                inScope++;
                bool isAwacs = c.Wing.IsAwacs(m);
                if (isAwacs) activeCount++;
                AwacsCapability cap = WingService.AwacsCapabilityOf(m.Aircraft);
                if (cap == AwacsCapability.DedicatedAwacs)
                {
                    anyDedicated = true;
                    dedicatedCount++;
                    if (isAwacs) dedicatedActiveCount++;
                }
                else if (cap == AwacsCapability.DirectionalRadar) anyDirectional = true;
            }
            if (inScope == 0)
            {
                detail = "no wingmen";
                return false;
            }
            if (c.Scope.Kind == ScopeKind.Wing)
            {
                canAssign = anyDedicated;
                if (!canAssign) detail = anyDirectional ? "need radome" : "no radar";
                active = dedicatedCount > 0 && dedicatedActiveCount == dedicatedCount;
            }
            else
            {
                canAssign = anyDedicated || anyDirectional;
                if (!canAssign) detail = "no radar";
                active = activeCount > 0 && activeCount == inScope;
            }
            return canAssign;
        }

        private static bool HelosInScope(WmcContext c)
        {
            if (c.Wing == null || c.Client) return false;
            foreach (WingMember m in c.Wing.Members)
            {
                if (m.Released || (object)m.Aircraft == null || m.Profile == null || m.Profile.Class == AirframeClass.FixedWing) continue;
                int i = WingRows.IndexOf(c.Rows, c.Count, m.Aircraft.persistentID.Id);
                if (i >= 0 && InScope(c, c.Rows[i])) return true;
            }
            return false;
        }
    }
}
