using System;
using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WingCommand
{
    /// <summary>Owns procedural double-sided hollow vector HUD geometry, cloned HUD material, legacy 2D sprites,
    /// and font/color sampling helpers shared by the 3D Physical HUD wingman block and HUD compass markers.</summary>
    internal sealed class WingHudMesh : IDisposable
    {
        private Mesh quadMesh;
        private Mesh hollowChevronMesh;
        private Mesh doubleChevronMesh;
        private Mesh solidDiamondMesh;
        private Mesh hollowDiamondMesh;
        private Mesh combatCrossMesh;
        private Mesh warningTriangleMesh;
        private Mesh returnChevronMesh;

        private Material solidMaterial;
        private Material sourceMaterial;

        private Texture2D legacyChevronTexture;
        private Sprite legacyChevronSprite;
        private Texture2D legacyDoubleChevronTexture;
        private Sprite legacyDoubleChevronSprite;

        public Mesh QuadMesh => quadMesh != null ? quadMesh : (quadMesh = BuildQuad());

        public Mesh HollowChevronMesh => hollowChevronMesh != null ? hollowChevronMesh : (hollowChevronMesh = BuildHollowChevron());

        public Mesh DoubleChevronMesh => doubleChevronMesh != null ? doubleChevronMesh : (doubleChevronMesh = BuildDoubleChevron());

        public Mesh SolidDiamondMesh => solidDiamondMesh != null ? solidDiamondMesh : (solidDiamondMesh = BuildSolidDiamond());

        public Mesh HollowDiamondMesh => hollowDiamondMesh != null ? hollowDiamondMesh : (hollowDiamondMesh = BuildHollowDiamond());

        public Mesh CombatCrossMesh => combatCrossMesh != null ? combatCrossMesh : (combatCrossMesh = BuildCombatCross());

        public Mesh WarningTriangleMesh => warningTriangleMesh != null ? warningTriangleMesh : (warningTriangleMesh = BuildWarningTriangle());

        public Mesh ReturnChevronMesh => returnChevronMesh != null ? returnChevronMesh : (returnChevronMesh = BuildReturnChevron());

        public Sprite LegacyChevronSprite
        {
            get
            {
                if (legacyChevronSprite == null) BuildLegacyChevron(doubleStroke: false);
                return legacyChevronSprite;
            }
        }

        public Sprite LegacyDoubleChevronSprite
        {
            get
            {
                if (legacyDoubleChevronSprite == null) BuildLegacyChevron(doubleStroke: true);
                return legacyDoubleChevronSprite;
            }
        }

        public Mesh MeshForGlyph(WingHudText.HudGlyph glyph)
        {
            switch (glyph)
            {
                case WingHudText.HudGlyph.Locked: return SolidDiamondMesh;
                case WingHudText.HudGlyph.Combat: return CombatCrossMesh;
                case WingHudText.HudGlyph.Alert: return WarningTriangleMesh;
                case WingHudText.HudGlyph.Return: return ReturnChevronMesh;
                default: return HollowDiamondMesh;
            }
        }

        public static int ResolveHudLayer(PhysicalHUDRoot hudRoot, TextMeshPro template = null)
        {
            if (hudRoot != null && hudRoot.HUDOverlayCamera != null)
            {
                int mask = hudRoot.HUDOverlayCamera.cullingMask;
                for (int bit = 0; bit < 32; bit++)
                    if ((mask & (1 << bit)) != 0) return bit;
            }
            MeshRenderer tape = hudRoot != null && hudRoot.HUDCenterController != null
                ? hudRoot.HUDCenterController.CompassTapeRenderer
                : null;
            if (tape != null && tape.gameObject.layer != 0) return tape.gameObject.layer;
            if (template != null && template.gameObject.layer != 0) return template.gameObject.layer;
            return 9;
        }

        public Material EnsureMaterial(PhysicalHUDCenter hudCenter)
        {
            MeshRenderer source = FirstRenderer(hudCenter);
            Material candidate = source != null ? source.sharedMaterial : null;
            if (solidMaterial != null && candidate == sourceMaterial) return solidMaterial;

            if (solidMaterial != null) Object.Destroy(solidMaterial);
            sourceMaterial = candidate;

            if (candidate != null)
            {
                solidMaterial = new Material(candidate)
                {
                    name = "WingCommand_HudSolid",
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                solidMaterial = new Material(shader)
                {
                    name = "WingCommand_HudFallback",
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }

            if (solidMaterial.HasProperty("_BaseMap")) solidMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            if (solidMaterial.HasProperty("_MainTex")) solidMaterial.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (solidMaterial.HasProperty("_BaseMap_ST")) solidMaterial.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));
            if (solidMaterial.HasProperty("_ClipAboveY") && solidMaterial.GetFloat("_ClipAboveY") < 1f)
                solidMaterial.SetFloat("_ClipAboveY", 1.1f);
            if (solidMaterial.HasProperty("_HorizonDisc")) solidMaterial.SetFloat("_HorizonDisc", 0f);
            if (solidMaterial.HasProperty("_RadialFillAmount")) solidMaterial.SetFloat("_RadialFillAmount", 1f);
            if (solidMaterial.HasProperty("_BaseColor")) solidMaterial.SetColor("_BaseColor", Color.white);
            return solidMaterial;
        }

        public MeshRenderer CreateMeshRenderer(Transform parent, string name, Mesh mesh, int layer, PhysicalHUDCenter hudCenter)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, worldPositionStays: false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = EnsureMaterial(hudCenter);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return mr;
        }

        public static TextMeshPro CreateHudText(Transform parent, string name, TextMeshPro template, int layer,
            TextAlignmentOptions align)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, worldPositionStays: false);
            var tmp = go.AddComponent<TextMeshPro>();
            if (template != null)
            {
                if (template.font != null) tmp.font = template.font;
                if (template.fontSharedMaterial != null) tmp.fontSharedMaterial = template.fontSharedMaterial;
            }
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.extraPadding = false;
            tmp.richText = false;
            tmp.rectTransform.sizeDelta = new Vector2(60f, 4f);
            return tmp;
        }

        public static TextMeshPro FindHudTextTemplate(PhysicalHUDRoot hudRoot)
        {
            PhysicalHUDAppManager mgr = SceneSingleton<PhysicalHUDAppManager>.i;
            if (mgr != null && mgr.Apps != null)
            {
                TextMeshPro preferred = FindOnApps(mgr.Apps, typeof(PhysicalSpeedGauge))
                    ?? FindOnApps(mgr.Apps, typeof(PhysicalAltitudeGauge))
                    ?? FindOnApps(mgr.Apps, typeof(PhysicalBearing));
                if (preferred != null) return preferred;

                TextMeshPro anyApp = mgr.GetComponentInChildren<TextMeshPro>(includeInactive: true);
                if (anyApp != null) return anyApp;
            }
            return hudRoot != null ? hudRoot.GetComponentInChildren<TextMeshPro>(includeInactive: true) : null;
        }

        public static void SampleHudColors(TextMeshPro template, out Color primary, out Color warning, out Color alert)
        {
            ColorTheme ct = ThemeManager.Active != null ? ThemeManager.Active.ColorTheme : null;
            if (template != null && template.color.a > 0.1f)
            {
                primary = new Color(template.color.r, template.color.g, template.color.b, 1f);
            }
            else if (ct != null)
            {
                Color c = ct.AllClear;
                primary = new Color(c.r, c.g, c.b, 1f);
            }
            else
            {
                primary = new Color(0.55f, 1f, 0.85f, 1f);
            }
            warning = ct != null ? ct.Warning : new Color(1f, 0.82f, 0.25f, 1f);
            alert = ct != null ? ct.Alert : new Color(1f, 0.28f, 0.22f, 1f);
        }

        public void Dispose()
        {
            DestroyMesh(ref quadMesh);
            DestroyMesh(ref hollowChevronMesh);
            DestroyMesh(ref doubleChevronMesh);
            DestroyMesh(ref solidDiamondMesh);
            DestroyMesh(ref hollowDiamondMesh);
            DestroyMesh(ref combatCrossMesh);
            DestroyMesh(ref warningTriangleMesh);
            DestroyMesh(ref returnChevronMesh);
            if (solidMaterial != null) Object.Destroy(solidMaterial);
            if (legacyChevronSprite != null) Object.Destroy(legacyChevronSprite);
            if (legacyChevronTexture != null) Object.Destroy(legacyChevronTexture);
            if (legacyDoubleChevronSprite != null) Object.Destroy(legacyDoubleChevronSprite);
            if (legacyDoubleChevronTexture != null) Object.Destroy(legacyDoubleChevronTexture);
            solidMaterial = null;
            sourceMaterial = null;
            legacyChevronSprite = null;
            legacyChevronTexture = null;
            legacyDoubleChevronSprite = null;
            legacyDoubleChevronTexture = null;
        }

        private static void DestroyMesh(ref Mesh mesh)
        {
            if (mesh != null) Object.Destroy(mesh);
            mesh = null;
        }

        private static MeshRenderer FirstRenderer(PhysicalHUDCenter hudCenter)
        {
            if (hudCenter == null) return null;
            if (hudCenter.CompassInRenderer != null) return hudCenter.CompassInRenderer;
            if (hudCenter.WaterlineRenderer != null) return hudCenter.WaterlineRenderer;
            return hudCenter.FlightPathRenderer;
        }

        private static TextMeshPro FindOnApps(PhysicalHUDApp[] apps, Type targetType)
        {
            for (int i = 0; i < apps.Length; i++)
            {
                PhysicalHUDApp app = apps[i];
                if (app != null && app.GetType() == targetType)
                {
                    TextMeshPro tmp = app.GetComponentInChildren<TextMeshPro>(includeInactive: true);
                    if (tmp != null) return tmp;
                }
            }
            return null;
        }

        private static void AddStroke(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector2 a, Vector2 b, float halfWidth)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-5f) return;
            dir /= len;
            var perp = new Vector2(-dir.y, dir.x) * halfWidth;

            int baseIdx = verts.Count;
            verts.Add(new Vector3(a.x - perp.x, a.y - perp.y, 0f));
            verts.Add(new Vector3(b.x - perp.x, b.y - perp.y, 0f));
            verts.Add(new Vector3(b.x + perp.x, b.y + perp.y, 0f));
            verts.Add(new Vector3(a.x + perp.x, a.y + perp.y, 0f));

            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(0f, 1f));

            tris.Add(baseIdx);
            tris.Add(baseIdx + 3);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 1);
            tris.Add(baseIdx);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 3);
            tris.Add(baseIdx);
            tris.Add(baseIdx + 1);
            tris.Add(baseIdx + 2);
        }

        private static Mesh FinishMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
            };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildQuad()
        {
            var mesh = new Mesh
            {
                name = "WingCommand_HudQuad",
                hideFlags = HideFlags.HideAndDontSave,
            };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1, 0, 2, 3, 0, 1, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildHollowChevron()
        {
            var verts = new List<Vector3>(8);
            var uvs = new List<Vector2>(8);
            var tris = new List<int>(24);
            // Open downward V (-Y tip) so R_z aims: 0 = down, 180 = up, -90 = left, +90 = right.
            AddStroke(verts, uvs, tris, new Vector2(-0.46f, 0.32f), new Vector2(0f, -0.44f), 0.085f);
            AddStroke(verts, uvs, tris, new Vector2(0f, -0.44f), new Vector2(0.46f, 0.32f), 0.085f);
            return FinishMesh("WingCommand_HudHollowChevron", verts, uvs, tris);
        }

        private static Mesh BuildDoubleChevron()
        {
            var verts = new List<Vector3>(16);
            var uvs = new List<Vector2>(16);
            var tris = new List<int>(48);
            // Stacked downward Vs so R_z(-90/+90) draws Crisp << / >> rear-hemisphere arrows.
            AddStroke(verts, uvs, tris, new Vector2(-0.44f, 0.12f), new Vector2(0f, -0.52f), 0.075f);
            AddStroke(verts, uvs, tris, new Vector2(0f, -0.52f), new Vector2(0.44f, 0.12f), 0.075f);
            AddStroke(verts, uvs, tris, new Vector2(-0.44f, 0.54f), new Vector2(0f, -0.10f), 0.075f);
            AddStroke(verts, uvs, tris, new Vector2(0f, -0.10f), new Vector2(0.44f, 0.54f), 0.075f);
            return FinishMesh("WingCommand_HudDoubleChevron", verts, uvs, tris);
        }

        private static Mesh BuildSolidDiamond()
        {
            const float r = 0.34f;
            var mesh = new Mesh
            {
                name = "WingCommand_HudSolidDiamond",
                hideFlags = HideFlags.HideAndDontSave,
            };
            mesh.vertices = new[]
            {
                new Vector3(0f, r, 0f),
                new Vector3(r, 0f, 0f),
                new Vector3(0f, -r, 0f),
                new Vector3(-r, 0f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0.5f, 1f),
                new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 0.5f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildHollowDiamond()
        {
            const float r = 0.48f;
            const float hw = 0.085f;
            var verts = new List<Vector3>(16);
            var uvs = new List<Vector2>(16);
            var tris = new List<int>(48);
            var top = new Vector2(0f, r);
            var right = new Vector2(r, 0f);
            var bottom = new Vector2(0f, -r);
            var left = new Vector2(-r, 0f);
            AddStroke(verts, uvs, tris, top, right, hw);
            AddStroke(verts, uvs, tris, right, bottom, hw);
            AddStroke(verts, uvs, tris, bottom, left, hw);
            AddStroke(verts, uvs, tris, left, top, hw);
            return FinishMesh("WingCommand_HudHollowDiamond", verts, uvs, tris);
        }

        private static Mesh BuildCombatCross()
        {
            const float hw = 0.08f;
            var verts = new List<Vector3>(16);
            var uvs = new List<Vector2>(16);
            var tris = new List<int>(48);
            AddStroke(verts, uvs, tris, new Vector2(0f, 0.16f), new Vector2(0f, 0.50f), hw);
            AddStroke(verts, uvs, tris, new Vector2(0f, -0.16f), new Vector2(0f, -0.50f), hw);
            AddStroke(verts, uvs, tris, new Vector2(0.16f, 0f), new Vector2(0.50f, 0f), hw);
            AddStroke(verts, uvs, tris, new Vector2(-0.16f, 0f), new Vector2(-0.50f, 0f), hw);
            return FinishMesh("WingCommand_HudCombatCross", verts, uvs, tris);
        }

        private static Mesh BuildWarningTriangle()
        {
            const float hw = 0.085f;
            var verts = new List<Vector3>(12);
            var uvs = new List<Vector2>(12);
            var tris = new List<int>(36);
            var top = new Vector2(0f, 0.48f);
            var left = new Vector2(-0.46f, -0.38f);
            var right = new Vector2(0.46f, -0.38f);
            AddStroke(verts, uvs, tris, top, right, hw);
            AddStroke(verts, uvs, tris, right, left, hw);
            AddStroke(verts, uvs, tris, left, top, hw);
            return FinishMesh("WingCommand_HudWarningTriangle", verts, uvs, tris);
        }

        private static Mesh BuildReturnChevron()
        {
            const float hw = 0.085f;
            var verts = new List<Vector3>(12);
            var uvs = new List<Vector2>(12);
            var tris = new List<int>(36);
            AddStroke(verts, uvs, tris, new Vector2(0.22f, 0.40f), new Vector2(-0.34f, 0f), hw);
            AddStroke(verts, uvs, tris, new Vector2(-0.34f, 0f), new Vector2(0.22f, -0.40f), hw);
            AddStroke(verts, uvs, tris, new Vector2(-0.22f, 0f), new Vector2(0.44f, 0f), hw);
            return FinishMesh("WingCommand_HudReturnChevron", verts, uvs, tris);
        }

        private void BuildLegacyChevron(bool doubleStroke)
        {
            const int size = 20;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, mipChain: false)
            {
                name = doubleStroke ? "WingCommand_LegacyDoubleChevron" : "WingCommand_LegacyChevron",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[size * size];
            float strokeHalf = doubleStroke ? 1.15f : 1.35f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    float dist;
                    if (!doubleStroke)
                    {
                        dist = Mathf.Min(
                            DistToSegment(p, new Vector2(-0.78f, 0.52f), new Vector2(0f, -0.68f)),
                            DistToSegment(p, new Vector2(0f, -0.68f), new Vector2(0.78f, 0.52f)));
                    }
                    else
                    {
                        float d1 = Mathf.Min(
                            DistToSegment(p, new Vector2(-0.74f, 0.16f), new Vector2(0f, -0.82f)),
                            DistToSegment(p, new Vector2(0f, -0.82f), new Vector2(0.74f, 0.16f)));
                        float d2 = Mathf.Min(
                            DistToSegment(p, new Vector2(-0.74f, 0.82f), new Vector2(0f, -0.16f)),
                            DistToSegment(p, new Vector2(0f, -0.16f), new Vector2(0.74f, 0.82f)));
                        dist = Mathf.Min(d1, d2);
                    }
                    float pxDist = dist * (size * 0.5f);
                    float alpha = Mathf.Clamp01(strokeHalf + 0.5f - pxDist);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;

            if (doubleStroke)
            {
                legacyDoubleChevronTexture = tex;
                legacyDoubleChevronSprite = sprite;
            }
            else
            {
                legacyChevronTexture = tex;
                legacyChevronSprite = sprite;
            }
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
