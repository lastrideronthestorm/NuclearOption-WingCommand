using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    internal enum WmcBtnTone { Default, Primary, Danger, Caution, Quiet, Tab, Pill }

    /// <summary>Unity bridge for <see cref="WmcPalette"/>: pulls live vanilla theme colours through <see cref="AvTheme"/>,
    /// skins WingCommand's button tones and remaps any cyan-blue AvTokens graphics under WMC roots without editing the
    /// vendored AvionicsUi kit.</summary>
    internal static class WmcVanillaTheme
    {
        private static WmcRgb ToRgb(Color c) => new WmcRgb(c.r, c.g, c.b, c.a);
        private static Color ToColor(WmcRgb c) => new Color(c.R, c.G, c.B, c.A);

        public static WmcPalette Current => WmcPalette.FromTheme(
            ToRgb(AvTheme.Accent),
            ToRgb(AvTheme.Friendly),
            ToRgb(AvTheme.Warning),
            ToRgb(AvTheme.Alert));

        public static Color Ground => ToColor(Current.Ground);
        public static Color Surface => ToColor(Current.Surface);
        public static Color SurfaceRaised => ToColor(Current.SurfaceRaised);
        public static Color SurfaceInert => ToColor(Current.SurfaceInert);
        public static Color SurfaceSelected => ToColor(Current.SurfaceSelected);
        public static Color SurfaceTrack => ToColor(Current.SurfaceTrack);
        public static Color Frame => ToColor(Current.Frame);
        public static Color Hairline => ToColor(Current.Hairline);
        public static Color BorderActive => ToColor(Current.BorderActive);
        public static Color Accent => ToColor(Current.Accent);
        public static Color Friendly => ToColor(Current.Friendly);
        public static Color Warning => ToColor(Current.Warning);
        public static Color Alert => ToColor(Current.Alert);
        public static Color RailReady => ToColor(Current.RailReady);
        public static Color RailCaution => ToColor(Current.RailCaution);
        public static Color RailDanger => ToColor(Current.RailDanger);
        public static Color RailInfo => ToColor(Current.RailInfo);
        public static Color RailInert => ToColor(Current.RailInert);
        public static Color TextPrimary => ToColor(Current.TextPrimary);
        public static Color TextAccent => ToColor(Current.TextAccent);
        public static Color TextDim => ToColor(Current.TextDim);
        public static Color TextMuted => ToColor(Current.TextMuted);
        public static Color TextInk => ToColor(Current.TextInk);

        /// <summary>Colours an <see cref="AvButton"/> using vanilla green/amber/red/charcoal tones while preserving hover and
        /// pressed feedback via <see cref="AvButton.SetCustomColors"/>.</summary>
        public static void ApplyButton(AvButton btn, WmcBtnTone tone, bool latched = false)
        {
            if (btn == null) return;
            WmcPalette p = Current;
            Color accent = ToColor(p.Accent);
            Color warn = ToColor(p.Warning);
            Color alert = ToColor(p.Alert);
            Color surf = ToColor(p.Surface);
            Color surfInert = ToColor(p.SurfaceInert);
            Color surfRaised = ToColor(p.SurfaceRaised);
            Color frame = ToColor(p.Frame);
            Color hairline = ToColor(p.Hairline);
            Color textPrimary = ToColor(p.TextPrimary);
            Color textDim = ToColor(p.TextDim);
            Color textAccent = ToColor(p.TextAccent);

            Color fill, edge, text;
            switch (tone)
            {
                case WmcBtnTone.Primary:
                    fill = latched ? accent.WithAlpha(0.32f) : accent.WithAlpha(0.20f);
                    edge = latched ? Color.Lerp(accent, Color.white, 0.25f) : accent.WithAlpha(0.88f);
                    text = latched ? Color.white : textPrimary;
                    break;
                case WmcBtnTone.Danger:
                    fill = latched ? alert.WithAlpha(0.34f) : alert.WithAlpha(0.16f);
                    edge = latched ? Color.Lerp(alert, Color.white, 0.20f) : alert.WithAlpha(0.82f);
                    text = latched ? Color.white : Color.Lerp(alert, Color.white, 0.35f);
                    break;
                case WmcBtnTone.Caution:
                    fill = latched ? warn.WithAlpha(0.34f) : warn.WithAlpha(0.16f);
                    edge = latched ? Color.Lerp(warn, Color.white, 0.20f) : warn.WithAlpha(0.82f);
                    text = latched ? Color.white : Color.Lerp(warn, Color.white, 0.35f);
                    break;
                case WmcBtnTone.Quiet:
                    fill = latched ? accent.WithAlpha(0.22f) : surfInert.WithAlpha(0.82f);
                    edge = latched ? accent.WithAlpha(0.85f) : hairline;
                    text = latched ? textPrimary : textDim;
                    break;
                case WmcBtnTone.Tab:
                    fill = latched ? Color.Lerp(surfRaised, accent, 0.20f).WithAlpha(0.96f) : surfInert.WithAlpha(0.92f);
                    edge = latched ? accent.WithAlpha(0.92f) : hairline;
                    text = latched ? textPrimary : textDim;
                    break;
                case WmcBtnTone.Pill:
                    fill = latched ? accent.WithAlpha(0.26f) : surfInert.WithAlpha(0.88f);
                    edge = latched ? accent.WithAlpha(0.95f) : hairline;
                    text = latched ? textAccent : textDim;
                    break;
                default:
                    fill = latched ? accent.WithAlpha(0.28f) : surf.WithAlpha(0.92f);
                    edge = latched ? accent.WithAlpha(0.95f) : frame;
                    text = latched ? Color.white : textPrimary;
                    break;
            }
            btn.SetCustomColors(fill, edge, text);
        }

        /// <summary>Colours a rail image directly from the vanilla palette.</summary>
        public static Color RailColor(string railClass)
        {
            WmcPalette p = Current;
            switch (WmcStyle.RailOf(railClass))
            {
                case "ready": return ToColor(p.RailReady);
                case "armed":
                case "cooling":
                case "contested": return ToColor(p.RailCaution);
                case "danger":
                case "hostile": return ToColor(p.RailDanger);
                case "info": return ToColor(p.RailInfo);
                default: return ToColor(p.RailInert);
            }
        }

        /// <summary>Colours a fuel/ammo/hull level word directly from the vanilla palette.</summary>
        public static Color LevelColor(string level)
        {
            WmcPalette p = Current;
            return level == "bad" ? ToColor(p.RailDanger)
                : level == "warn" ? ToColor(p.RailCaution)
                : level == "ok" ? ToColor(p.RailReady)
                : ToColor(p.TextPrimary);
        }

        /// <summary>Skins an AvKit.Popup root once it opens (popups keep their own background and row colours).</summary>
        public static void SkinPopup(GameObject popupRoot)
        {
            if (popupRoot == null) return;
            Transform list = popupRoot.transform.Find("PopupList");
            if (list != null && list.GetComponent<Image>() is Image bg)
            {
                bg.sprite = null;
                bg.type = Image.Type.Simple;
                bg.color = Ground.WithAlpha(0.97f);
            }
            SkinTree(popupRoot.transform as RectTransform, skinButtons: false);
        }

        /// <summary>Walks every Image and TMP_Text under <paramref name="root"/> and remaps blue-cyan AvTokens colours to
        /// the live vanilla palette. Also softens AvDisplayGlass's cyan edge tint and styles non-custom AvButtons.</summary>
        public static void SkinTree(RectTransform root, bool skinButtons = true)
        {
            if (root == null) return;
            WmcPalette p = Current;

            foreach (Image img in root.GetComponentsInChildren<Image>(true))
            {
                if (img == null) continue;
                if (img.gameObject.name == "DisplayGlass")
                {
                    img.color = new Color(p.Accent.R * 0.45f + 0.55f, p.Accent.G * 0.45f + 0.55f, p.Accent.B * 0.45f + 0.55f, 0.22f);
                    continue;
                }
                if (img.gameObject.name == "PopupList")
                {
                    img.sprite = null;
                    img.type = Image.Type.Simple;
                    img.color = ToColor(p.Ground).WithAlpha(0.97f);
                    continue;
                }
                Color next = ToColor(WmcPalette.RemapAvColor(ToRgb(img.color), p));
                if (next != img.color) img.color = next;
            }

            foreach (TMP_Text txt in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (txt == null) continue;
                Color next = ToColor(WmcPalette.RemapAvColor(ToRgb(txt.color), p));
                if (next != txt.color) txt.color = next;
            }

            if (!skinButtons) return;
            foreach (AvButton btn in root.GetComponentsInChildren<AvButton>(true))
            {
                if (btn == null || btn.gameObject.name == "HitTarget") continue;
                Image fill = btn.GetComponent<Image>();
                if (fill != null)
                {
                    Color next = ToColor(WmcPalette.RemapAvColor(ToRgb(fill.color), p));
                    if (next != fill.color) fill.color = next;
                }
            }
        }
    }
}
