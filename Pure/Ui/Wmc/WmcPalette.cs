using System;

namespace WingCommand
{
    /// <summary>Self-contained sRGB colour value so Pure/ stays free of Avionics and engine references.</summary>
    internal readonly struct WmcRgb
    {
        public readonly float R, G, B, A;

        public WmcRgb(float r, float g, float b, float a = 1f)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public WmcRgb WithAlpha(float a) => new WmcRgb(R, G, B, a);

        public WmcRgb Scaled(float factor) => new WmcRgb(R * factor, G * factor, B * factor, A);

        public static WmcRgb Lerp(WmcRgb from, WmcRgb to, float t) =>
            new WmcRgb(from.R + (to.R - from.R) * t,
                from.G + (to.G - from.G) * t,
                from.B + (to.B - from.B) * t,
                from.A + (to.A - from.A) * t);

        public WmcRgb Over(WmcRgb background) =>
            new WmcRgb(R * A + background.R * (1f - A),
                G * A + background.G * (1f - A),
                B * A + background.B * (1f - A),
                1f);

        public float RelativeLuminance =>
            0.2126f * Linear(R) + 0.7152f * Linear(G) + 0.0722f * Linear(B);

        private static float Linear(float c) =>
            c <= 0.03928f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4);

        public static float Contrast(WmcRgb a, WmcRgb b)
        {
            float la = a.RelativeLuminance;
            float lb = b.RelativeLuminance;
            if (la < lb)
            {
                float t = la;
                la = lb;
                lb = t;
            }
            return (la + 0.05f) / (lb + 0.05f);
        }

