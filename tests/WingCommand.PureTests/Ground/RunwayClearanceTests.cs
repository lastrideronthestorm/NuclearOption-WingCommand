using System.Collections.Generic;
using WingCommand;
using Xunit;

namespace WingCommand.PureTests.Ground
{
    public sealed class RunwayClearanceTests
    {
        private sealed class FakeRunway
        {
            public bool Clear = true;
            public readonly List<FakeRunway> Crossing = new List<FakeRunway>();
        }

        [Fact]
        public void SingleRunway_ClearAndBlocked()
        {
            var r = new FakeRunway { Clear = true };
            Assert.True(RunwayClearance.IsClear(r, (object)null, (x, _) => x.Clear, x => x.Crossing));

            r.Clear = false;
            Assert.False(RunwayClearance.IsClear(r, (object)null, (x, _) => x.Clear, x => x.Crossing));
        }

        [Fact]
        public void MutuallyCrossingRunways_DoesNotRecurseInfinitely()
        {
            var a = new FakeRunway { Clear = true };
            var b = new FakeRunway { Clear = true };
            a.Crossing.Add(b);
            b.Crossing.Add(a);

            var checkedRunways = new List<FakeRunway>();
            bool result = RunwayClearance.IsClear(a, checkedRunways, (x, log) =>
            {
                log.Add(x);
                return x.Clear;
            }, x => x.Crossing);

            Assert.True(result);
            Assert.Equal(2, checkedRunways.Count);
            Assert.Same(a, checkedRunways[0]);
            Assert.Same(b, checkedRunways[1]);

            b.Clear = false;
            Assert.False(RunwayClearance.IsClear(a, (object)null, (x, _) => x.Clear, x => x.Crossing));
        }

        [Fact]
        public void ThreeRunwayCycleAndSelfLoop_TerminatesAndChecksAll()
        {
            var a = new FakeRunway { Clear = true };
            var b = new FakeRunway { Clear = true };
            var c = new FakeRunway { Clear = true };
            a.Crossing.Add(a);
            a.Crossing.Add(null);
            a.Crossing.Add(b);
            b.Crossing.Add(c);
            c.Crossing.Add(a);

            var checkedRunways = new List<FakeRunway>();
            bool allClear = RunwayClearance.IsClear(a, checkedRunways, (x, log) =>
            {
                log.Add(x);
                return x.Clear;
            }, x => x.Crossing);

            Assert.True(allClear);
            Assert.Equal(3, checkedRunways.Count);
            Assert.Contains(a, checkedRunways);
            Assert.Contains(b, checkedRunways);
            Assert.Contains(c, checkedRunways);

            c.Clear = false;
            Assert.False(RunwayClearance.IsClear(a, (object)null, (x, _) => x.Clear, x => x.Crossing));
        }

        [Fact]
        public void ReusableVisitedList_IsClearedAfterSuccessAndFailure()
        {
            var a = new FakeRunway { Clear = true };
            var b = new FakeRunway { Clear = true };
            a.Crossing.Add(b);
            b.Crossing.Add(a);

            var visited = new List<FakeRunway>(4);

            Assert.True(RunwayClearance.IsClear(a, (object)null, (x, _) => x.Clear, x => x.Crossing, visited));
            Assert.Empty(visited);

            b.Clear = false;
            Assert.False(RunwayClearance.IsClear(a, (object)null, (x, _) => x.Clear, x => x.Crossing, visited));
            Assert.Empty(visited);
        }
    }
}
