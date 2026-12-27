using Xunit;

namespace WingCommand.PureTests
{
    public class WingCompassMathTests
    {
        [Theory]
        [InlineData(0f, 100f, 0f)]
        [InlineData(100f, 0f, 90f)]
        [InlineData(0f, -100f, 180f)]
        [InlineData(-100f, 0f, 270f)]
        [InlineData(10f, 10f, 45f)]
        [InlineData(-10f, 10f, 315f)]
        public void BearingDegMatchesUnityCompassAxes(float dx, float dz, float expected)
        {
            Assert.True(WingCompassMath.TryBearingDeg(dx, dz, out float deg));
            Assert.InRange(deg, expected - 0.01f, expected + 0.01f);
        }

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(1e-4f, 0f)]
        [InlineData(float.NaN, 10f)]
        [InlineData(10f, float.NaN)]
        public void ZeroHorizontalDeltaReturnsFalse(float dx, float dz)
        {
            Assert.False(WingCompassMath.TryBearingDeg(dx, dz, out float deg));
            Assert.Equal(0f, deg);
        }

        [Theory]
        [InlineData(5f, 355f, 10f)]
        [InlineData(355f, 5f, -10f)]
        [InlineData(270f, 90f, 180f)]
        [InlineData(181f, 0f, -179f)]
        public void WrapDeltaHandlesNorthSeam(float targetDeg, float headingDeg, float expected)
        {
            float delta = WingCompassMath.WrapDeltaDeg(targetDeg, headingDeg);
            Assert.InRange(delta, expected - 0.01f, expected + 0.01f);
        }

        [Fact]
        public void ProjectMapsInsideAndClampsLeftRight()
        {
            WingCompassMath.CompassProjection ahead = WingCompassMath.Project(90f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Inside, ahead.Edge);
            Assert.Equal(0f, ahead.NormalizedX, 3);

            WingCompassMath.CompassProjection midRight = WingCompassMath.Project(112.5f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Inside, midRight.Edge);
            Assert.Equal(0.5f, midRight.NormalizedX, 3);

            WingCompassMath.CompassProjection exactLeft = WingCompassMath.Project(45f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Inside, exactLeft.Edge);
            Assert.Equal(-1f, exactLeft.NormalizedX, 3);

            WingCompassMath.CompassProjection offLeft = WingCompassMath.Project(44f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Left, offLeft.Edge);
            Assert.Equal(-1f, offLeft.NormalizedX, 3);

            WingCompassMath.CompassProjection exactRight = WingCompassMath.Project(135f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Inside, exactRight.Edge);
            Assert.Equal(1f, exactRight.NormalizedX, 3);

            WingCompassMath.CompassProjection offRight = WingCompassMath.Project(210f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Right, offRight.Edge);
            Assert.Equal(1f, offRight.NormalizedX, 3);

            WingCompassMath.CompassProjection rearLeft = WingCompassMath.Project(280f, 90f);
            Assert.Equal(WingCompassMath.CompassEdge.Left, rearLeft.Edge);
            Assert.Equal(-1f, rearLeft.NormalizedX, 3);
        }

        [Fact]
        public void AssignStackTiersSeparatesOverlappingAndEdgeClampedMarkers()
        {
            var clampedTiers = new int[3];
            WingCompassMath.AssignStackTiers(new[] { 1f, 1f, 1f }, 3, clampedTiers);
            Assert.Equal(new[] { 0, 1, 2 }, clampedTiers);

            var spreadTiers = new int[3];
            WingCompassMath.AssignStackTiers(new[] { -0.8f, 0f, 0.8f }, 3, spreadTiers);
            Assert.Equal(new[] { 0, 0, 0 }, spreadTiers);

            var mixedTiers = new int[3];
            WingCompassMath.AssignStackTiers(new[] { 0.10f, 0.15f, -0.6f }, 3, mixedTiers);
            Assert.Equal(new[] { 0, 1, 0 }, mixedTiers);
        }

        [Theory]
        [InlineData(120f, false)]
        [InlineData(-120f, false)]
        [InlineData(121f, true)]
        [InlineData(-121f, true)]
        [InlineData(180f, true)]
        public void IsRearHemisphereUsesOneTwentyDegreeBoundary(float relDeg, bool expected) =>
            Assert.Equal(expected, WingCompassMath.IsRearHemisphere(relDeg));

        [Fact]
        public void ProximityAlphaDimsCloseWingmenUnlessAlert()
        {
            Assert.Equal(0.60f, WingCompassMath.ProximityAlpha(500f, false), 3);
            Assert.Equal(0.60f, WingCompassMath.ProximityAlpha(1000f, false), 3);
            Assert.Equal(0.80f, WingCompassMath.ProximityAlpha(1500f, false), 3);
            Assert.Equal(1.00f, WingCompassMath.ProximityAlpha(2000f, false), 3);
            Assert.Equal(1.00f, WingCompassMath.ProximityAlpha(4500f, false), 3);
            Assert.Equal(1.00f, WingCompassMath.ProximityAlpha(200f, true), 3);
        }

        [Fact]
        public void CompassBadgeDropsLetterPrefixOnSingleElementFlights()
        {
            Assert.Equal("2", WingCompassMath.CompassBadge("A2", 2, false));
            Assert.Equal("A2", WingCompassMath.CompassBadge("A2", 2, true));
            Assert.Equal("B4", WingCompassMath.CompassBadge("B4", 4, true));
            Assert.Equal("3", WingCompassMath.CompassBadge(null, 3, true));
        }
    }
}
