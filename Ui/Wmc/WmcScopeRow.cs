using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;

namespace WingCommand
{
    /// <summary>Who the page's orders go to: a slim integrated pill row (ALL, A, B, C, D) styled in the live vanilla palette,
    /// reading and writing the shared selection so scope never differs between tabs.</summary>
    internal sealed class WmcScopeRow
    {
        private const float ChipGap = 3f, AllWidth = 42f, KeyW = 46f, TextW = 112f;

        private readonly Dictionary<string, AvButton> ids;
        private readonly string prefix;
        private TMP_Text scopeText;
        private AvButton allChip;
        private readonly AvButton[] elementChips = new AvButton[ElementRoster.MaxElements];
        private readonly bool[] chipInUse = new bool[ElementRoster.MaxElements];
        private readonly string[] chipNames = new string[ElementRoster.MaxElements];
        private readonly List<uint> members = new List<uint>();
        private int scopeKey = int.MinValue;
        private string scopeLabelShown;
        private float x, y, width, chipsEnd;
        private WmcContext last;

        public WmcScopeRow(Dictionary<string, AvButton> controls, string idPrefix)
        {
            ids = controls;
            prefix = idPrefix;
        }

        /// <summary>The row at the top edge <paramref name="top"/>.</summary>
        public void Build(RectTransform page, float left, float top, float w, string key)
        {
            x = left;
            y = top;
            width = w;
            float h = BezelLayout.ScopeRow - 4f;
            AvStyled.Box(page, new Rect(x, y, width, BezelLayout.ScopeRow), "row");
            AvStyled.Label(page, new Rect(x + 8f, y - 2f, KeyW, h), key, "metric-key");

            float allX = x + 8f + KeyW + 4f;
            allChip = AvStyled.Button(page, new Rect(allX, y - 2f, AllWidth, h), "ALL", "btn", PickAll, AvButtonStyle.Toggle);
            allChip.WithTooltip("Orders go to the whole wing.");
            WmcVanillaTheme.ApplyButton(allChip, WmcBtnTone.Pill, latched: true);
            ids[prefix + "all"] = allChip;

            for (int e = 0; e < elementChips.Length; e++)
            {
                int k = e;
                elementChips[e] = AvStyled.Button(page, new Rect(allX + AllWidth + ChipGap, y - 2f, 40f, h), ElementRoster.Letter(e),
                    "btn", () => PickElement(k), AvButtonStyle.Toggle);
                elementChips[e].gameObject.SetActive(false);
                WmcVanillaTheme.ApplyButton(elementChips[e], WmcBtnTone.Pill, latched: false);
                ids[prefix + "el" + e] = elementChips[e];
            }

            chipsEnd = x + width - TextW - 10f;
            scopeText = WmcKit.Text(page, new Rect(x + width - TextW - 6f, y - 2f, TextW, h), "row-sub",
                TextAlignmentOptions.MidlineRight);
        }

        private void PickAll()
        {
            if (last == null) return;
            last.Selection.Clear();
            last.Rescope();
        }

        /// <summary>Orders go to element <paramref name="e"/> (its chip, or its head in the flight list).</summary>
        public void PickElement(int e)
        {
            if (last == null) return;
            members.Clear();
            for (int i = 0; i < last.Count; i++)
                if (last.Rows[i].Element == e) members.Add(last.Rows[i].Id);
            if (members.Count > 0) last.Selection.SelectElement(e, members);
            last.Rescope();
        }

        public void Refresh(WmcContext c)
        {
            last = c;
            int inScope = Count(c);
            int key = (int)c.Scope.Kind * 100000 + c.ScopeElement * 10000 + inScope * 100 + c.Selection.Count;
            if (key != scopeKey || !ReferenceEquals(scopeLabelShown, c.ScopeLabel))
            {
                scopeKey = key;
                scopeLabelShown = c.ScopeLabel;
                WmcKit.Set(scopeText, WmcWords.ScopeText(c.ScopeLabel, inScope));
            }
            bool isAll = c.Scope.Kind == ScopeKind.Wing;
            allChip.SetLatched(isAll);
            WmcVanillaTheme.ApplyButton(allChip, WmcBtnTone.Pill, isAll);

            bool changed = false;
            int used = 0;
            for (int e = 0; e < elementChips.Length; e++)
            {
                bool present = false;
                for (int i = 0; i < c.Count && !present; i++) present = c.Rows[i].Element == e;
                string name = present && c.Wing != null && !c.Client ? c.Wing.Roster.Name(e) : ElementRoster.Letter(e);
                if (present != chipInUse[e] || !string.Equals(name, chipNames[e], System.StringComparison.Ordinal)) changed = true;
                chipInUse[e] = present;
                chipNames[e] = name;
                if (present) used++;
            }
            if (changed) PlaceChips(used);
            for (int e = 0; e < elementChips.Length; e++)
                if (chipInUse[e])
                {
                    bool active = c.Scope.Kind == ScopeKind.Element && c.Scope.Element == e;
                    elementChips[e].SetLatched(active);
                    WmcVanillaTheme.ApplyButton(elementChips[e], WmcBtnTone.Pill, active);
                }
        }

        private void PlaceChips(int used)
        {
            float h = BezelLayout.ScopeRow - 4f;
            float start = x + 8f + KeyW + 4f + AllWidth + ChipGap;
            float maxW = 58f;
            float avail = Mathf.Max(0f, chipsEnd - start);
            float w = used > 0 ? Mathf.Min(maxW, (avail - ChipGap * (used - 1)) / used) : 0f;
            int k = 0;
            for (int e = 0; e < elementChips.Length; e++)
            {
                AvButton chip = elementChips[e];
                chip.gameObject.SetActive(chipInUse[e]);
                if (!chipInUse[e]) continue;
                AvKit.Place((RectTransform)chip.transform, new Rect(start + k * (w + ChipGap), y - 2f, w, h));
                string letter = ElementRoster.Letter(e), name = chipNames[e];
                bool named = !string.IsNullOrEmpty(name) && name != letter;
                string full = named ? letter + " · " + name : letter;
                chip.SetText(full.Length * 6.5f <= w - 12f ? full : letter);
                chip.WithTooltip("Orders go to element " + full + ".");
                k++;
            }
        }

        /// <summary>Aircraft the scope holds now.</summary>
        public static int Count(WmcContext c)
        {
            switch (c.Scope.Kind)
            {
                case ScopeKind.Members: return c.Scope.Members?.Length ?? 0;
                case ScopeKind.Element:
                    int n = 0;
                    for (int i = 0; i < c.Count; i++)
                        if (c.Rows[i].Element == c.Scope.Element) n++;
                    return n;
                default: return c.Count;
            }
        }
    }
}
