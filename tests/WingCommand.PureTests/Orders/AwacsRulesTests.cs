using System.Collections.Generic;
using Xunit;

namespace WingCommand.PureTests
{
    public class AwacsRulesTests
    {
        [Fact]
        public void ClassifyDistinguishesNoRadarFighterConeAndOmniRadome()
        {
            Assert.Equal(AwacsCapability.None, AwacsRules.Classify(false, false, 0f));
            Assert.Equal(AwacsCapability.None, AwacsRules.Classify(false, true, 0f));
            Assert.Equal(AwacsCapability.DirectionalRadar, AwacsRules.Classify(true, false, 60f));
            Assert.Equal(AwacsCapability.DirectionalRadar, AwacsRules.Classify(true, false, 120f));
            Assert.Equal(AwacsCapability.DedicatedAwacs, AwacsRules.Classify(true, false, 0f));
            Assert.Equal(AwacsCapability.DedicatedAwacs, AwacsRules.Classify(true, false, 180f));
            Assert.Equal(AwacsCapability.DedicatedAwacs, AwacsRules.Classify(true, true, 60f));
        }

        [Fact]
        public void WingScopePicksOnlyDedicatedAwacsAndRefusesFighterOnlyWing()
        {
            var chosen = new List<uint>();

            var mixed = new[]
            {
                new AwacsCandidate { Id = 10u, Number = 2, Capability = AwacsCapability.DirectionalRadar },
                new AwacsCandidate { Id = 20u, Number = 3, Capability = AwacsCapability.DedicatedAwacs },
                new AwacsCandidate { Id = 30u, Number = 4, Capability = AwacsCapability.None },
            };
            Assert.True(AwacsRules.Pick(mixed, mixed.Length, ScopeKind.Wing, chosen, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(new[] { 20u }, chosen);

            var fightersOnly = new[]
            {
                new AwacsCandidate { Id = 10u, Number = 2, Capability = AwacsCapability.DirectionalRadar },
                new AwacsCandidate { Id = 30u, Number = 3, Capability = AwacsCapability.None },
            };
            Assert.False(AwacsRules.Pick(fightersOnly, fightersOnly.Length, ScopeKind.Wing, chosen, out refusal));
            Assert.Empty(chosen);
            Assert.Contains("radome", refusal);

            var noRadar = new[]
            {
                new AwacsCandidate { Id = 30u, Number = 2, Capability = AwacsCapability.None },
            };
            Assert.False(AwacsRules.Pick(noRadar, noRadar.Length, ScopeKind.Wing, chosen, out refusal));
            Assert.Contains("no", refusal);
        }

        [Fact]
        public void ScopedSelectionAllowsDirectionalRadarPicketAndRefusesNonRadarByNumber()
        {
            var chosen = new List<uint>();

            var picket = new[]
            {
                new AwacsCandidate { Id = 10u, Number = 2, Capability = AwacsCapability.DirectionalRadar },
                new AwacsCandidate { Id = 30u, Number = 3, Capability = AwacsCapability.None },
            };
            Assert.True(AwacsRules.Pick(picket, picket.Length, ScopeKind.Members, chosen, out string refusal));
            Assert.Null(refusal);
            Assert.Equal(new[] { 10u }, chosen);

            var singleNoRadar = new[]
            {
                new AwacsCandidate { Id = 30u, Number = 2, Capability = AwacsCapability.None },
            };
            Assert.False(AwacsRules.Pick(singleNoRadar, singleNoRadar.Length, ScopeKind.Members, chosen, out refusal));
            Assert.Equal("#2 carries no radar", refusal);
        }

        [Fact]
        public void OrbitAltitudeEnforcesStandoffFloorAndHonorsExplicitRequest()
        {
            Assert.Equal(3500f, AwacsRules.OrbitAltitude(float.NaN, 1200f, float.NaN, 15000f));
            Assert.Equal(4500f, AwacsRules.OrbitAltitude(float.NaN, 4500f, 1000f, 15000f));
            Assert.Equal(5000f, AwacsRules.OrbitAltitude(float.NaN, 1200f, 3500f, 15000f));
            Assert.Equal(6200f, AwacsRules.OrbitAltitude(6200f, 1200f, 3500f, 15000f));
            Assert.Equal(15000f, AwacsRules.OrbitAltitude(20000f, 1200f, 3500f, 15000f));
        }

        [Fact]
        public void ResolveAwacsDetachesEvenSingleWingmanAndRetasksExistingAwacsElementInPlace()
        {
            var roster = new ElementRoster();
            roster.Add(100u);

            ScopeTarget first = roster.ResolveAwacs(new[] { 100u });
            Assert.Equal(1, first.Element);
            Assert.True(first.Detached);
            Assert.Equal(1, roster.ElementOf(100u));

            ScopeTarget second = roster.ResolveAwacs(new[] { 100u });
            Assert.Equal(1, second.Element);
            Assert.False(second.Detached);

            // Adding a second wingman puts it into element A without disturbing AWACS in B.
            roster.Add(200u);
            Assert.Equal(0, roster.ElementOf(200u));
            Assert.Equal(1, roster.ElementOf(100u));
        }

        [Fact]
        public void OrbitRadiusHelpersClampPresetCycleAndFormat()
        {
            Assert.Equal(AwacsRules.DefaultOrbitRadius, AwacsRules.ClampOrbitRadius(float.NaN));
            Assert.Equal(AwacsRules.DefaultOrbitRadius, AwacsRules.ClampOrbitRadius(float.PositiveInfinity));
            Assert.Equal(AwacsRules.DefaultOrbitRadius, AwacsRules.ClampOrbitRadius(0f));
            Assert.Equal(AwacsRules.MinOrbitRadius, AwacsRules.ClampOrbitRadius(200f));
            Assert.Equal(AwacsRules.MaxOrbitRadius, AwacsRules.ClampOrbitRadius(90000f));
            Assert.Equal(8000f, AwacsRules.ClampOrbitRadius(8000f));

            Assert.Equal(0, AwacsRules.PresetIndex(2000f));
            Assert.Equal(1, AwacsRules.PresetIndex(5100f));
            Assert.Equal(-1, AwacsRules.PresetIndex(7500f));

            Assert.Equal(2000f, AwacsRules.StepOrbitPreset(2000f, -1));
            Assert.Equal(5000f, AwacsRules.StepOrbitPreset(2000f, 1));
            Assert.Equal(18000f, AwacsRules.StepOrbitPreset(18000f, 1));
            Assert.Equal(10000f, AwacsRules.StepOrbitPreset(7500f, 1));
            Assert.Equal(5000f, AwacsRules.StepOrbitPreset(7500f, -1));

            Assert.Equal(5000f, AwacsRules.CycleOrbitPreset(2000f));
            Assert.Equal(2000f, AwacsRules.CycleOrbitPreset(18000f));
            Assert.Equal(10000f, AwacsRules.CycleOrbitPreset(7500f));

            Assert.Equal(6000f, AwacsRules.NudgeOrbitRadius(5000f, 1));
            Assert.Equal(4000f, AwacsRules.NudgeOrbitRadius(5000f, -1));
            Assert.Equal(1500f, AwacsRules.NudgeOrbitRadius(2000f, -1));
            Assert.Equal(2000f, AwacsRules.NudgeOrbitRadius(1500f, 1));
            Assert.Equal(13000f, AwacsRules.NudgeOrbitRadius(12400f, 1));
            Assert.Equal(12000f, AwacsRules.NudgeOrbitRadius(12400f, -1));
            Assert.Equal(25000f, AwacsRules.NudgeOrbitRadius(25000f, 1));
            Assert.Equal(1500f, AwacsRules.NudgeOrbitRadius(1500f, -1));

            Assert.Equal("R 5.0 KM", AwacsRules.OrbitLabel(5000f));
            Assert.Equal("R 12.5 KM", AwacsRules.OrbitLabel(12500f));
            Assert.Equal("5 KM", AwacsRules.OrbitShortLabel(5000f));
            Assert.Equal("5.5 KM", AwacsRules.OrbitShortLabel(5500f));
        }

        [Fact]
        public void ClearNameResetsDetachedElementNameToLetter()
        {
            var roster = new ElementRoster();
            roster.Add(100u);
            ScopeTarget t = roster.ResolveAwacs(new[] { 100u });
            Assert.Equal(1, t.Element);
            Assert.Null(roster.Rename(1, "AWACS"));
            Assert.Equal("AWACS", roster.Name(1));
            roster.ClearName(1);
            Assert.Equal("B", roster.Name(1));
        }
    }
}
