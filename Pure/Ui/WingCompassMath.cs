using System;
using System.Globalization;

namespace WingCommand
{
    /// <summary>Pure horizontal bearing projection and overlap-stacking math for the HUD compass tape.
    /// Matches Nuclear Option's 90-degree visible compass window (UV width 0.25 of 360 degrees) and Unity's
    /// +Z = North (0 deg), +X = East (90 deg) heading convention.</summary>
    internal static class WingCompassMath
    {
        public const float TapeSpanDeg = 90f;
        public const float HalfTapeSpanDeg = 45f;
        public const float RearHemisphereDeg = 120f;
        public const float ProximityDimMetres = 1000f;
        public const float ProximityFullMetres = 2000f;
        public const float ProximityMinAlpha = 0.60f;

        public enum CompassEdge : byte
        {
            Inside = 0,
            Left = 1,
            Right = 2,
        }

        public readonly struct CompassProjection
        {
            public readonly float NormalizedX;
            public readonly float RelativeBearingDeg;
            public readonly CompassEdge Edge;

            public CompassProjection(float normalizedX, float relativeBearingDeg, CompassEdge edge)
            {
                NormalizedX = normalizedX;
                RelativeBearingDeg = relativeBearingDeg;
                Edge = edge;
            }
        }

        /// <summary>Computes horizontal bearing in [0, 360) from horizontal offset (dx, dz). Returns false if
        /// the horizontal distance is negligible or non-finite.</summary>
        public static bool TryBearingDeg(float dx, float dz, out float bearingDeg)
        {
            float distSq = dx * dx + dz * dz;
            if (!(distSq >= 1e-4f) || float.IsInfinity(distSq))
            {
                bearingDeg = 0f;
                return false;
            }
            float deg = (float)(Math.Atan2(dx, dz) * (180.0 / Math.PI));
            if (deg < 0f) deg += 360f;
            if (deg >= 360f) deg -= 360f;
            bearingDeg = deg;
            return true;
        }

        /// <summary>Shortest signed turn angle from <paramref name="headingDeg"/> to <paramref name="targetBearingDeg"/>
        /// in (-180, +180].</summary>
        public static float WrapDeltaDeg(float targetBearingDeg, float headingDeg)
        {
            float d = (targetBearingDeg - headingDeg) % 360f;
            if (d > 180f) d -= 360f;
            if (d <= -180f) d += 360f;
            return d;
        }

        /// <summary>Projects a bearing onto [-1, +1] across a compass tape spanning +/-<paramref name="halfSpanDeg"/>,
        /// clamping out-of-range bearings to the corresponding edge.</summary>
        public static CompassProjection Project(float targetBearingDeg, float headingDeg, float halfSpanDeg = HalfTapeSpanDeg)
        {
            if (halfSpanDeg <= 1e-3f) halfSpanDeg = HalfTapeSpanDeg;
            float delta = WrapDeltaDeg(targetBearingDeg, headingDeg);
            if (delta < -halfSpanDeg) return new CompassProjection(-1f, delta, CompassEdge.Left);
            if (delta > halfSpanDeg) return new CompassProjection(1f, delta, CompassEdge.Right);
            return new CompassProjection(delta / halfSpanDeg, delta, CompassEdge.Inside);
        }

        /// <summary>Zero-allocation greedy vertical staggering for markers that share or crowd the same compass
        /// position (for example multiple wingmen clamped to the same tape edge).</summary>
        public static void AssignStackTiers(float[] normalizedX, int count, int[] tiersOut, float minGapNormalized = 0.14f)
        {
            if (normalizedX == null || tiersOut == null || count <= 0) return;
            int n = Math.Min(count, Math.Min(normalizedX.Length, tiersOut.Length));
            for (int i = 0; i < n; i++)
            {
                float x = normalizedX[i];
                int tier = 0;
                while (true)
                {
                    bool blocked = false;
                    for (int j = 0; j < i; j++)
                    {
                        if (tiersOut[j] == tier && Math.Abs(x - normalizedX[j]) < minGapNormalized)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (!blocked) break;
                    tier++;
                }
                tiersOut[i] = tier;
            }
        }

        public static bool IsRearHemisphere(float relativeBearingDeg) => Math.Abs(relativeBearingDeg) > RearHemisphereDeg;

        public static float ProximityAlpha(float distanceMetres, bool isAlert)
        {
            if (isAlert) return 1f;
            if (float.IsNaN(distanceMetres) || distanceMetres <= ProximityDimMetres) return ProximityMinAlpha;
            if (distanceMetres >= ProximityFullMetres) return 1f;
            return ProximityMinAlpha + (1f - ProximityMinAlpha)
                * ((distanceMetres - ProximityDimMetres) / (ProximityFullMetres - ProximityDimMetres));
        }

        public static string CompassBadge(string elementBadge, int memberNumber, bool multiElement)
        {
            if (!multiElement) return memberNumber.ToString(CultureInfo.InvariantCulture);
            return !string.IsNullOrEmpty(elementBadge) ? elementBadge : memberNumber.ToString(CultureInfo.InvariantCulture);
        }
    }
}
