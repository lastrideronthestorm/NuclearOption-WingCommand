using Xunit;

namespace WingCommand.PureTests
{
    public class WmcTabsTests
    {
        [Fact]
        public void ThreeTabsCommandPlanWing()
        {
            Assert.Equal(new[] { "COMMAND", "PLAN", "WING" }, WmcTabs.Labels);
            Assert.Equal(0, WmcTabs.Command);
            Assert.Equal(1, WmcTabs.Plan);
            Assert.Equal(2, WmcTabs.Wing);
            // Compatibility aliases still point to the owning top-level tab.
            Assert.Equal(0, WmcTabs.Tactical);
            Assert.Equal(1, WmcTabs.Behaviour);
            Assert.Equal(2, WmcTabs.Supply);
            Assert.Equal(2, WmcTabs.Loadout);
            Assert.Equal(2, WmcTabs.Squadron);
        }

        [Fact]
        public void EveryLabelFitsItsTabAtElevenPixelsBold()
        {
            foreach (string label in WmcTabs.Labels)
                Assert.True(label.Length * 6.5f <= 480f / WmcTabs.Labels.Length - 12f, label);
        }

        [Theory]
        [InlineData("COMMAND", 0)]
        [InlineData("TACTICAL", 0)]
        [InlineData("plan", 1)]
        [InlineData("behaviour", 1)]
        [InlineData("FORM", 1)]
        [InlineData("OPTIONS", 1)]
        [InlineData("ROUTE", 1)]
        [InlineData("TIMELINE", 1)]
        [InlineData("LOG", 1)]
        [InlineData("WING", 2)]
        [InlineData("SUPPLY", 2)]
        [InlineData("LOADOUT", 2)]
        [InlineData("SQUADRON", 2)]
        [InlineData("ROSTER", 2)]
        [InlineData("STUDIO", 2)]
        [InlineData("INSPECT", 2)]
        [InlineData("3", -1)]
        [InlineData("nope", -1)]
        [InlineData("", -1)]
        public void AScenarioNamesATabByItsLabelNeverItsNumber(string name, int tab) => Assert.Equal(tab, WmcTabs.Index(name));

        [Theory]
        [InlineData("tac.orders.attack", 0)]
        [InlineData("tac.form.next", 0)]
        [InlineData("form.shape0", 1)]
        [InlineData("opt.targets.air", 1)]
        [InlineData("opt.wheel.bind", 1)]
        [InlineData("plan.route.send", 1)]
        [InlineData("plan.ap.nav", 1)]
        [InlineData("insp.center", 2)]
        [InlineData("sup.requisition", 2)]
        [InlineData("lo.new", 2)]
        [InlineData("wing.recruit", 2)]
        [InlineData("sq.save", 2)]
        [InlineData("hdr.fit", -1)]
        [InlineData(null, -1)]
        public void AControlIdShowsItsOwnTab(string id, int tab) => Assert.Equal(tab, WmcTabs.Of(id));

        [Fact]
        public void TheGroupRuleSitsBeforeWing() => Assert.Equal(320f, WmcTabs.GroupRuleX(480f, 3), 1);
    }
}
