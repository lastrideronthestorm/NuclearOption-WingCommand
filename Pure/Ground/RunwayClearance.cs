using System;
using System.Collections.Generic;

namespace WingCommand
{
    /// <summary>Cycle-safe traversal over intersecting runways. Nuclear Option 0.35's
    /// <c>Airbase.Runway.ClearForTakeoff</c> recurses across symmetric <c>crossingRunways</c>
    /// lists with no visited set, overflowing the stack on airbases with crossing runways.</summary>
    internal static class RunwayClearance
    {
        public static bool IsClear<TRunway, TState>(
            TRunway start,
            TState state,
            Func<TRunway, TState, bool> isClear,
            Func<TRunway, IReadOnlyList<TRunway>> crossingOf,
            List<TRunway> visited = null)
            where TRunway : class
        {
            if (start == null || isClear == null) return false;
            List<TRunway> seen = visited ?? new List<TRunway>(8);
            seen.Clear();
            seen.Add(start);
            try
            {
                for (int i = 0; i < seen.Count; i++)
                {
                    TRunway current = seen[i];
                    if (!isClear(current, state)) return false;
                    IReadOnlyList<TRunway> crossing = crossingOf?.Invoke(current);
                    if (crossing == null) continue;
                    for (int j = 0; j < crossing.Count; j++)
                    {
                        TRunway next = crossing[j];
                        if (next != null && !ContainsRef(seen, next)) seen.Add(next);
                    }
                }
                return true;
            }
            finally
            {
                seen.Clear();
            }
        }

        private static bool ContainsRef<T>(List<T> list, T item) where T : class
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], item)) return true;
            return false;
        }
    }
}
