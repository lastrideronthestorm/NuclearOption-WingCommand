using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using UnityEngine;

namespace WingCommand
{
    /// <summary>COMMAND (3-tab redesign): slim integrated scope pills, compact Fuel/Ammo wingman cards (single [›] inspect
    /// button per row), clear target banner, 6 core command buttons, 3 utility buttons + MORE ▾ popover, and a 1-row quick
    /// FORM / SPACE cycler.</summary>
    internal sealed partial class WmcTactical : IWmcPage
    {
        private readonly Dictionary<string, AvButton> ids;
        private readonly WmcScopeRow scope;
        private RectTransform page;
        private Rect body;
        private float x, width, listTop;
        private int reservedFor = -1;
        private bool placed;
        private WmcContext last;

        public WmcTactical(Dictionary<string, AvButton> controls)
        {
            ids = controls;
            scope = new WmcScopeRow(controls, "tac.scope.");
        }

        public string Hint => last != null && last.Count == 0 && !last.Client
            ? "No wingmen yet: requisition them on WING › SUPPLY, or press the command wheel."
            : "Click card to select (Shift multi-select). R-click map for quick orders, or arm a command.";

        public string Alert => alertText;

        public void Build(RectTransform pageRoot, Rect shellBody)
        {
            page = pageRoot;
            body = WmcUi.Page(page, shellBody, shellBody.height);
            x = body.x;
            width = body.width;
            scope.Build(page, x, body.y, width, "SCOPE");
            listTop = body.y - BezelLayout.ScopeRow - 6f;
            BuildList();
            BuildCue();
            BuildDeck();
            PlaceBlocks();
        }

        private static RectTransform Container(RectTransform parent, string name, Rect r)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            AvKit.Place(rt, r);
            return rt;
        }

        private void PlaceBlocks()
        {
            int max = Reserve;
            if (placed && max == reservedFor) return;
            placed = true;
            reservedFor = max;
            float y = listTop - BezelLayout.CompactListReserve(max) - 6f;
            AvKit.Place(cueRoot, new Rect(x, y, width, BezelLayout.Cue));
            y -= BezelLayout.Cue + 6f;
            AvKit.Place(deckRoot, new Rect(x, y, width, BezelLayout.CmdDeckH));
        }

        private int Reserve => Mathf.Max(WingService.MaxMembers, last != null ? last.Count : 0);

        private static bool InScope(WmcContext c, in SnapshotMember m) => c.InScope(m);

        private void PickElement(int e) => scope.PickElement(e);

        /// <summary>Public entry for the floating map HUD cue's [HERE] button.</summary>
        public void ExecuteHere() => Here();

        public void Shown(WmcContext c)
        {
        }

        public void Refresh(WmcContext c)
        {
            last = c;
            PlaceBlocks();
            scope.Refresh(c);
            RefreshList(c);
            RefreshAlerts(c);
            RefreshDeck(c);
        }
    }
}
