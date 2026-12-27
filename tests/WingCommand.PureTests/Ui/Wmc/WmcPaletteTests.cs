using NOAvionics;
using Xunit;

namespace WingCommand.PureTests
{
    public class WmcPaletteTests
    {
        private static WmcRgb ToWmc(Rgba c) => new WmcRgb(c.R, c.G, c.B, c.A);

        [Fact]
        public void VanillaPaletteMeetsWcagContrastOnEverySurface()
        {
            WmcPalette p = WmcPalette.VanillaDefault;
            WmcRgb ground = p.Ground.Over(new WmcRgb(0f, 0f, 0f, 1f));
            WmcRgb surface = p.Surface.Over(ground);
            WmcRgb raised = p.SurfaceRaised.Over(ground);
            WmcRgb selected = p.SurfaceSelected.Over(ground);

            Assert.True(WmcRgb.Contrast(p.TextPrimary, ground) >= 7.0f);
            Assert.True(WmcRgb.Contrast(p.TextPrimary, selected) >= 4.5f);
            Assert.True(WmcRgb.Contrast(p.TextAccent, surface) >= 4.5f);
            Assert.True(WmcRgb.Contrast(p.TextDim, surface) >= 4.5f);
            Assert.True(WmcRgb.Contrast(p.TextDim, selected) >= 4.5f);
            Assert.True(WmcRgb.Contrast(p.TextMuted, surface) >= 4.5f);
            Assert.True(WmcRgb.Contrast(p.TextMuted, raised) >= 4.5f);
        }

        [Fact]
        public void CyanAvTokensRemapToGreenTintedVanillaPalette()
        {
            WmcPalette p = WmcPalette.VanillaDefault;

            WmcRgb remappedGround = WmcPalette.RemapAvColor(ToWmc(AvTokens.Ground), p);
            Assert.True(remappedGround.G >= remappedGround.B, "ground should not stay blue-tinted");

            WmcRgb remappedFrame = WmcPalette.RemapAvColor(ToWmc(AvTokens.Frame), p);
            Assert.True(remappedFrame.G > remappedFrame.B, "frame should follow green accent");

            WmcRgb remappedInfo = WmcPalette.RemapAvColor(ToWmc(AvTokens.RailInfo), p);
            Assert.True(remappedInfo.G > remappedInfo.B, "section title should follow green accent");

            WmcRgb remappedDim = WmcPalette.RemapAvColor(ToWmc(AvTokens.TextDim), p);
            Assert.True(remappedDim.G >= remappedDim.B, "dim text should shift away from cyan");
        }

        [Fact]
        public void SemanticWarningAlertAndElementColorsPassThroughUntouched()
        {
            WmcPalette p = WmcPalette.VanillaDefault;
            var warning = new WmcRgb(1f, 0.55f, 0.20f, 1f);
            var alert = new WmcRgb(1f, 0.18f, 0.12f, 1f);
            var violet = new WmcRgb(0.72f, 0.58f, 1f, 1f);

            Assert.Equal(warning.R, WmcPalette.RemapAvColor(warning, p).R, 3);
            Assert.Equal(warning.G, WmcPalette.RemapAvColor(warning, p).G, 3);
            Assert.Equal(alert.R, WmcPalette.RemapAvColor(alert, p).R, 3);
            Assert.Equal(violet.B, WmcPalette.RemapAvColor(violet, p).B, 3);
        }
    }
}
