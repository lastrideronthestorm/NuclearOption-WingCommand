using System;
using System.Collections.Generic;

namespace WingCommand
{
    internal enum AwacsCapability : byte { None = 0, DirectionalRadar = 1, DedicatedAwacs = 2 }

    internal struct AwacsCandidate
    {
        public uint Id;
        public int Number;
        public AwacsCapability Capability;
    }

    /// <summary>Engine-free AWACS eligibility, standoff orbit altitude, and selection rules.</summary>
    internal static class AwacsRules
    {
        public static float DefaultAltitude = 3500f, FloorClearance = 1500f, OmniConeMinDeg = 175f;
        public static float DefaultOrbitRadius = 5000f, MinOrbitRadius = 1500f, MaxOrbitRadius = 25000f;

        public static readonly float[] OrbitPresets = { 2000f, 5000f, 10000f, 18000f };
        public static readonly string[] OrbitPresetLabels = { "2 KM", "5 KM", "10 KM", "18 KM" };

        public static float ClampOrbitRadius(float radius) =>
            float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0f
                ? DefaultOrbitRadius
                : Scalar.Clamp(radius, MinOrbitRadius, MaxOrbitRadius);

        public static int PresetIndex(float radius)
        {
            for (int i = 0; i < OrbitPresets.Length; i++)
                if (Math.Abs(radius - OrbitPresets[i]) <= 250f) return i;
            return -1;
        }

        public static float StepOrbitPreset(float current, int delta)
        {
            if (delta == 0) return ClampOrbitRadius(current);
            int idx = PresetIndex(current);
            if (idx < 0)
            {
                if (delta > 0)
                {
                    for (int i = 0; i < OrbitPresets.Length; i++)
                        if (OrbitPresets[i] > current + 250f) return OrbitPresets[i];
                    return OrbitPresets[OrbitPresets.Length - 1];
                }
                for (int i = OrbitPresets.Length - 1; i >= 0; i--)
                    if (OrbitPresets[i] < current - 250f) return OrbitPresets[i];
                return OrbitPresets[0];
            }
            int next = idx + (delta > 0 ? 1 : -1);
            if (next < 0) next = 0;
            if (next >= OrbitPresets.Length) next = OrbitPresets.Length - 1;
            return OrbitPresets[next];
        }

        /// <summary>Steps an AWACS orbit radius up or down to the next whole-kilometre increment (clamped to [MinOrbitRadius, MaxOrbitRadius]).</summary>
        public static float NudgeOrbitRadius(float current, int delta)
        {
            float r = ClampOrbitRadius(current);
            if (delta == 0) return r;
            float km = r / 1000f;
            float nextKm = delta > 0
                ? (float)Math.Floor(km + 0.05f) + 1f
                : (float)Math.Ceiling(km - 0.05f) - 1f;
            return ClampOrbitRadius(nextKm * 1000f);
        }

        public static float CycleOrbitPreset(float current)
        {
            int idx = PresetIndex(current);
            if (idx < 0)
            {
                for (int i = 0; i < OrbitPresets.Length; i++)
                    if (OrbitPresets[i] > current + 250f) return OrbitPresets[i];
                return OrbitPresets[0];
            }
            return OrbitPresets[(idx + 1) % OrbitPresets.Length];
        }

        public static string OrbitLabel(float radiusMetres) =>
            "R " + (radiusMetres / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " KM";

        public static string OrbitShortLabel(float radiusMetres)
        {
            float km = radiusMetres / 1000f;
            float rounded = (float)Math.Round(km);
            return Math.Abs(km - rounded) < 0.05f
                ? rounded.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KM"
                : km.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " KM";
        }

        public static AwacsCapability Classify(bool hasRadar, bool hasMountedRadome, float radarConeDeg)
        {
            if (!hasRadar) return AwacsCapability.None;
            if (hasMountedRadome || radarConeDeg <= 0f || radarConeDeg >= OmniConeMinDeg)
                return AwacsCapability.DedicatedAwacs;
            return AwacsCapability.DirectionalRadar;
        }

        public static float OrbitAltitude(float requestedAlt, float currentY, float floorY, float maxAlt)
        {
            if (!float.IsNaN(requestedAlt) && requestedAlt > 0f)
                return Scalar.Clamp(requestedAlt, 0f, maxAlt);
            float overFloor = float.IsNaN(floorY) ? 0f : floorY + FloorClearance;
            float baseY = float.IsNaN(currentY) ? 0f : currentY;
            return Scalar.Clamp(Math.Max(DefaultAltitude, Math.Max(baseY, overFloor)), 0f, maxAlt);
        }

        public static bool Pick(AwacsCandidate[] candidates, int count, ScopeKind scopeKind,
            List<uint> chosenIds, out string refusal)
        {
            chosenIds.Clear();
            refusal = null;
            if (candidates == null || count <= 0)
            {
                refusal = "no wingmen available";
                return false;
            }
            if (count > candidates.Length) count = candidates.Length;

            if (scopeKind == ScopeKind.Wing)
            {
                bool anyDirectional = false;
                for (int i = 0; i < count; i++)
                {
                    AwacsCandidate c = candidates[i];
                    if (c.Capability == AwacsCapability.DedicatedAwacs)
                    {
                        if (!chosenIds.Contains(c.Id)) chosenIds.Add(c.Id);
                    }
                    else if (c.Capability == AwacsCapability.DirectionalRadar)
                    {
                        anyDirectional = true;
                    }
                }
                if (chosenIds.Count > 0) return true;
                refusal = anyDirectional
                    ? "no radome/360° AWACS in wing (select a radar jet to assign)"
                    : "nobody in the wing carries a radar";
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                AwacsCandidate c = candidates[i];
                if (c.Capability != AwacsCapability.None && !chosenIds.Contains(c.Id))
                    chosenIds.Add(c.Id);
            }
            if (chosenIds.Count > 0) return true;
            refusal = count == 1
                ? "#" + candidates[0].Number + " carries no radar"
                : "nobody selected carries a radar";
            return false;
        }
    }
}
