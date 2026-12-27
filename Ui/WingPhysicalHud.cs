using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WingCommand
{
    /// <summary>Integrated 3D Physical HUD wingman status block rendered on Nuclear Option 0.35's HUD overlay layer
    /// (Layer 9) with a bracketed two-tier micro-header, right-aligned tabular columns, semantic hollow vector status
    /// glyphs, delicate corner-tick framing, calm auto-dimming in steady formation, and visor docking.</summary>
    internal sealed class WingPhysicalHud
    {
        private const float FallbackHalfHeight = 46.63f;
        private const float DockSpeed = 4f;
        private const float PulseHz = 2.5f;

        private GameObject rootGo;
        private Transform rootTransform;
        private Transform boundHudCenter;
        private TextMeshPro templateRef;

        private MeshRenderer topCornerH;
        private MeshRenderer topCornerV;
        private MeshRenderer botCornerH;
        private MeshRenderer botCornerV;
        private MeshRenderer headerRule;
        private MeshRenderer headerLeader;

        private TextMeshPro headerText;
        private TextMeshPro autopilotText;

        private readonly MeshFilter[] rowPipFilters = new MeshFilter[FormationCatalog.MaxSlots];
        private readonly MeshRenderer[] rowPips = new MeshRenderer[FormationCatalog.MaxSlots];
        private readonly TextMeshPro[] rowBadges = new TextMeshPro[FormationCatalog.MaxSlots];
        private readonly TextMeshPro[] rowPhases = new TextMeshPro[FormationCatalog.MaxSlots];
        private readonly TextMeshPro[] rowDists = new TextMeshPro[FormationCatalog.MaxSlots];
        private readonly TextMeshPro[] rowAlerts = new TextMeshPro[FormationCatalog.MaxSlots];

        private string lastHeader = "";
        private string lastAp = "";
        private readonly string[] lastBadges = new string[FormationCatalog.MaxSlots];
        private readonly string[] lastPhases = new string[FormationCatalog.MaxSlots];
        private readonly string[] lastDists = new string[FormationCatalog.MaxSlots];
        private readonly string[] lastAlerts = new string[FormationCatalog.MaxSlots];
        private readonly WingHudText.HudGlyph[] lastGlyphs = new WingHudText.HudGlyph[FormationCatalog.MaxSlots];
        private readonly Color[] rowBaseColors = new Color[FormationCatalog.MaxSlots];
        private readonly Color[] pipBaseColors = new Color[FormationCatalog.MaxSlots];
        private readonly bool[] rowPulse = new bool[FormationCatalog.MaxSlots];

        private int lastMemberCount = -1;
        private bool lastHasAp;
        private bool anyNonSlot;
        private bool anyAlert;
        private float lastStateChangeTime;

        private float bodySize;
        private float rowStep;
        private float headerStep;
        private float lineThick;
        private float tickLen;
        private float pipSize;
        private float textOffsetX;
        private float colBadgeX;
        private float colPhaseX;
        private float colDistRightX;
        private float colAlertX;
        private float panelBaseWidth;
        private float panelWidth;
        private float ruleGap;
        private float halfHeight = FallbackHalfHeight;
        private float lastTotalHeight;
        private bool hasGaugeAnchor;
        private float gaugeAnchorX;
        private float gaugeTopY;
        private float dockProgress;
        private bool isDockedToHmd;
        private bool styleDirty = true;
        private bool forceRefresh = true;
        private float nextRefresh;

        private Color primaryColor = new Color(0.55f, 1f, 0.85f, 1f);
        private Color warningColor = new Color(1f, 0.82f, 0.25f, 1f);
        private Color alertColor = new Color(1f, 0.28f, 0.22f, 1f);

        private bool subscribed;

        public void SetVisible(bool visible)
        {
            if (rootGo != null && rootGo.activeSelf != visible) rootGo.SetActive(visible);
        }

        public void Update(PhysicalHUDRoot hudRoot, WingService wing, PlayerAutopilot ap, WingHudMesh meshKit)
        {
            Transform hudCenter = hudRoot.HUDCenter;
            if (hudCenter == null)
            {
                SetVisible(false);
                return;
            }
            if (rootGo == null || boundHudCenter != hudCenter)
            {
                Reset();
                Build(hudRoot, meshKit);
            }
            if (rootGo == null) return;
            if (!rootGo.activeSelf)
            {
                rootGo.SetActive(true);
                forceRefresh = true;
            }

            if (styleDirty)
            {
                styleDirty = false;
                ApplyMetricsAndTheme(hudRoot);
                forceRefresh = true;
            }

            if (forceRefresh || Time.unscaledTime >= nextRefresh)
            {
                forceRefresh = false;
                nextRefresh = Time.unscaledTime + 0.2f;
                RefreshData(wing, ap, meshKit);
            }

            ApplyDynamicColors(lastMemberCount > 0 ? lastMemberCount : 0);
            UpdatePlacementAndDocking(hudRoot, wing);
        }

        public void Reset()
        {
            Unsubscribe();
            if (rootGo != null) Object.Destroy(rootGo);
            rootGo = null;
            rootTransform = null;
            boundHudCenter = null;
            templateRef = null;
            topCornerH = null;
            topCornerV = null;
            botCornerH = null;
            botCornerV = null;
            headerRule = null;
            headerLeader = null;
            headerText = null;
            autopilotText = null;
            for (int i = 0; i < rowBadges.Length; i++)
            {
                rowPipFilters[i] = null;
                rowPips[i] = null;
                rowBadges[i] = null;
                rowPhases[i] = null;
                rowDists[i] = null;
                rowAlerts[i] = null;
                lastBadges[i] = "";
                lastPhases[i] = "";
                lastDists[i] = "";
                lastAlerts[i] = "";
                lastGlyphs[i] = (WingHudText.HudGlyph)255;
                rowPulse[i] = false;
            }
            lastHeader = "";
            lastAp = "";
            lastMemberCount = -1;
            lastHasAp = false;
            anyNonSlot = false;
            anyAlert = false;
            lastStateChangeTime = 0f;
            lastTotalHeight = 0f;
            hasGaugeAnchor = false;
            gaugeAnchorX = 0f;
            gaugeTopY = 0f;
            dockProgress = 0f;
            isDockedToHmd = false;
            styleDirty = true;
            forceRefresh = true;
            nextRefresh = 0f;
        }

        private void Build(PhysicalHUDRoot hudRoot, WingHudMesh meshKit)
        {
            Transform hudCenter = hudRoot.HUDCenter;
            PhysicalHUDCenter hudCenterCtrl = hudRoot.HUDCenterController;
            boundHudCenter = hudCenter;
            templateRef = WingHudMesh.FindHudTextTemplate(hudRoot);
            int layer = WingHudMesh.ResolveHudLayer(hudRoot, templateRef);

            rootGo = new GameObject("WingCommand_PhysicalHud");
            rootGo.layer = layer;
            rootTransform = rootGo.transform;
            rootTransform.SetParent(hudCenter, worldPositionStays: false);
            rootTransform.localPosition = Vector3.zero;
            rootTransform.localRotation = Quaternion.identity;
            rootTransform.localScale = Vector3.one;

            Mesh quad = meshKit.QuadMesh;
            topCornerH = meshKit.CreateMeshRenderer(rootTransform, "TopCornerH", quad, layer, hudCenterCtrl);
            topCornerV = meshKit.CreateMeshRenderer(rootTransform, "TopCornerV", quad, layer, hudCenterCtrl);
            botCornerH = meshKit.CreateMeshRenderer(rootTransform, "BotCornerH", quad, layer, hudCenterCtrl);
            botCornerV = meshKit.CreateMeshRenderer(rootTransform, "BotCornerV", quad, layer, hudCenterCtrl);
            headerRule = meshKit.CreateMeshRenderer(rootTransform, "HeaderRule", quad, layer, hudCenterCtrl);
            headerLeader = meshKit.CreateMeshRenderer(rootTransform, "HeaderLeader", quad, layer, hudCenterCtrl);

            headerText = WingHudMesh.CreateHudText(rootTransform, "Header", templateRef, layer, TextAlignmentOptions.MidlineLeft);
            headerText.rectTransform.pivot = new Vector2(0f, 0.5f);
            headerText.fontStyle = FontStyles.Normal;

            autopilotText = WingHudMesh.CreateHudText(rootTransform, "Autopilot", templateRef, layer, TextAlignmentOptions.MidlineLeft);
            autopilotText.rectTransform.pivot = new Vector2(0f, 0.5f);
            autopilotText.fontStyle = FontStyles.Normal;

            for (int i = 0; i < rowBadges.Length; i++)
            {
                rowPips[i] = meshKit.CreateMeshRenderer(rootTransform, "Glyph" + i, meshKit.HollowDiamondMesh, layer, hudCenterCtrl);
                rowPipFilters[i] = rowPips[i].GetComponent<MeshFilter>();
                rowPips[i].transform.localRotation = Quaternion.identity;
                rowPips[i].gameObject.SetActive(false);

                rowBadges[i] = MakeRowText("Badge" + i, layer, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f));
                rowPhases[i] = MakeRowText("Phase" + i, layer, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f));
                rowDists[i] = MakeRowText("Dist" + i, layer, TextAlignmentOptions.MidlineRight, new Vector2(1f, 0.5f));
                rowAlerts[i] = MakeRowText("Alert" + i, layer, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f));
                lastGlyphs[i] = (WingHudText.HudGlyph)255;
            }

            lastStateChangeTime = Time.unscaledTime;
            Subscribe();
            styleDirty = true;
            forceRefresh = true;
        }

        private TextMeshPro MakeRowText(string name, int layer, TextAlignmentOptions align, Vector2 pivot)
        {
            TextMeshPro tmp = WingHudMesh.CreateHudText(rootTransform, name, templateRef, layer, align);
            tmp.rectTransform.pivot = pivot;
            tmp.fontStyle = FontStyles.Normal;
            tmp.rectTransform.sizeDelta = new Vector2(20f, 3f);
            tmp.gameObject.SetActive(false);
            return tmp;
        }

        private void ApplyMetricsAndTheme(PhysicalHUDRoot hudRoot)
        {
            if (templateRef == null) templateRef = WingHudMesh.FindHudTextTemplate(hudRoot);
            WingHudMesh.SampleHudColors(templateRef, out primaryColor, out warningColor, out alertColor);

            float rawHalfH = hudRoot.CollimatedHalfHeight;
            halfHeight = rawHalfH > 1f ? rawHalfH : FallbackHalfHeight;
            float textFactor = Mathf.Clamp(PhysicalHUDScaling.TextFactor, 0.75f, 1.5f);

            Transform hudCenter = hudRoot.HUDCenter;
            float scaleRatio = 1f;
            if (templateRef != null && hudCenter != null && Mathf.Abs(hudCenter.lossyScale.y) > 1e-4f)
                scaleRatio = Mathf.Abs(templateRef.transform.lossyScale.y) / Mathf.Abs(hudCenter.lossyScale.y);

            float unscaledSample = templateRef != null
                ? (templateRef.fontSize * scaleRatio) / Mathf.Max(0.5f, textFactor)
                : halfHeight * 0.20f;
            float authoredBodySize = Mathf.Clamp(unscaledSample * 0.90f, halfHeight * 0.14f, halfHeight * 0.24f);
            bodySize = authoredBodySize * textFactor;
            rowStep = bodySize * 0.155f;
            headerStep = rowStep * 0.85f;
            lineThick = Mathf.Max(0.075f, halfHeight * 0.0020f);
            tickLen = Mathf.Max(0.65f, halfHeight * 0.018f);
            pipSize = Mathf.Max(0.38f, rowStep * 0.36f);
            textOffsetX = Mathf.Max(0.95f, pipSize * 2.15f);
            ruleGap = lineThick * 2.6f;

            float charW = bodySize * 0.068f;
            colBadgeX = textOffsetX;
            colPhaseX = colBadgeX + charW * 3.1f;
            colDistRightX = colPhaseX + charW * 11.2f;
            colAlertX = colDistRightX + charW * 1.1f;
            panelBaseWidth = colDistRightX + charW * 0.4f;

            headerText.fontSize = bodySize * 0.80f;
            autopilotText.fontSize = bodySize;
            for (int i = 0; i < rowBadges.Length; i++)
            {
                rowBadges[i].fontSize = bodySize;
                rowPhases[i].fontSize = bodySize;
                rowDists[i].fontSize = bodySize;
                rowAlerts[i].fontSize = bodySize;
            }
        }

        private void RefreshData(WingService wing, PlayerAutopilot ap, WingHudMesh meshKit)
        {
            int n = wing != null ? Mathf.Min(wing.Members.Count, rowBadges.Length) : 0;
            FormationSelection sel = wing?.Selection;
            string header = WingHudText.HudHeader(sel?.Current?.Id, sel?.Current?.Name, sel?.Spacing.ToString(), n,
                Plugin.Settings?.SquadronName?.Value);
            bool layoutChanged = false;
            bool stateChanged = false;

            if (header != lastHeader)
            {
                lastHeader = header;
                headerText.text = header;
                headerText.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: false);
                layoutChanged = true;
                stateChanged = true;
            }

            string apLine = ap != null && ap.Session.Engaged
                ? WingHudText.Autopilot(ap.Session.Spec, ap.Session.LateralOverride, ap.Session.VerticalOverride, ap.Nav.Index, ap.Nav.Count)
                : "";
            bool hasAp = apLine.Length > 0;
            if (apLine != lastAp)
            {
                lastAp = apLine;
                autopilotText.text = apLine;
                if (hasAp) autopilotText.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: false);
                layoutChanged = true;
                stateChanged = true;
            }
            if (autopilotText.gameObject.activeSelf != hasAp)
            {
                autopilotText.gameObject.SetActive(hasAp);
                layoutChanged = true;
                stateChanged = true;
            }

            bool hasMultiElement = false;
            for (int i = 0; i < n; i++)
            {
                if (wing.ElementOf(wing.Members[i]) != 0)
                {
                    hasMultiElement = true;
                    break;
                }
            }

            bool nonSlot = false;
            bool alerts = false;

            for (int i = 0; i < rowBadges.Length; i++)
            {
                bool active = i < n;
                if (rowBadges[i].gameObject.activeSelf != active)
                {
                    rowPips[i].gameObject.SetActive(active);
                    rowBadges[i].gameObject.SetActive(active);
                    rowPhases[i].gameObject.SetActive(active);
                    rowDists[i].gameObject.SetActive(active);
                    rowAlerts[i].gameObject.SetActive(active);
                    layoutChanged = true;
                    stateChanged = true;
                }
                if (!active)
                {
                    rowPulse[i] = false;
                    continue;
                }

                WingMember m = wing.Members[i];
                int element = wing.ElementOf(m);
                string badge = WingMarkers.Badge(element, m.Number) ?? ("A" + m.Number);
                bool behind = m.Brain.LastRejoin.FallingBehind;
                bool awacs = wing.IsAwacs(m) && !m.OnGround && m.Brain.Mind.Current != BehaviourId.Defend && m.Brain.Mind.Current != BehaviourId.React;
                string phase = WingHudText.Duty(m.Engaged, m.Recovery != null, m.Recovery != null ? m.Recovery.Intent : RecoveryIntent.Rtb, awacs)
                               ?? (m.Settle != null ? WingHudText.Settle(m.Settle.Phase) : null)
                               ?? WingHudText.Phase(m.Brain.Mind.Current, behind);
                BindingReport report = m.Brain.Pipeline.Report;
                string alertText = WingHudText.CriticalAlert(report, WingHudText.BingoTime(m.Bingo.SecondsToBingo));
                WingFrame f = wing.FrameOf(m);
                float error = f != null && m.Brain.Slot < f.Count ? (f.Slots[m.Brain.Slot].Ref.Pos - m.Last.Pos).Length : 0f;
                string distText = WingHudText.FormatDistanceCompact(error);

                bool isAlert = report.GcasActive || report.CollisionActive;
                bool isWarn = behind || phase == "DEFEND";
                if (phase != "SLOT") nonSlot = true;
                if (isAlert || isWarn || alertText.Length > 0) alerts = true;

                if (badge != lastBadges[i])
                {
                    lastBadges[i] = badge;
                    rowBadges[i].text = badge;
                }
                if (phase != lastPhases[i])
                {
                    lastPhases[i] = phase;
                    rowPhases[i].text = phase;
                    stateChanged = true;
                }
                if (distText != lastDists[i])
                {
                    lastDists[i] = distText;
                    rowDists[i].text = distText;
                }
                if (alertText != lastAlerts[i])
                {
                    lastAlerts[i] = alertText;
                    rowAlerts[i].text = alertText;
                    if (alertText.Length > 0) rowAlerts[i].ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: false);
                    layoutChanged = true;
                    stateChanged = true;
                }

                WingHudText.HudGlyph glyph = WingHudText.GlyphFor(phase, isAlert);
                if (glyph != lastGlyphs[i])
                {
                    lastGlyphs[i] = glyph;
                    rowPipFilters[i].sharedMesh = meshKit.MeshForGlyph(glyph);
                }

                rowPulse[i] = isAlert || phase == "DEFEND";
                rowBaseColors[i] = isAlert ? alertColor : isWarn ? warningColor : primaryColor;
                pipBaseColors[i] = isAlert ? alertColor : isWarn ? warningColor
                    : hasMultiElement ? Color.Lerp(primaryColor, WmcMapOverlay.ElementColor(element), 0.65f)
                    : primaryColor;
            }

            if (n != lastMemberCount || hasAp != lastHasAp)
            {
                lastMemberCount = n;
                lastHasAp = hasAp;
                layoutChanged = true;
                stateChanged = true;
            }

            anyNonSlot = nonSlot;
            anyAlert = alerts;
            if (stateChanged) lastStateChangeTime = Time.unscaledTime;

            if (layoutChanged) UpdateLayout(n, hasAp);
        }

        private void UpdateLayout(int memberCount, bool hasAp)
        {
            float maxW = panelBaseWidth;
            if (headerText.preferredWidth + textOffsetX > maxW) maxW = headerText.preferredWidth + textOffsetX;
            if (hasAp && autopilotText.preferredWidth + textOffsetX > maxW) maxW = autopilotText.preferredWidth + textOffsetX;
            for (int i = 0; i < memberCount; i++)
            {
                if (lastAlerts[i].Length > 0)
                {
                    float alertRight = colAlertX + rowAlerts[i].preferredWidth;
                    if (alertRight > maxW) maxW = alertRight;
                }
            }
            panelWidth = Mathf.Clamp(maxW, panelBaseWidth, halfHeight * 0.95f);

            float headerY = -headerStep * 0.5f;
            headerText.rectTransform.localPosition = new Vector3(colBadgeX, headerY, 0f);

            int bodyLines = (hasAp ? 1 : 0) + memberCount;
            bool showRule = bodyLines > 0;
            headerRule.gameObject.SetActive(showRule);
            headerLeader.gameObject.SetActive(showRule);
            if (showRule)
            {
                float ruleY = -headerStep;
                headerRule.transform.localPosition = new Vector3(panelWidth * 0.5f, ruleY, 0f);
                headerRule.transform.localScale = new Vector3(panelWidth, lineThick * 0.8f, 1f);

                float leaderLen = tickLen * 0.72f;
                float d = leaderLen * 0.35355f;
                headerLeader.transform.localPosition = new Vector3(panelWidth + d, ruleY + d, 0f);
                headerLeader.transform.localScale = new Vector3(leaderLen, lineThick * 0.8f, 1f);
                headerLeader.transform.localEulerAngles = new Vector3(0f, 0f, 45f);
            }

            float cursorY = -headerStep - (showRule ? ruleGap : 0f);
            if (hasAp)
            {
                autopilotText.rectTransform.localPosition = new Vector3(colBadgeX, cursorY - rowStep * 0.5f, 0f);
                cursorY -= rowStep;
            }

            float pipCenterX = textOffsetX * 0.45f;
            for (int i = 0; i < memberCount; i++)
            {
                float y = cursorY - rowStep * (i + 0.5f);
                rowPips[i].transform.localPosition = new Vector3(pipCenterX, y, 0f);
                rowPips[i].transform.localScale = new Vector3(pipSize, pipSize, 1f);
                rowBadges[i].rectTransform.localPosition = new Vector3(colBadgeX, y, 0f);
                rowPhases[i].rectTransform.localPosition = new Vector3(colPhaseX, y, 0f);
                rowDists[i].rectTransform.localPosition = new Vector3(colDistRightX, y, 0f);
                rowAlerts[i].rectTransform.localPosition = new Vector3(colAlertX, y, 0f);
            }

            float totalHeight = Mathf.Abs(cursorY - rowStep * memberCount);
            lastTotalHeight = totalHeight;

            topCornerH.transform.localPosition = new Vector3(tickLen * 0.5f, 0f, 0f);
            topCornerH.transform.localScale = new Vector3(tickLen, lineThick, 1f);
            topCornerV.transform.localPosition = new Vector3(0f, -tickLen * 0.5f, 0f);
            topCornerV.transform.localScale = new Vector3(lineThick, tickLen, 1f);

            botCornerH.transform.localPosition = new Vector3(tickLen * 0.5f, -totalHeight, 0f);
            botCornerH.transform.localScale = new Vector3(tickLen, lineThick, 1f);
            botCornerV.transform.localPosition = new Vector3(0f, -totalHeight + tickLen * 0.5f, 0f);
            botCornerV.transform.localScale = new Vector3(lineThick, tickLen, 1f);
        }

        private void ApplyDynamicColors(int memberCount)
        {
            float calmAlpha = WingHudText.CalmAlpha(anyNonSlot, anyAlert, lastHasAp, Time.unscaledTime - lastStateChangeTime);
            float pulse = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * PulseHz * 2f * Mathf.PI));

            Color cornerColor = WithAlpha(primaryColor, 0.52f * calmAlpha);
            HUDMeshRendererHelper.SetColor(topCornerH, cornerColor);
            HUDMeshRendererHelper.SetColor(topCornerV, cornerColor);
            HUDMeshRendererHelper.SetColor(botCornerH, cornerColor);
            HUDMeshRendererHelper.SetColor(botCornerV, cornerColor);

            Color ruleColor = WithAlpha(primaryColor, 0.58f * calmAlpha);
            HUDMeshRendererHelper.SetColor(headerRule, ruleColor);
            HUDMeshRendererHelper.SetColor(headerLeader, ruleColor);

            headerText.color = WithAlpha(primaryColor, 0.68f * calmAlpha);
            autopilotText.color = WithAlpha(primaryColor, calmAlpha);

            for (int i = 0; i < memberCount; i++)
            {
                bool pulsing = rowPulse[i];
                float rowAlpha = pulsing ? pulse : calmAlpha;
                Color textColor = WithAlpha(rowBaseColors[i], rowAlpha);
                rowBadges[i].color = textColor;
                rowPhases[i].color = textColor;
                rowDists[i].color = WithAlpha(rowBaseColors[i], pulsing ? pulse : rowAlpha * 0.72f);
                rowAlerts[i].color = textColor;
                HUDMeshRendererHelper.SetColor(rowPips[i], WithAlpha(pipBaseColors[i], rowAlpha));
            }
        }

        private void UpdatePlacementAndDocking(PhysicalHUDRoot hudRoot, WingService wing)
        {
            Camera mainCam = hudRoot.MainCamera;
            if (mainCam == null && SceneSingleton<CameraStateManager>.i != null)
                mainCam = SceneSingleton<CameraStateManager>.i.mainCamera;

            Transform hudCenter = hudRoot.HUDCenter;
            if (!hasGaugeAnchor && dockProgress <= 0f) TryMeasureGaugeAnchor(hudCenter);

            float defaultX = hasGaugeAnchor ? gaugeAnchorX : -0.78f * halfHeight;
            float bottomY = hasGaugeAnchor
                ? Mathf.Clamp(gaugeTopY + 0.06f * halfHeight, 0.40f * halfHeight, 0.58f * halfHeight)
                : 0.48f * halfHeight;
            float defaultY = Mathf.Min(bottomY + lastTotalHeight, 0.78f * halfHeight);
            float pxToCollimated = halfHeight / 540f;
            var baseLocalPos = new Vector3(
                defaultX + Plugin.Settings.HudX.Value * pxToCollimated,
                defaultY + Plugin.Settings.HudY.Value * pxToCollimated,
                0f);

            Transform hmdCenter = hudRoot.HMDCenter;
            Aircraft aircraft = hudRoot.CurrentAircraft != null ? hudRoot.CurrentAircraft : wing?.Player;
            if (mainCam == null || aircraft == null || hmdCenter == null)
            {
                dockProgress = 0f;
                isDockedToHmd = false;
                rootTransform.localPosition = baseLocalPos;
                rootTransform.localRotation = Quaternion.identity;
                return;
            }

            float angle = Vector3.Angle(mainCam.transform.forward, aircraft.transform.forward);
            if (!isDockedToHmd && angle > hudRoot.DockThreshold) isDockedToHmd = true;
            else if (isDockedToHmd && angle < hudRoot.UndockThreshold) isDockedToHmd = false;

            PhysicalHUDAppManager appMgr = SceneSingleton<PhysicalHUDAppManager>.i;
            bool allowDock = appMgr == null || appMgr.IsVisorDockingAllowed;
            float target = allowDock && isDockedToHmd ? 1f : 0f;
            dockProgress = Mathf.MoveTowards(dockProgress, target, DockSpeed * Time.deltaTime);

            if (dockProgress <= 0f)
            {
                rootTransform.localPosition = baseLocalPos;
                rootTransform.localRotation = Quaternion.identity;
                return;
            }

            float t = dockProgress * dockProgress * (3f - 2f * dockProgress);
            Vector3 camPos = mainCam.transform.position;
            float dist = hudRoot.CollimationDistance;
            Vector3 hudWorld = hudCenter.TransformPoint(baseLocalPos);
            Vector3 hmdWorld = hmdCenter.TransformPoint(baseLocalPos);
            Vector3 dir = Vector3.Slerp((hudWorld - camPos).normalized, (hmdWorld - camPos).normalized, t);
            rootTransform.SetPositionAndRotation(
                camPos + dir * dist,
                Quaternion.Slerp(hudCenter.rotation, hmdCenter.rotation, t));
        }

        private void TryMeasureGaugeAnchor(Transform hudCenter)
        {
            if (hudCenter == null) return;
            PhysicalHUDAppManager mgr = SceneSingleton<PhysicalHUDAppManager>.i;
            if (mgr == null || mgr.Apps == null) return;

            bool found = false;
            float minX = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;

            for (int i = 0; i < mgr.Apps.Length; i++)
            {
                PhysicalHUDApp app = mgr.Apps[i];
                if (app == null || !(app is PhysicalFuelGauge || app is PhysicalSpeedGauge)) continue;
                Renderer[] renderers = app.GetComponentsInChildren<Renderer>(includeInactive: false);
                for (int j = 0; j < renderers.Length; j++)
                {
                    Renderer r = renderers[j];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Bounds b = r.bounds;
                    if (b.size.sqrMagnitude <= 1e-4f) continue;

                    Vector3 mn = b.min;
                    Vector3 mx = b.max;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = new Vector3(
                            (c & 1) == 0 ? mn.x : mx.x,
                            (c & 2) == 0 ? mn.y : mx.y,
                            (c & 4) == 0 ? mn.z : mx.z);
                        Vector3 local = hudCenter.InverseTransformPoint(corner);
                        if (local.x < minX) minX = local.x;
                        if (local.y > maxY) maxY = local.y;
                        found = true;
                    }
                }
            }

            if (!found) return;
            gaugeAnchorX = Mathf.Clamp(minX + 0.04f * halfHeight, -0.92f * halfHeight, -0.56f * halfHeight);
            gaugeTopY = Mathf.Clamp(maxY, 0.25f * halfHeight, 0.56f * halfHeight);
            hasGaugeAnchor = true;
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private void MarkStyleDirty() => styleDirty = true;

        private void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;
            ThemeManager.ThemeGroupChanged?.AddListener(this, MarkStyleDirty);
            PlayerSettings.OnApplyOptions?.AddListener(this, MarkStyleDirty);
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;
            ThemeManager.ThemeGroupChanged?.RemoveListener(this);
            PlayerSettings.OnApplyOptions?.RemoveListener(this);
        }
    }
}
