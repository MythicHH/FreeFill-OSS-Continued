using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using FreeFill.Data;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Pop-up to pick a border decoration: tabs for props, trees and networks, a search field and a list of thumbnails.</summary>
    internal sealed class DecorBrowser
    {
        private const float PopupWidth = 300f;
        private const float PopupHeight = 460f;
        private const int MaxRows = 60;

        private readonly FreeFillPanel owner;
        private readonly UIPanel popup;
        private readonly UITextField search;
        private readonly UIScrollablePanel list;
        private readonly UIButton[] tabs = new UIButton[3];
        private readonly DecorKind[] kinds = { DecorKind.Prop, DecorKind.Tree, DecorKind.Network };

        private DecorKind kind = DecorKind.Prop;
        private int targetIndex = -1;
        private DecorZone zone;
        private List<DecorAssets.Entry> entries;

        public DecorBrowser(FreeFillPanel owner)
        {
            this.owner = owner;
            popup = UiFactory.CreatePopup(L.Get("lbl_decor"), PopupWidth, PopupHeight, Hide);

            string[] labels = { L.Get("tab_props"), L.Get("tab_trees"), L.Get("tab_nets") };
            float tabWidth = (PopupWidth - 16f - 8f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                UIButton tab = popup.AddUIComponent<UIButton>();
                tab.atlas = UiAtlas.Game;
                tab.size = new Vector2(tabWidth, 28f);
                tab.relativePosition = new Vector3(8f + i * (tabWidth + 4f), 40f);
                tab.normalBgSprite = "ButtonMenu";
                tab.hoveredBgSprite = "ButtonMenuHovered";
                tab.pressedBgSprite = "ButtonMenuPressed";
                tab.text = labels[i];
                tab.textScale = 0.8f;
                tab.eventClick += (c, p) => SetKind(kinds[index]);
                tabs[i] = tab;
            }

            search = UiFactory.AddTextField(popup, 8f, 74f, PopupWidth - 16f, 30f);
            search.eventTextChanged += (c, t) =>
            {
                ModSettings.LastDecorSearch = t ?? string.Empty;
                Rebuild();
            };
            list = UiFactory.AddScrollList(popup, 8f, 112f, PopupWidth - 16f, PopupHeight - 120f);
        }

        public void Toggle(int index, DecorZone decorZone)
        {
            if (popup.isVisible && targetIndex == index)
            {
                Hide();
                return;
            }
            targetIndex = index;
            zone = decorZone;
            DecorEntry entry = index >= 0 && index < FreeFillUI.CurrentStyle.Decors.Count ? FreeFillUI.CurrentStyle.Decors[index] : null;
            if (entry != null && entry.HasAsset)
                kind = entry.Kind;
            else if (ModSettings.RememberSearch.value)
                kind = ModSettings.LastDecorTab == 1 ? DecorKind.Tree : ModSettings.LastDecorTab == 2 ? DecorKind.Network : DecorKind.Prop;
            if (zone == DecorZone.Fill && kind == DecorKind.Network)
                kind = DecorKind.Prop;
            tabs[2].isVisible = zone == DecorZone.Edge;
            search.text = ModSettings.RememberSearch.value ? ModSettings.LastDecorSearch : string.Empty;
            owner.PlacePopup(popup);
            popup.isVisible = true;
            popup.BringToFront();
            Load();
            Rebuild();
        }

        public void Hide()
        {
            if (popup != null && popup.isVisible)
                popup.isVisible = false;
        }

        public void Dispose()
        {
            if (popup != null)
                UnityEngine.Object.Destroy(popup.gameObject);
        }

        private void SetKind(DecorKind next)
        {
            kind = next;
            ModSettings.LastDecorTab = next == DecorKind.Tree ? 1 : next == DecorKind.Network ? 2 : 0;
            Load();
            Rebuild();
        }

        private void Load()
        {
            entries = DecorAssets.List(kind);
            for (int i = 0; i < 3; i++)
                tabs[i].normalBgSprite = kinds[i] == kind ? "ButtonMenuFocused" : "ButtonMenu";
        }

        private void Rebuild()
        {
            UiFactory.Clear(list);
            if (entries == null)
                Load();
            string filter = (search.text ?? string.Empty).Trim();
            DecorEntry target = targetIndex >= 0 && targetIndex < FreeFillUI.CurrentStyle.Decors.Count ? FreeFillUI.CurrentStyle.Decors[targetIndex] : null;
            string current = target != null && target.Kind == kind ? target.Name : null;
            float rowWidth = list.width - 2f;

            int shown = 0;
            bool more = false;
            for (int i = 0; i < entries.Count; i++)
            {
                DecorAssets.Entry entry = entries[i];
                string display = FreeFillPanel.DisplayName(entry.Name);
                if (filter.Length > 0 &&
                    display.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    entry.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (shown >= MaxRows)
                {
                    more = true;
                    break;
                }
                shown++;

                UIButton row = list.AddUIComponent<UIButton>();
                row.atlas = UiAtlas.Game;
                row.size = new Vector2(rowWidth, 36f);
                row.normalBgSprite = entry.Name == current ? "ButtonMenuFocused" : "ButtonMenu";
                row.hoveredBgSprite = "ButtonMenuHovered";
                row.pressedBgSprite = "ButtonMenuPressed";
                row.text = display;
                row.textScale = 0.75f;
                row.textHorizontalAlignment = UIHorizontalAlignment.Left;
                row.textPadding = new RectOffset(44, 4, 0, 0);
                new ThumbView(row, new Vector2(30f, 30f), new Vector2(3f, 3f)).Show(entry);

                string picked = entry.Name;
                DecorKind pickedKind = kind;
                row.eventClick += (c, p) =>
                {
                    owner.PickDecoration(targetIndex, pickedKind, picked);
                    Hide();
                };
            }

            if (shown == 0 || more)
            {
                UILabel note = list.AddUIComponent<UILabel>();
                note.text = shown == 0 ? L.Get("browse_none_decor") : L.Get("browse_more");
                note.textScale = 0.75f;
                note.isInteractive = false;
            }
            list.scrollPosition = Vector2.zero;
        }
    }
}
