using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using UnityEngine;

namespace WingCommand
{
    /// <summary>The unified WING top-level tab (3-tab redesign): one clean sub-tab bar hosting SUPPLY, LOADOUT, ROSTER,
    /// STUDIO, and INSPECT without duplicating WmcWing's internal sub-tabs.</summary>
    internal sealed class WmcWingHub : IWmcPage
    {
        public const int SubSupply = 0, SubLoadout = 1, SubRoster = 2, SubStudio = 3, SubInspect = 4;
        private static readonly string[] SubLabels = { "SUPPLY", "LOADOUT", "ROSTER", "STUDIO", "INSPECT" };

        private readonly Dictionary<string, AvButton> ids;
        private readonly WmcSupply supply;
        private readonly WmcLoadout loadout;
        private readonly WmcWing wingPage;
        private readonly GameObject[] subRoots = new GameObject[3]; // supply, loadout, wingPage (roster/studio/inspect)
        private AvButton[] subTabs;
        private RectTransform pageRoot;
        private int sub = -1;
        private bool syncing;
        private WmcContext last;

        public WmcWingHub(Dictionary<string, AvButton> controls)
        {
            ids = controls;
            supply = new WmcSupply(controls);
            loadout = new WmcLoadout(controls);
            wingPage = new WmcWing(controls, embedded: true);
            wingPage.OnSubChanged = OnWingInternalSubChanged;
        }

        public WmcSupply Supply => supply;
        public WmcLoadout Loadout => loadout;
        public WmcWing WingPage => wingPage;
        public WmcInspect InspectPage => wingPage.InspectPage;
        public WmcStudio Studio => wingPage.Studio;
        public int Sub => sub;
        public string SubName => sub >= 0 && sub < SubLabels.Length ? SubLabels[sub] : "";

        public string Hint => sub == SubSupply ? supply.Hint
            : sub == SubLoadout ? loadout.Hint
            : wingPage.Hint;

        public string Alert => sub == SubSupply ? supply.Alert
            : sub == SubLoadout ? loadout.Alert
            : wingPage.Alert;

        public void Build(RectTransform root, Rect shellBody)
        {
            pageRoot = root;
            Rect body = WmcUi.Page(root, shellBody, shellBody.height);
            subTabs = WmcKit.SubTabs(root, new Rect(body.x, body.y, body.width, BezelLayout.SubTabs), SubLabels, "wing.sub.", ids, ShowSub);
            subTabs[SubSupply].WithTooltip("Requisition wingmen: pilot, airframe, fit and launch base.");
            subTabs[SubLoadout].WithTooltip("Hardpoint presets and faction liveries per airframe.");
            subTabs[SubRoster].WithTooltip("This mission's pilots: the roster, dossier and SAR.");
            subTabs[SubStudio].WithTooltip("Saved pilots and the pilot studio: identity, look, radio and bio.");
            subTabs[SubInspect].WithTooltip("One aircraft in depth: fuel, stores, damage, task and log.");

            float off = BezelLayout.SubTabs + BezelLayout.SubGap;
            var under = new Rect(shellBody.x, shellBody.y - off, shellBody.width, shellBody.height - off);
            supply.Build(SubRoot(0, "WingHubSupply"), under);
            loadout.Build(SubRoot(1, "WingHubLoadout"), under);
            wingPage.Build(SubRoot(2, "WingHubSquadron"), under);
            ShowSub(SubSupply);
        }

        private RectTransform SubRoot(int k, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(pageRoot, false);
            AvKit.Stretch(rt);
            subRoots[k] = go;
            return rt;
        }

        public void ShowSub(int k)
        {
            if (k < 0 || k >= SubLabels.Length || subRoots[0] == null) return;
            if (sub == SubStudio && k != SubStudio) wingPage.Studio.Hide();
            sub = k;
            int group = k == SubSupply ? 0 : k == SubLoadout ? 1 : 2;
            for (int i = 0; i < subRoots.Length; i++)
                if (subRoots[i] != null) subRoots[i].SetActive(i == group);

            if (group == 2 && !syncing)
            {
                syncing = true;
                try
                {
                    int wSub = k == SubRoster ? WmcWing.SubRoster : k == SubStudio ? WmcWing.SubStudio : WmcWing.SubInspect;
                    wingPage.ShowSub(wSub);
                }
                finally { syncing = false; }
            }

            if (subTabs != null)
            {
                for (int i = 0; i < subTabs.Length; i++)
                {
                    bool active = i == k;
                    subTabs[i].SetLatched(active);
                    WmcVanillaTheme.ApplyButton(subTabs[i], WmcBtnTone.Tab, active);
                }
            }
            AvKit.Popup.CloseAny();
            if (last != null)
            {
                if (k == SubSupply) supply.Shown(last);
                else if (k == SubLoadout) loadout.Shown(last);
                Refresh(last);
            }
        }

        public void RefreshSubTabStyles()
        {
            if (subTabs == null) return;
            for (int i = 0; i < subTabs.Length; i++)
            {
                bool active = i == sub;
                WmcVanillaTheme.ApplyButton(subTabs[i], WmcBtnTone.Tab, active);
            }
        }

        private void OnWingInternalSubChanged(int wingSub)
        {
            if (syncing) return;
            int target = wingSub == WmcWing.SubRoster ? SubRoster : wingSub == WmcWing.SubStudio ? SubStudio : SubInspect;
            if (target == sub) return;
            syncing = true;
            try { ShowSub(target); }
            finally { syncing = false; }
        }

        public void ShowSubFor(string id)
        {
            if (id == null || id.StartsWith("wing.sub.", System.StringComparison.Ordinal)) return;
            if (id.StartsWith("sup.", System.StringComparison.Ordinal)) ShowSub(SubSupply);
            else if (id.StartsWith("lo.", System.StringComparison.Ordinal)) ShowSub(SubLoadout);
            else if (id.StartsWith("insp.", System.StringComparison.Ordinal)) ShowSub(SubInspect);
            else if (id.StartsWith("sq.", System.StringComparison.Ordinal)) ShowSub(SubStudio);
            else if (id.StartsWith("wing.", System.StringComparison.Ordinal)) ShowSub(SubRoster);
        }

        public bool ShowSubNamed(string name)
        {
            for (int i = 0; i < SubLabels.Length; i++)
                if (string.Equals(SubLabels[i], name, System.StringComparison.OrdinalIgnoreCase))
                {
                    ShowSub(i);
                    return true;
                }
            return false;
        }

        public void Shown(WmcContext c)
        {
            last = c;
            if (sub == SubSupply) supply.Shown(c);
            else if (sub == SubLoadout) loadout.Shown(c);
            else wingPage.Shown(c);
        }

        public void Refresh(WmcContext c)
        {
            last = c;
            if (sub == SubSupply) supply.Refresh(c);
            else if (sub == SubLoadout) loadout.Refresh(c);
            else wingPage.Refresh(c);
        }
    }
}
