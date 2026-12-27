using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace WingCommand
{
    /// <summary>Draws wingman direction markers (hollow open chevrons + compact element badges) along both Nuclear
    /// Option 0.35's 3D Physical HUD compass tape (Layer 9) and the legacy 2D HUD compass. Bearings beyond +/-45 deg
    /// clamp to the tape caps with single (&lt;) or double (&lt;&lt;, &gt;120 deg rear) outward chevrons.</summary>
    internal sealed class WingCompassMarkers
    {
        private const float FallbackHalfHeight = 46.63f;
        private const float MinGapNormalized = 0.16f;

        private static readonly AccessTools.FieldRef<FlightHud, RawImage> legacyCompassRef =
            AccessTools.FieldRefAccess<FlightHud, RawImage>("compass");

        private sealed class PhysicalSlot
        {
            public GameObject Root;
            public MeshFilter CaretFilter;
            public MeshRenderer Caret;
            public MeshRenderer Stem;
            public TextMeshPro Label;
            public string LastLabel = "";
            public TextAlignmentOptions LastAlign = TextAlignmentOptions.Center;
        }

        private sealed class LegacySlot
        {
            public GameObject Root;
            public Image Caret;
            public Image Stem;
            public TMP_Text Label;
            public string LastLabel = "";
            public TextAlignmentOptions LastAlign = TextAlignmentOptions.Center;
        }

        private GameObject physContainer;
        private Transform boundHudCenter;
        private TextMeshPro physTemplate;
        private readonly PhysicalSlot[] physSlots = new PhysicalSlot[FormationCatalog.MaxSlots];
        private bool physStyleDirty = true;
        private float physLabelFontSize;
        private Color physPrimary = new Color(0.55f, 1f, 0.85f, 1f);
        private Color physWarning = new Color(1f, 0.82f, 0.25f, 1f);
        private bool subscribed;

        private GameObject legacyContainer;
        private RectTransform legacyContainerRect;
        private Transform boundLegacyParent;
        private readonly LegacySlot[] legacySlots = new LegacySlot[FormationCatalog.MaxSlots];

        private readonly float[] normX = new float[FormationCatalog.MaxSlots];
        private readonly float[] relBearings = new float[FormationCatalog.MaxSlots];
        private readonly float[] distances = new float[FormationCatalog.MaxSlots];
        private readonly WingCompassMath.CompassEdge[] edges = new WingCompassMath.CompassEdge[FormationCatalog.MaxSlots];
        private readonly int[] tiers = new int[FormationCatalog.MaxSlots];
        private readonly string[] badges = new string[FormationCatalog.MaxSlots];
        private readonly bool[] defending = new bool[FormationCatalog.MaxSlots];
        private readonly int[] elements = new int[FormationCatalog.MaxSlots];

        public void HideAll()
        {
            if (physContainer != null && physContainer.activeSelf) physContainer.SetActive(false);
            if (legacyContainer != null && legacyContainer.activeSelf) legacyContainer.SetActive(false);
        }

        public void UpdatePhysical(PhysicalHUDRoot hudRoot, WingService wing, WingHudMesh meshKit)
        {
            if (legacyContainer != null && legacyContainer.activeSelf) legacyContainer.SetActive(false);

            Transform hudCenter = hudRoot.HUDCenter;
            PhysicalHUDCenter hudCenterCtrl = hudRoot.HUDCenterController;
            MeshRenderer tapeRenderer = hudCenterCtrl != null ? hudCenterCtrl.CompassTapeRenderer : null;
            Aircraft player = hudRoot.CurrentAircraft != null ? hudRoot.CurrentAircraft : wing?.Player;
            if (hudCenter == null || tapeRenderer == null || !tapeRenderer.gameObject.activeInHierarchy || player == null)
            {
                if (physContainer != null && physContainer.activeSelf) physContainer.SetActive(false);
                return;
            }

            int count = CollectMarkers(wing, player, out bool hasMultiElement);
            if (count <= 0)
            {
                if (physContainer != null && physContainer.activeSelf) physContainer.SetActive(false);
                return;
            }

            if (physContainer == null || boundHudCenter != hudCenter)
            {
                ResetPhysical();
                BuildPhysical(hudRoot, meshKit);
            }
            if (!physContainer.activeSelf) physContainer.SetActive(true);

            if (physStyleDirty)
            {
                physStyleDirty = false;
                ApplyPhysicalStyle(hudRoot);
            }

            Transform tapeT = tapeRenderer.transform;
            var mf = tapeRenderer.GetComponent<MeshFilter>();
            Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);

            Vector3 tl = hudCenter.InverseTransformPoint(tapeT.TransformPoint(new Vector3(b.min.x, b.max.y, b.center.z)));
            Vector3 tr = hudCenter.InverseTransformPoint(tapeT.TransformPoint(new Vector3(b.max.x, b.max.y, b.center.z)));
            Vector3 bl = hudCenter.InverseTransformPoint(tapeT.TransformPoint(new Vector3(b.min.x, b.min.y, b.center.z)));
            Vector3 br = hudCenter.InverseTransformPoint(tapeT.TransformPoint(new Vector3(b.max.x, b.min.y, b.center.z)));
            if (tl.x > tr.x)
            {
                (tl, tr) = (tr, tl);
                (bl, br) = (br, bl);
            }

            float halfH = hudRoot.CollimatedHalfHeight > 1f ? hudRoot.CollimatedHalfHeight : FallbackHalfHeight;
            MeshRenderer idx = hudCenterCtrl.CompassInRenderer;
            float tapeMidY = 0.5f * (tl.y + bl.y);
            bool indexBelow = idx == null || hudCenter.InverseTransformPoint(idx.transform.position).y <= tapeMidY;
            bool placeAbove = indexBelow && tl.y < halfH * 0.88f;
            float dir = placeAbove ? 1f : -1f;
            float caretSize = Mathf.Clamp(halfH * 0.017f, 0.55f, 1.15f);
            float tierStep = Mathf.Max(caretSize * 1.45f, physLabelFontSize * 0.135f);
            float stemWidth = Mathf.Max(0.06f, halfH * 0.0018f);

            for (int i = 0; i < physSlots.Length; i++)
            {
                PhysicalSlot slot = physSlots[i];
                if (i >= count)
                {
                    if (slot.Root.activeSelf) slot.Root.SetActive(false);
                    continue;
                }
                if (!slot.Root.activeSelf) slot.Root.SetActive(true);

                if (badges[i] != slot.LastLabel)
                {
                    slot.LastLabel = badges[i];
                    slot.Label.text = badges[i];
                    slot.Label.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: false);
                }

                float u = 0.5f + 0.5f * normX[i];
                Vector3 edgePt = placeAbove ? Vector3.Lerp(tl, tr, u) : Vector3.Lerp(bl, br, u);
                WingCompassMath.CompassEdge edge = edges[i];
                float alpha = WingCompassMath.ProximityAlpha(distances[i], defending[i]);
                Color baseColor = MarkerColor(defending[i], hasMultiElement, elements[i], physPrimary, physWarning);
                Color color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

                if (edge == WingCompassMath.CompassEdge.Inside)
                {
                    if (slot.LastAlign != TextAlignmentOptions.Center)
                    {
                        slot.LastAlign = TextAlignmentOptions.Center;
                        slot.Label.alignment = TextAlignmentOptions.Center;
                        slot.Label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    }
                    slot.CaretFilter.sharedMesh = meshKit.HollowChevronMesh;
                    slot.Caret.transform.localPosition = new Vector3(edgePt.x, edgePt.y + dir * caretSize * 0.65f, edgePt.z);
                    slot.Caret.transform.localScale = new Vector3(caretSize, caretSize, 1f);
                    slot.Caret.transform.localEulerAngles = new Vector3(0f, 0f, placeAbove ? 0f : 180f);

                    float labelY = edgePt.y + dir * (caretSize * 1.60f + tiers[i] * tierStep);
                    slot.Label.rectTransform.localPosition = new Vector3(edgePt.x, labelY, edgePt.z);

                    bool showStem = tiers[i] > 0;
                    slot.Stem.gameObject.SetActive(showStem);
                    if (showStem)
                    {
                        float stemStartY = edgePt.y + dir * caretSize * 1.05f;
                        float stemEndY = labelY - dir * physLabelFontSize * 0.06f;
                        float stemLen = Mathf.Abs(stemEndY - stemStartY);
                        slot.Stem.transform.localPosition = new Vector3(edgePt.x, 0.5f * (stemStartY + stemEndY), edgePt.z);
                        slot.Stem.transform.localScale = new Vector3(stemWidth, stemLen, 1f);
                        HUDMeshRendererHelper.SetColor(slot.Stem, new Color(baseColor.r, baseColor.g, baseColor.b, alpha * 0.35f));
                    }
                }
                else
                {
                    slot.Stem.gameObject.SetActive(false);
                    bool isLeft = edge == WingCompassMath.CompassEdge.Left;
                    bool rear = WingCompassMath.IsRearHemisphere(relBearings[i]);
                    float side = isLeft ? -1f : 1f;
                    TextAlignmentOptions align = isLeft ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                    if (slot.LastAlign != align)
                    {
                        slot.LastAlign = align;
                        slot.Label.alignment = align;
                        slot.Label.rectTransform.pivot = new Vector2(isLeft ? 1f : 0f, 0.5f);
                    }
                    slot.CaretFilter.sharedMesh = rear ? meshKit.DoubleChevronMesh : meshKit.HollowChevronMesh;
                    float offScale = rear ? caretSize * 1.15f : caretSize;
                    float y = edgePt.y + dir * (caretSize * 0.65f + tiers[i] * tierStep);
                    float badgePad = Mathf.Max(caretSize * 1.1f, slot.Label.preferredWidth + caretSize * 0.55f);
                    slot.Label.rectTransform.localPosition = new Vector3(edgePt.x + side * caretSize * 0.4f, y, edgePt.z);
                    slot.Caret.transform.localPosition = new Vector3(edgePt.x + side * (badgePad + offScale * 0.5f), y, edgePt.z);
                    slot.Caret.transform.localScale = new Vector3(offScale, offScale, 1f);
                    slot.Caret.transform.localEulerAngles = new Vector3(0f, 0f, isLeft ? -90f : 90f);
                }

                HUDMeshRendererHelper.SetColor(slot.Caret, color);
                slot.Label.color = color;
            }
        }

        public void UpdateLegacy(WingService wing, WingHudMesh meshKit)
        {
            if (physContainer != null && physContainer.activeSelf) physContainer.SetActive(false);

            FlightHud fh = SceneSingleton<FlightHud>.i;
            if (fh == null || !fh.LegacyHUDVisible)
            {
                if (legacyContainer != null && legacyContainer.activeSelf) legacyContainer.SetActive(false);
                return;
            }
            RawImage compass = legacyCompassRef(fh);
            Aircraft player = fh.CurrentAircraft != null ? fh.CurrentAircraft : wing?.Player;
            if (compass == null || !compass.gameObject.activeInHierarchy || player == null)
            {
                if (legacyContainer != null && legacyContainer.activeSelf) legacyContainer.SetActive(false);
                return;
            }

            int count = CollectMarkers(wing, player, out bool hasMultiElement);
            if (count <= 0)
            {
                if (legacyContainer != null && legacyContainer.activeSelf) legacyContainer.SetActive(false);
                return;
            }

            RectTransform compassRt = compass.rectTransform;
            Transform parent = compassRt.parent;
            if (parent == null) return;
            if (legacyContainer == null || boundLegacyParent != parent)
            {
                ResetLegacy();
                BuildLegacy(parent, compassRt, meshKit);
            }
            if (!legacyContainer.activeSelf) legacyContainer.SetActive(true);

            legacyContainerRect.anchorMin = compassRt.anchorMin;
            legacyContainerRect.anchorMax = compassRt.anchorMax;
            legacyContainerRect.pivot = new Vector2(0.5f, 0.5f);
            legacyContainerRect.position = compassRt.position;
            legacyContainerRect.sizeDelta = compassRt.rect.size;
            legacyContainerRect.localRotation = compassRt.localRotation;

            float halfW = compassRt.rect.width * 0.5f;
            float topY = compassRt.rect.height * 0.5f;
            const float caretSize = 10f;
            const float tierStep = 13f;

            ColorTheme ct = ThemeManager.Active != null ? ThemeManager.Active.ColorTheme : null;
            Color primary = ct != null ? new Color(ct.AllClear.r, ct.AllClear.g, ct.AllClear.b, 1f) : WingUi.Green;
            Color warning = ct != null ? ct.Warning : WingUi.Warning;

            for (int i = 0; i < legacySlots.Length; i++)
            {
                LegacySlot slot = legacySlots[i];
                if (i >= count)
                {
                    if (slot.Root.activeSelf) slot.Root.SetActive(false);
                    continue;
                }
                if (!slot.Root.activeSelf) slot.Root.SetActive(true);

                if (badges[i] != slot.LastLabel)
                {
                    slot.LastLabel = badges[i];
                    slot.Label.text = badges[i];
                    slot.Label.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: false);
                }

                float x = normX[i] * halfW;
                WingCompassMath.CompassEdge edge = edges[i];
                float alpha = WingCompassMath.ProximityAlpha(distances[i], defending[i]);
                Color baseColor = MarkerColor(defending[i], hasMultiElement, elements[i], primary, warning);
                Color color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

                if (edge == WingCompassMath.CompassEdge.Inside)
                {
                    if (slot.LastAlign != TextAlignmentOptions.Center)
                    {
                        slot.LastAlign = TextAlignmentOptions.Center;
                        slot.Label.alignment = TextAlignmentOptions.Center;
                        slot.Label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    }
                    slot.Caret.sprite = meshKit.LegacyChevronSprite;
                    slot.Caret.rectTransform.anchoredPosition = new Vector2(x, topY + caretSize * 0.55f);
                    slot.Caret.rectTransform.sizeDelta = new Vector2(caretSize, caretSize);
                    slot.Caret.rectTransform.localEulerAngles = Vector3.zero;
                    float labelY = topY + caretSize * 1.50f + tiers[i] * tierStep;
                    slot.Label.rectTransform.anchoredPosition = new Vector2(x, labelY);

                    bool showStem = tiers[i] > 0;
                    slot.Stem.gameObject.SetActive(showStem);
                    if (showStem)
                    {
                        float stemStartY = topY + caretSize * 0.95f;
                        float stemEndY = labelY - 6f;
                        slot.Stem.rectTransform.anchoredPosition = new Vector2(x, 0.5f * (stemStartY + stemEndY));
                        slot.Stem.rectTransform.sizeDelta = new Vector2(1f, Mathf.Abs(stemEndY - stemStartY));
                        slot.Stem.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha * 0.35f);
                    }
                }
                else
                {
                    slot.Stem.gameObject.SetActive(false);
                    bool isLeft = edge == WingCompassMath.CompassEdge.Left;
                    bool rear = WingCompassMath.IsRearHemisphere(relBearings[i]);
                    float side = isLeft ? -1f : 1f;
                    TextAlignmentOptions align = isLeft ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                    if (slot.LastAlign != align)
                    {
                        slot.LastAlign = align;
                        slot.Label.alignment = align;
                        slot.Label.rectTransform.pivot = new Vector2(isLeft ? 1f : 0f, 0.5f);
                    }
                    slot.Caret.sprite = rear ? meshKit.LegacyDoubleChevronSprite : meshKit.LegacyChevronSprite;
                    float offSize = rear ? caretSize * 1.15f : caretSize;
                    float y = topY + caretSize * 0.55f + tiers[i] * tierStep;
                    float badgePad = Mathf.Max(12f, slot.Label.preferredWidth + 5f);
                    slot.Label.rectTransform.anchoredPosition = new Vector2(x + side * 4f, y);
                    slot.Caret.rectTransform.anchoredPosition = new Vector2(x + side * (badgePad + offSize * 0.5f), y);
                    slot.Caret.rectTransform.sizeDelta = new Vector2(offSize, offSize);
                    slot.Caret.rectTransform.localEulerAngles = new Vector3(0f, 0f, isLeft ? -90f : 90f);
                }

                slot.Caret.color = color;
                slot.Label.color = color;
            }
        }

        public void Reset()
        {
            ResetPhysical();
            ResetLegacy();
        }

        private int CollectMarkers(WingService wing, Aircraft player, out bool hasMultiElement)
        {
            hasMultiElement = false;
            if (wing == null || player == null || player.cockpit == null || wing.Members.Count == 0) return 0;

            for (int i = 0; i < wing.Members.Count; i++)
            {
                WingMember m = wing.Members[i];
                if (!m.Alive || m.Released || m.Aircraft == null) continue;
                if (wing.ElementOf(m) != 0)
                {
                    hasMultiElement = true;
                    break;
                }
            }

            float headingDeg = player.cockpit.transform.eulerAngles.y;
            Vector3 pPos = player.transform.position;
            int count = 0;

            for (int i = 0; i < wing.Members.Count && count < normX.Length; i++)
            {
                WingMember m = wing.Members[i];
                if (!m.Alive || m.Released || m.Aircraft == null) continue;

                Vector3 d = m.Aircraft.transform.position - pPos;
                WingCompassMath.CompassProjection proj = WingCompassMath.TryBearingDeg(d.x, d.z, out float bearing)
                    ? WingCompassMath.Project(bearing, headingDeg)
                    : new WingCompassMath.CompassProjection(0f, 0f, WingCompassMath.CompassEdge.Inside);

                int element = wing.ElementOf(m);
                string elemBadge = WingMarkers.Badge(element, m.Number);

                normX[count] = proj.NormalizedX;
                relBearings[count] = proj.RelativeBearingDeg;
                distances[count] = d.magnitude;
                edges[count] = proj.Edge;
                badges[count] = WingCompassMath.CompassBadge(elemBadge, m.Number, hasMultiElement);
                elements[count] = element;
                BehaviourId b = m.Brain.Mind.Current;
                defending[count] = b == BehaviourId.Defend || b == BehaviourId.React;
                count++;
            }

            if (count > 0) WingCompassMath.AssignStackTiers(normX, count, tiers, MinGapNormalized);
            return count;
        }

        private void BuildPhysical(PhysicalHUDRoot hudRoot, WingHudMesh meshKit)
        {
            Transform hudCenter = hudRoot.HUDCenter;
            PhysicalHUDCenter hudCenterCtrl = hudRoot.HUDCenterController;
            boundHudCenter = hudCenter;
            physTemplate = WingHudMesh.FindHudTextTemplate(hudRoot);
            int layer = WingHudMesh.ResolveHudLayer(hudRoot, physTemplate);

            physContainer = new GameObject("WingCommand_PhysicalCompassMarkers");
            physContainer.layer = layer;
            Transform t = physContainer.transform;
            t.SetParent(hudCenter, worldPositionStays: false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;

            Mesh chevronMesh = meshKit.HollowChevronMesh;
            Mesh quadMesh = meshKit.QuadMesh;
            for (int i = 0; i < physSlots.Length; i++)
            {
                var root = new GameObject("CompassMarker" + i);
                root.layer = layer;
                root.transform.SetParent(t, worldPositionStays: false);
                root.SetActive(false);

                MeshRenderer caret = meshKit.CreateMeshRenderer(root.transform, "Caret", chevronMesh, layer, hudCenterCtrl);
                var caretFilter = caret.GetComponent<MeshFilter>();
                MeshRenderer stem = meshKit.CreateMeshRenderer(root.transform, "Stem", quadMesh, layer, hudCenterCtrl);
                stem.gameObject.SetActive(false);

                TextMeshPro label = WingHudMesh.CreateHudText(root.transform, "Badge", physTemplate, layer, TextAlignmentOptions.Center);
                label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.sizeDelta = new Vector2(12f, 3f);
                label.fontStyle = FontStyles.Normal;

                physSlots[i] = new PhysicalSlot
                {
                    Root = root,
                    CaretFilter = caretFilter,
                    Caret = caret,
                    Stem = stem,
                    Label = label,
                };
            }

            Subscribe();
            physStyleDirty = true;
        }

        private void ApplyPhysicalStyle(PhysicalHUDRoot hudRoot)
        {
            if (physTemplate == null) physTemplate = WingHudMesh.FindHudTextTemplate(hudRoot);
            WingHudMesh.SampleHudColors(physTemplate, out physPrimary, out physWarning, out _);

            float halfH = hudRoot.CollimatedHalfHeight > 1f ? hudRoot.CollimatedHalfHeight : FallbackHalfHeight;
            float textFactor = Mathf.Clamp(PhysicalHUDScaling.TextFactor, 0.75f, 1.5f);
            float scaleRatio = 1f;
            Transform hudCenter = hudRoot.HUDCenter;
            if (physTemplate != null && hudCenter != null && Mathf.Abs(hudCenter.lossyScale.y) > 1e-4f)
                scaleRatio = Mathf.Abs(physTemplate.transform.lossyScale.y) / Mathf.Abs(hudCenter.lossyScale.y);

            float unscaledSample = physTemplate != null
                ? (physTemplate.fontSize * scaleRatio) / Mathf.Max(0.5f, textFactor)
                : halfH * 0.20f;
            float bodyAuthored = Mathf.Clamp(unscaledSample * 0.90f, halfH * 0.14f, halfH * 0.24f);
            physLabelFontSize = bodyAuthored * 0.80f * textFactor;

            for (int i = 0; i < physSlots.Length; i++)
            {
                PhysicalSlot slot = physSlots[i];
                if (slot != null && slot.Label != null) slot.Label.fontSize = physLabelFontSize;
            }
        }

        private void BuildLegacy(Transform parent, RectTransform compassRt, WingHudMesh meshKit)
        {
            boundLegacyParent = parent;
            legacyContainer = new GameObject("WingCommand_LegacyCompassMarkers", typeof(RectTransform));
            legacyContainerRect = legacyContainer.GetComponent<RectTransform>();
            legacyContainerRect.SetParent(parent, worldPositionStays: false);
            legacyContainerRect.SetAsLastSibling();
            legacyContainerRect.anchorMin = compassRt.anchorMin;
            legacyContainerRect.anchorMax = compassRt.anchorMax;
            legacyContainerRect.pivot = new Vector2(0.5f, 0.5f);

            Sprite sprite = meshKit.LegacyChevronSprite;
            for (int i = 0; i < legacySlots.Length; i++)
            {
                var root = new GameObject("CompassMarker" + i, typeof(RectTransform));
                var rootRt = root.GetComponent<RectTransform>();
                rootRt.SetParent(legacyContainerRect, worldPositionStays: false);
                rootRt.anchorMin = rootRt.anchorMax = new Vector2(0.5f, 0.5f);
                rootRt.pivot = new Vector2(0.5f, 0.5f);
                rootRt.anchoredPosition = Vector2.zero;
                rootRt.sizeDelta = Vector2.zero;
                root.SetActive(false);

                var stemGo = new GameObject("Stem", typeof(RectTransform), typeof(Image));
                var stemRt = stemGo.GetComponent<RectTransform>();
                stemRt.SetParent(rootRt, worldPositionStays: false);
                stemRt.anchorMin = stemRt.anchorMax = new Vector2(0.5f, 0.5f);
                stemRt.pivot = new Vector2(0.5f, 0.5f);
                var stemImg = stemGo.GetComponent<Image>();
                stemImg.raycastTarget = false;
                stemGo.SetActive(false);

                var caretGo = new GameObject("Caret", typeof(RectTransform), typeof(Image));
                var caretRt = caretGo.GetComponent<RectTransform>();
                caretRt.SetParent(rootRt, worldPositionStays: false);
                caretRt.anchorMin = caretRt.anchorMax = new Vector2(0.5f, 0.5f);
                caretRt.pivot = new Vector2(0.5f, 0.5f);
                var caretImg = caretGo.GetComponent<Image>();
                caretImg.sprite = sprite;
                caretImg.raycastTarget = false;

                var labelGo = new GameObject("Badge", typeof(RectTransform), typeof(TextMeshProUGUI));
                var labelRt = labelGo.GetComponent<RectTransform>();
                labelRt.SetParent(rootRt, worldPositionStays: false);
                labelRt.anchorMin = labelRt.anchorMax = new Vector2(0.5f, 0.5f);
                labelRt.pivot = new Vector2(0.5f, 0.5f);
                labelRt.sizeDelta = new Vector2(40f, 16f);
                var label = labelGo.GetComponent<TextMeshProUGUI>();
                if (WingUi.Font != null) label.font = WingUi.Font;
                label.fontSize = WingUi.FontMicro;
                label.fontStyle = FontStyles.Normal;
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                label.raycastTarget = false;

                legacySlots[i] = new LegacySlot
                {
                    Root = root,
                    Caret = caretImg,
                    Stem = stemImg,
                    Label = label,
                };
            }
        }

        private void ResetPhysical()
        {
            Unsubscribe();
            if (physContainer != null) Object.Destroy(physContainer);
            physContainer = null;
            boundHudCenter = null;
            physTemplate = null;
            for (int i = 0; i < physSlots.Length; i++) physSlots[i] = null;
            physStyleDirty = true;
        }

        private void ResetLegacy()
        {
            if (legacyContainer != null) Object.Destroy(legacyContainer);
            legacyContainer = null;
            legacyContainerRect = null;
            boundLegacyParent = null;
            for (int i = 0; i < legacySlots.Length; i++) legacySlots[i] = null;
        }

        private static Color MarkerColor(bool isDefending, bool hasMultiElement, int element, Color primary, Color warning)
        {
            if (isDefending) return warning;
            return hasMultiElement ? Color.Lerp(primary, WmcMapOverlay.ElementColor(element), 0.65f) : primary;
        }

        private void MarkStyleDirty() => physStyleDirty = true;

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
