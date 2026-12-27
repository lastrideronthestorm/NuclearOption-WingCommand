using Xunit;

namespace WingCommand.PureTests
{
    public class WingTargetLabelTests
    {
        [Theory]
        [InlineData("A2", "SPARROW", "Jane Doe", "A2 SPARROW")]
        [InlineData("A2", "  SPARROW  ", "Jane Doe", "A2 SPARROW")]
        [InlineData("A2", "", "Jane Doe", "A2 Jane Doe")]
        [InlineData("A2", null, "  ", "A2")]
        [InlineData("", "SPARROW", "Jane Doe", "SPARROW")]
        [InlineData(null, null, null, null)]
        public void FormatsBadgeAndPilotName(string badge, string callsign, string name, string expected)
        {
            Assert.Equal(expected, WingTargetLabel.Format(badge, callsign, name));
        }

        [Fact]
        public void ReplaceHeaderPreservesDistanceSuffix()
        {
            string updated = WingTargetLabel.ReplaceHeader("X-02S\n\n\n6.2 km", "X-02S\n\n\n", "A2 SPARROW\nX-02S\n\n\n");
            Assert.Equal("A2 SPARROW\nX-02S\n\n\n6.2 km", updated);
        }

        [Fact]
        public void ReplaceHeaderHandlesMissingPrefix()
        {
            string updated = WingTargetLabel.ReplaceHeader("other", "X-02S\n\n\n", "A2 SPARROW\nX-02S\n\n\n");
            Assert.Equal("A2 SPARROW\nX-02S\n\n\n", updated);
        }

        [Fact]
        public void PrependLineIsIdempotentAndHandlesEmptyInputs()
        {
            Assert.Equal("A2 SPARROW\nX-02S\n\n\n6.2 km", WingTargetLabel.PrependLine("A2 SPARROW", "X-02S\n\n\n6.2 km"));
            Assert.Equal("A2 SPARROW\nX-02S\n\n\n6.2 km", WingTargetLabel.PrependLine("A2 SPARROW", "A2 SPARROW\nX-02S\n\n\n6.2 km"));
            Assert.Equal("X-02S", WingTargetLabel.PrependLine(null, "X-02S"));
            Assert.Equal("A2 SPARROW\n", WingTargetLabel.PrependLine("A2 SPARROW", null));
        }
    }
}
