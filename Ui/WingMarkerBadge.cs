using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace WingCommand
{
    /// <summary>Separate membership ring and screen-aligned command brackets without recolouring the
    /// aircraft silhouette.</summary>
    internal static class WingMarkerBadge
    {
        private const string RingObjectName = "WingCommand_MembershipRing";
        private const string SelectionObjectName = "WingCommand_SelectionBadge";
        private const string StatusObjectName = "WingCommand_StatusLabel";
        private const string StatusBgObjectName = "WingCommand_StatusBg";

        private static Material badgeMaterial;
        private static Material badgeSourceMaterial;

        public static void Apply(Image host, WingMapPresentation presentation, Color color, string status = null)
        {
            if (host == null) return;
            Transform child = host.transform.Find(RingObjectName);
            WingMapRingGraphic ring = child != null ? child.GetComponent<WingMapRingGraphic>() : null;
            bool outlined = presentation.Outline != WingMapPresentation.OutlineKind.None;
            if (!outlined && !presentation.CommandBrackets)
            {
                if (ring != null) ring.gameObject.SetActive(false);
                Transform selection = host.transform.Find(SelectionObjectName);
                if (selection != null) selection.gameObject.SetActive(false);
                Transform oldStatus = host.transform.Find(StatusObjectName);
                if (oldStatus != null) oldStatus.gameObject.SetActive(false);
                Transform oldBg = host.transform.Find(StatusBgObjectName);
                if (oldBg != null) oldBg.gameObject.SetActive(false);
                return;
            }

            // Measure rendered icon dimensions because native local scale includes zoom, icon size, and
            // heading rotation.
            Canvas canvas = host.canvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera : null;
            Rect rect = host.rectTransform.rect;
            Vector2 bottomLeft = ScreenPoint(host.rectTransform, new Vector2(rect.xMin, rect.yMin), camera);
            Vector2 bottomRight = ScreenPoint(host.rectTransform, new Vector2(rect.xMax, rect.yMin), camera);
            Vector2 topLeft = ScreenPoint(host.rectTransform, new Vector2(rect.xMin, rect.yMax), camera);
            WingMapBadgeGeometry geometry = WingMapBadgeGeometry.ForIcon(
                Vector2.Distance(bottomLeft, bottomRight), Vector2.Distance(bottomLeft, topLeft));

            if (outlined)
            {
                if (ring == null)
                {
                    var go = new GameObject(RingObjectName, typeof(RectTransform), typeof(WingMapRingGraphic));
                    ring = go.GetComponent<WingMapRingGraphic>();
                    ring.rectTransform.SetParent(host.rectTransform, worldPositionStays: false);
                }
                ring.gameObject.SetActive(true);
                ring.raycastTarget = false;
                AlignToScreen(ring.rectTransform, canvas, camera);
                ring.SetGeometry(geometry);
                if (ring.color != color) ring.color = color;
            }
            else if (ring != null)
            {
                ring.gameObject.SetActive(false);
            }

            ApplyCommandSelection(host, presentation.CommandBrackets, color, geometry, canvas, camera);
            ApplyStatus(host, status, color, geometry, canvas, camera);
        }

        private static void ApplyStatus(Image host, string text, Color color, WingMapBadgeGeometry geometry,
            Canvas canvas, Camera camera)
        {
            Transform child = host.transform.Find(StatusObjectName);
            TMP_Text label = child != null ? child.GetComponent<TMP_Text>() : null;
            Transform bgChild = host.transform.Find(StatusBgObjectName);
            Image bg = bgChild != null ? bgChild.GetComponent<Image>() : null;
            if (string.IsNullOrEmpty(text))
            {
                if (label != null) label.gameObject.SetActive(false);
                if (bg != null) bg.gameObject.SetActive(false);
                return;
            }

            if (bg == null)
            {
                var bgGo = new GameObject(StatusBgObjectName, typeof(RectTransform), typeof(Image));
                bg = bgGo.GetComponent<Image>();
                bg.rectTransform.SetParent(host.rectTransform, worldPositionStays: false);
                bg.color = new Color(0.03f, 0.06f, 0.05f, 0.78f);
                bg.raycastTarget = false;
            }

            if (label == null)
            {
                var go = new GameObject(StatusObjectName, typeof(RectTransform), typeof(TextMeshProUGUI));
                label = go.GetComponent<TMP_Text>();
                label.rectTransform.SetParent(host.rectTransform, worldPositionStays: false);
                label.fontSize = 13f;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                label.raycastTarget = false;
            }

            bg.gameObject.SetActive(true);
            label.gameObject.SetActive(true);
            int bgIndex = bg.transform.GetSiblingIndex();
            int labelIndex = label.transform.GetSiblingIndex();
            int desiredBgIndex = bgIndex < labelIndex ? labelIndex - 1 : labelIndex;
            if (bgIndex != desiredBgIndex) bg.transform.SetSiblingIndex(desiredBgIndex);
            if (WingUi.Font != null && label.font != WingUi.Font) label.font = WingUi.Font;
            Material shared = EnsureBadgeMaterial(label);
            if (shared != null && label.fontSharedMaterial != shared) label.fontSharedMaterial = shared;
            AlignToScreen(bg.rectTransform, canvas, camera);
            bg.rectTransform.sizeDelta = new Vector2(Mathf.Max(22f, text.Length * 8.5f + 8f), 16f);
            bg.rectTransform.position = bg.rectTransform.TransformPoint(
                new Vector3(0f, geometry.StatusOffsetPixels, 0f));
            AlignToScreen(label.rectTransform, canvas, camera);
            if (Mathf.Abs(label.fontSize - 13f) > 0.01f) label.fontSize = 13f;
            label.rectTransform.sizeDelta = new Vector2(120f, 20f);
            label.rectTransform.position = label.rectTransform.TransformPoint(
                new Vector3(0f, geometry.StatusOffsetPixels, 0f));
            Color textColor = new Color(
                Mathf.Lerp(color.r, 1f, 0.18f),
                Mathf.Lerp(color.g, 1f, 0.18f),
                Mathf.Lerp(color.b, 1f, 0.18f),
                1f);
            if (label.color != textColor) label.color = textColor;
            if (!ReferenceEquals(label.text, text)) label.text = text;
        }

        private static Material EnsureBadgeMaterial(TMP_Text label)
        {
            Material baseMat = label.font != null ? label.font.material : label.fontSharedMaterial;
            if (baseMat == null) return null;
            if (badgeMaterial != null && badgeSourceMaterial == baseMat) return badgeMaterial;

            if (badgeMaterial != null) Object.Destroy(badgeMaterial);
            badgeSourceMaterial = baseMat;
            badgeMaterial = new Material(baseMat)
            {
                name = "WingCommand_MapBadgeMat",
                hideFlags = HideFlags.HideAndDontSave,
            };
            badgeMaterial.DisableKeyword("OUTLINE_ON");
            if (badgeMaterial.HasProperty("_OutlineWidth")) badgeMaterial.SetFloat("_OutlineWidth", 0f);
            if (badgeMaterial.HasProperty("_FaceDilate")) badgeMaterial.SetFloat("_FaceDilate", 0.06f);
            badgeMaterial.EnableKeyword("UNDERLAY_ON");
            if (badgeMaterial.HasProperty("_UnderlayColor"))
                badgeMaterial.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.90f));
            if (badgeMaterial.HasProperty("_UnderlaySoftness")) badgeMaterial.SetFloat("_UnderlaySoftness", 0.12f);
            if (badgeMaterial.HasProperty("_UnderlayDilate")) badgeMaterial.SetFloat("_UnderlayDilate", 0.10f);
            if (badgeMaterial.HasProperty("_UnderlayOffsetX")) badgeMaterial.SetFloat("_UnderlayOffsetX", 0f);
            if (badgeMaterial.HasProperty("_UnderlayOffsetY")) badgeMaterial.SetFloat("_UnderlayOffsetY", -0.22f);
            return badgeMaterial;
        }

        private static Vector2 ScreenPoint(RectTransform transform, Vector2 point, Camera camera) =>
            RectTransformUtility.WorldToScreenPoint(camera, transform.TransformPoint(point));

        /// <summary>Centre badge geometry on the icon in screen-pixel coordinates.</summary>
        private static void AlignToScreen(RectTransform badge, Canvas canvas, Camera camera)
        {
            badge.anchorMin = badge.anchorMax = new Vector2(0.5f, 0.5f);
            badge.pivot = new Vector2(0.5f, 0.5f);
            badge.anchoredPosition = Vector2.zero;
            badge.localScale = Vector3.one;
            badge.rotation = canvas != null ? canvas.transform.rotation : Quaternion.identity;

            Vector2 origin = ScreenPoint(badge, Vector2.zero, camera);
            float scaleX = Vector2.Distance(origin, ScreenPoint(badge, Vector2.right, camera));
            float scaleY = Vector2.Distance(origin, ScreenPoint(badge, Vector2.up, camera));
            badge.localScale = new Vector3(1f / Mathf.Max(0.0001f, scaleX),
                                          1f / Mathf.Max(0.0001f, scaleY), 1f);
        }

        private static void ApplyCommandSelection(Image host, bool selected, Color color,
            WingMapBadgeGeometry geometry, Canvas canvas, Camera camera)
        {
            Transform child = host.transform.Find(SelectionObjectName);
            Image badge = child != null ? child.GetComponent<Image>() : null;
            if (!selected)
            {
                if (badge != null) badge.gameObject.SetActive(false);
                return;
            }

            if (badge == null)
            {
                var go = new GameObject(SelectionObjectName, typeof(RectTransform), typeof(Image));
                badge = go.GetComponent<Image>();
                badge.rectTransform.SetParent(host.rectTransform, worldPositionStays: false);
                badge.sprite = IconFactory.Get("selection");
                badge.preserveAspect = true;
            }

            AlignToScreen(badge.rectTransform, canvas, camera);
            badge.rectTransform.sizeDelta = Vector2.one * (geometry.CommandHalfExtentPixels * 2f);
            badge.raycastTarget = false;
            badge.gameObject.SetActive(true);

            badge.color = new Color(Mathf.Clamp01(color.r + 0.65f),
                Mathf.Clamp01(color.g + 0.65f), Mathf.Clamp01(color.b + 0.65f), 1f);
        }
    }

    /// <summary>Unfilled UI ring with feathered edges, avoiding overlapping silhouette copies from Unity
    /// Outline.</summary>
    internal sealed class WingMapRingGraphic : MaskableGraphic
    {
        private WingMapBadgeGeometry geometry;

        public void SetGeometry(WingMapBadgeGeometry next)
        {
            if (Mathf.Abs(geometry.InnerRadiusPixels - next.InnerRadiusPixels) < 0.05f) return;
            geometry = next;
            rectTransform.sizeDelta = Vector2.one *
                ((geometry.OuterRadiusPixels + WingMapBadgeGeometry.FeatherPixels) * 2f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (geometry.InnerRadiusPixels <= 0f) return;
            const int segments = 64;
            Color opaque = color;
            Color transparent = new Color(color.r, color.g, color.b, 0f);
            Vector2 center = rectTransform.rect.center;

            // Build transparent-to-solid edge bands around a 1 px stroke; leave the aircraft interior
            // unfilled.
            for (int row = 0; row < 4; row++)
            {
                float radius = row == 0 ? geometry.InnerRadiusPixels - WingMapBadgeGeometry.FeatherPixels
                    : row == 1 ? geometry.InnerRadiusPixels
                    : row == 2 ? geometry.OuterRadiusPixels
                    : geometry.OuterRadiusPixels + WingMapBadgeGeometry.FeatherPixels;
                Color vertexColor = row == 0 || row == 3 ? transparent : opaque;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = 2f * Mathf.PI * i / segments;
                    vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                        vertexColor, Vector2.zero);
                    if (row == 0 || i == 0) continue;
                    int outer = row * (segments + 1) + i;
                    int inner = outer - segments - 1;
                    vh.AddTriangle(inner - 1, inner, outer);
                    vh.AddTriangle(inner - 1, outer, outer - 1);
                }
            }
        }
    }
}