        public static readonly WmcRgb White = new WmcRgb(1f, 1f, 1f, 1f);
    }

    /// <summary>Vanilla Nuclear Option TacScreen MFD colour palette derived from the live theme's operational colours
    /// (zero cyan-blue AvTokens surfaces). Engine-free so contrast and remapping rules are unit-tested.</summary>
    internal readonly struct WmcPalette
    {
        public readonly WmcRgb Ground;
        public readonly WmcRgb Surface;
        public readonly WmcRgb SurfaceRaised;
        public readonly WmcRgb SurfaceInert;
        public readonly WmcRgb SurfaceSelected;
        public readonly WmcRgb SurfaceTrack;

        public readonly WmcRgb Frame;
        public readonly WmcRgb Hairline;
        public readonly WmcRgb BorderActive;

        public readonly WmcRgb Accent;
        public readonly WmcRgb Friendly;
        public readonly WmcRgb Warning;
        public readonly WmcRgb Alert;

        public readonly WmcRgb RailReady;
        public readonly WmcRgb RailCaution;
        public readonly WmcRgb RailDanger;
        public readonly WmcRgb RailInfo;
        public readonly WmcRgb RailInert;

        public readonly WmcRgb TextPrimary;
        public readonly WmcRgb TextAccent;
        public readonly WmcRgb TextDim;
        public readonly WmcRgb TextMuted;
        public readonly WmcRgb TextInk;

        public static readonly WmcRgb DefaultAccent = new WmcRgb(0.220f, 0.941f, 0.376f, 1f);   // #38F060
        public static readonly WmcRgb DefaultFriendly = new WmcRgb(0.298f, 0.910f, 0.439f, 1f); // #4CE870
        public static readonly WmcRgb DefaultWarning = new WmcRgb(1.000f, 0.690f, 0.125f, 1f);  // #FFB020
        public static readonly WmcRgb DefaultAlert = new WmcRgb(1.000f, 0.251f, 0.220f, 1f);    // #FF4038

        public static WmcPalette VanillaDefault => FromTheme(DefaultAccent, DefaultFriendly, DefaultWarning, DefaultAlert);

        public WmcPalette(
            WmcRgb ground, WmcRgb surface, WmcRgb surfaceRaised, WmcRgb surfaceInert, WmcRgb surfaceSelected, WmcRgb surfaceTrack,
            WmcRgb frame, WmcRgb hairline, WmcRgb borderActive,
            WmcRgb accent, WmcRgb friendly, WmcRgb warning, WmcRgb alert,
            WmcRgb railReady, WmcRgb railCaution, WmcRgb railDanger, WmcRgb railInfo, WmcRgb railInert,
            WmcRgb textPrimary, WmcRgb textAccent, WmcRgb textDim, WmcRgb textMuted, WmcRgb textInk)
        {
            Ground = ground;
            Surface = surface;
            SurfaceRaised = surfaceRaised;
            SurfaceInert = surfaceInert;
            SurfaceSelected = surfaceSelected;
            SurfaceTrack = surfaceTrack;
            Frame = frame;
            Hairline = hairline;
            BorderActive = borderActive;
            Accent = accent;
            Friendly = friendly;
            Warning = warning;
            Alert = alert;
            RailReady = railReady;
            RailCaution = railCaution;
            RailDanger = railDanger;
            RailInfo = railInfo;
            RailInert = railInert;
            TextPrimary = textPrimary;
            TextAccent = textAccent;
            TextDim = textDim;
            TextMuted = textMuted;
            TextInk = textInk;
        }

        public static WmcPalette FromTheme(WmcRgb accent, WmcRgb friendly, WmcRgb warning, WmcRgb alert)
        {
            WmcRgb a = accent.WithAlpha(1f);
            WmcRgb f = friendly.WithAlpha(1f);
            WmcRgb w = warning.WithAlpha(1f);
            WmcRgb al = alert.WithAlpha(1f);

            WmcRgb ground = WmcRgb.Lerp(new WmcRgb(0.020f, 0.039f, 0.024f, 1f), a.Scaled(0.06f), 0.18f).WithAlpha(0.95f);
            WmcRgb surfaceInert = WmcRgb.Lerp(new WmcRgb(0.027f, 0.055f, 0.035f, 1f), a.Scaled(0.08f), 0.18f).WithAlpha(0.92f);
            WmcRgb surface = WmcRgb.Lerp(new WmcRgb(0.035f, 0.075f, 0.043f, 1f), a.Scaled(0.11f), 0.18f).WithAlpha(0.94f);
            WmcRgb surfaceRaised = WmcRgb.Lerp(new WmcRgb(0.063f, 0.133f, 0.082f, 1f), a.Scaled(0.16f), 0.18f).WithAlpha(0.96f);
            WmcRgb surfaceSelected = WmcRgb.Lerp(surfaceRaised.WithAlpha(1f), a, 0.22f).WithAlpha(0.96f);
            WmcRgb surfaceTrack = WmcRgb.Lerp(surfaceInert.WithAlpha(1f), a, 0.22f).WithAlpha(0.60f);

            WmcRgb frame = WmcRgb.Lerp(new WmcRgb(0.10f, 0.14f, 0.11f, 1f), a, 0.48f).WithAlpha(0.88f);
            WmcRgb hairline = WmcRgb.Lerp(new WmcRgb(0.08f, 0.11f, 0.09f, 1f), a, 0.26f).WithAlpha(0.72f);
            WmcRgb borderActive = a.WithAlpha(0.95f);

            WmcRgb railInfo = WmcRgb.Lerp(a, WmcRgb.White, 0.18f).WithAlpha(1f);
            WmcRgb railInert = WmcRgb.Lerp(new WmcRgb(0.18f, 0.22f, 0.19f, 1f), a, 0.15f).WithAlpha(0.75f);

            WmcRgb textPrimary = WmcRgb.Lerp(WmcRgb.White, a, 0.10f).WithAlpha(1f);
            WmcRgb textAccent = WmcRgb.Lerp(a, WmcRgb.White, 0.28f).WithAlpha(1f);
            WmcRgb textDim = WmcRgb.Lerp(new WmcRgb(0.68f, 0.76f, 0.70f, 1f), a, 0.16f).WithAlpha(1f);
            WmcRgb textMuted = WmcRgb.Lerp(new WmcRgb(0.49f, 0.58f, 0.51f, 1f), a, 0.12f).WithAlpha(1f);
            WmcRgb textInk = new WmcRgb(0.01f, 0.06f, 0.02f, 1f);

            return new WmcPalette(
                ground, surface, surfaceRaised, surfaceInert, surfaceSelected, surfaceTrack,
                frame, hairline, borderActive,
                a, f, w, al,
                a, w, al, railInfo, railInert,
                textPrimary, textAccent, textDim, textMuted, textInk);
        }

        private const float MatchTolerance = 0.07f;

        private readonly struct ColorTarget
        {
            public readonly float R, G, B;
            public readonly int Slot;

            public ColorTarget(int hex, int slot)
            {
                R = ((hex >> 16) & 0xFF) / 255f;
                G = ((hex >> 8) & 0xFF) / 255f;
                B = (hex & 0xFF) / 255f;
                Slot = slot;
            }
        }

        private const int SlotGround = 0, SlotSurfaceInert = 1, SlotSurface = 2, SlotSurfaceRaised = 3,
            SlotBand = 4, SlotSurfaceTrack = 5, SlotHairline = 6, SlotFrame = 7,
            SlotRailInfo = 8, SlotRailInert = 9, SlotTextDim = 10, SlotTextMuted = 11, SlotTextPrimary = 12;

        private static readonly ColorTarget[] AvSignatures =
        {
            new ColorTarget(0x050A0F, SlotGround),        // Ground
            new ColorTarget(0x070E14, SlotGround),        // SurfaceSunken
            new ColorTarget(0x081218, SlotSurfaceInert),  // SurfaceInert
            new ColorTarget(0x0A141C, SlotSurface),       // Surface
            new ColorTarget(0x12222C, SlotSurfaceRaised), // SurfaceRaised
            new ColorTarget(0x8ED6E8, SlotBand),          // Band
            new ColorTarget(0x679AAC, SlotSurfaceTrack),  // SurfaceTrack
            new ColorTarget(0x2B4F5B, SlotHairline),      // BorderSubtle
            new ColorTarget(0x36606D, SlotHairline),      // Hairline
            new ColorTarget(0x5A9EAF, SlotFrame),         // Frame
            new ColorTarget(0x427D8C, SlotFrame),         // PanelEdge
            new ColorTarget(0x80C2D9, SlotRailInfo),      // RailInfo
            new ColorTarget(0x3D5660, SlotRailInert),     // RailInert
            new ColorTarget(0xBCD8DE, SlotTextDim),       // TextDim
            new ColorTarget(0x7796A1, SlotTextMuted),     // TextMuted
            new ColorTarget(0xEDF8FA, SlotTextPrimary),   // TextPrimary
        };

        /// <summary>Remaps known blue-cyan AvTokens / avionics.avss RGB signatures to the vanilla palette.
        /// Operational colours (warning, alert, accent, element colours, pure white/clear) pass through untouched.</summary>
        public static WmcRgb RemapAvColor(WmcRgb c, in WmcPalette p)
        {
            if (c.A <= 0.005f) return c;
            int bestSlot = -1;
            float bestDistSq = MatchTolerance * MatchTolerance;
            for (int i = 0; i < AvSignatures.Length; i++)
            {
                ColorTarget s = AvSignatures[i];
                float dr = c.R - s.R;
                float dg = c.G - s.G;
                float db = c.B - s.B;
                float d2 = dr * dr + dg * dg + db * db;
                if (d2 <= bestDistSq)
                {
                    bestDistSq = d2;
                    bestSlot = s.Slot;
                }
            }
            if (bestSlot < 0) return c;

            switch (bestSlot)
            {
                case SlotGround: return p.Ground.WithAlpha(c.A * p.Ground.A);
                case SlotSurfaceInert: return p.SurfaceInert.WithAlpha(c.A * p.SurfaceInert.A);
                case SlotSurface: return p.Surface.WithAlpha(c.A * p.Surface.A);
                case SlotSurfaceRaised: return p.SurfaceRaised.WithAlpha(c.A * p.SurfaceRaised.A);
                case SlotBand: return p.Accent.WithAlpha(c.A);
                case SlotSurfaceTrack: return p.SurfaceTrack.WithAlpha(c.A);
                case SlotHairline: return p.Hairline.WithAlpha(c.A);
                case SlotFrame: return p.Frame.WithAlpha(c.A);
                case SlotRailInfo: return p.TextAccent.WithAlpha(c.A);
                case SlotRailInert: return p.RailInert.WithAlpha(c.A);
                case SlotTextDim: return p.TextDim.WithAlpha(c.A);
                case SlotTextMuted: return p.TextMuted.WithAlpha(c.A);
                case SlotTextPrimary: return p.TextPrimary.WithAlpha(c.A);
                default: return c;
            }
        }
    }
}
