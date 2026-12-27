using Xunit;

namespace WingCommand.PureTests
{
    public class SquadronIdentityTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        [InlineData("   ", "")]
        [InlineData("  Moon  ", "MOON")]
        [InlineData("Moon   Squadron", "MOON SQUADRON")]
        [InlineData("Moon\t\nWing", "MOON WING")]
        [InlineData("Very Long Squadron Name", "VERY LONG SQUA")]
        public void SanitizeCleansUppercasesAndBoundsLength(string raw, string expected) =>
            Assert.Equal(expected, SquadronIdentity.Sanitize(raw));

        [Theory]
        [InlineData("", "")]
        [InlineData("Moon", "MOON")]
        [InlineData("Moon Squadron", "MOON")]
        [InlineData("Moon Sqdn", "MOON")]
        [InlineData("Moon Sqn", "MOON")]
        [InlineData("Red Wing", "RED")]
        [InlineData("Alpha Flight", "ALPHA")]
        [InlineData("Viper Flt", "VIPER")]
        [InlineData("Squadron", "SQUADRON")]
        public void FlightCallsignStripsKnownSuffixes(string raw, string expected) =>
            Assert.Equal(expected, SquadronIdentity.FlightCallsign(raw));

        [Theory]
        [InlineData("", '\0')]
        [InlineData("   ", '\0')]
        [InlineData("---", '\0')]
        [InlineData("Moon", 'M')]
        [InlineData("Moon Squadron", 'M')]
        [InlineData("  viper  ", 'V')]
        [InlineData("444th", '4')]
        [InlineData("-Ghost", 'G')]
        public void BadgePrefixTakesFirstLetterOrDigit(string raw, char expected) =>
            Assert.Equal(expected, SquadronIdentity.BadgePrefix(raw));

        [Fact]
        public void BadgeUsesSquadronPrefixOrFallsBackToElementLetter()
        {
            Assert.Equal("M2", SquadronIdentity.Badge("Moon", 0, 2));
            Assert.Equal("M3", SquadronIdentity.Badge("Moon", 0, 3));
            Assert.Equal("M4", SquadronIdentity.Badge("Moon Squadron", 1, 4));

            Assert.Equal("A2", SquadronIdentity.Badge("", 0, 2));
            Assert.Equal("B4", SquadronIdentity.Badge("", 1, 4));
            Assert.Equal("C3", SquadronIdentity.Badge(null, 2, 3));

            Assert.Null(SquadronIdentity.Badge("Moon", -1, 2));
            Assert.Null(SquadronIdentity.Badge("Moon", ElementRoster.MaxElements, 2));
            Assert.Null(SquadronIdentity.Badge("Moon", 0, -1));
        }

        [Fact]
        public void MemberDesignationFormatsNumberedCallsigns()
        {
            Assert.Equal("MOON 2", SquadronIdentity.MemberDesignation("Moon", 2));
            Assert.Equal("MOON 3", SquadronIdentity.MemberDesignation("Moon Squadron", 3));
            Assert.Null(SquadronIdentity.MemberDesignation("", 2));
            Assert.Null(SquadronIdentity.MemberDesignation("Moon", 0));
        }

        [Fact]
        public void SquadronTitleKeepsExplicitSuffixOrAppendsSquadron()
        {
            Assert.Equal("MOON SQUADRON", SquadronIdentity.SquadronTitle("Moon"));
            Assert.Equal("MOON SQUADRON", SquadronIdentity.SquadronTitle("Moon Squadron"));
            Assert.Equal("ALPHA WING", SquadronIdentity.SquadronTitle("Alpha Wing"));
            Assert.Null(SquadronIdentity.SquadronTitle("  "));
        }

        [Theory]
        [InlineData("", "WNG")]
        [InlineData("Moon", "MOON")]
        [InlineData("Moon Squadron", "MOON")]
        [InlineData("Iron Eagle", "IRON")]
        [InlineData("Thunderbolts", "THUNDE")]
        public void HudTagStaysCompact(string raw, string expected) =>
            Assert.Equal(expected, SquadronIdentity.HudTag(raw));

        [Fact]
        public void RadioSpeakerCombinesDesignationAndCallsign()
        {
            Assert.Equal("MOON 2 (VIPER)", SquadronIdentity.RadioSpeaker("Moon", 2, "VIPER"));
            Assert.Equal("MOON 2", SquadronIdentity.RadioSpeaker("Moon", 2, null));
            Assert.Equal("VIPER", SquadronIdentity.RadioSpeaker("", 2, "VIPER"));
            Assert.Equal("#2", SquadronIdentity.RadioSpeaker("", 2, null));
        }

        [Fact]
        public void FormattersUseSquadronNameWhenSetAndKeepDefaultsWhenBlank()
        {
            Assert.Equal("MOON 3/3 · 3 AIRBORNE", WmcHeader.Title(3, 3, 3, 0, false, false, out string s1, "Moon"));
            Assert.Equal("live", s1);
            Assert.Equal("MOON SQUADRON", WmcHeader.Title(0, 3, 0, 0, false, false, out string s2, "Moon"));
            Assert.Equal("inert", s2);
            Assert.Equal("WING 3/3 · 3 AIRBORNE", WmcHeader.Title(3, 3, 3, 0, false, false, out _, ""));

            Assert.Equal("MOON 2 · VIPER", WingTargetLabel.Format("A2", "VIPER", "Jane Doe", "Moon", 2));
            Assert.Equal("MOON 2", WingTargetLabel.Format("A2", null, null, "Moon", 2));
            Assert.Equal("A2 VIPER", WingTargetLabel.Format("A2", "VIPER", "Jane Doe", "", 2));

            Assert.Equal("MOON [F4-R STD]", WingHudText.HudHeader("finger-four-right", "Finger Four (strong right)", "Standard", 2, "Moon"));
            Assert.Equal("WNG [F4-R STD]", WingHudText.HudHeader("finger-four-right", "Finger Four (strong right)", "Standard", 2, ""));

            Assert.Equal("MOON SQUADRON", CommandWheelModel.FormatCenterTitle(-1, "Moon"));
            Assert.Equal("FORM UP", CommandWheelModel.FormatCenterTitle(0, "Moon"));
            Assert.Equal("WING COMMAND", CommandWheelModel.FormatCenterTitle(-1, ""));
        }
    }
}
