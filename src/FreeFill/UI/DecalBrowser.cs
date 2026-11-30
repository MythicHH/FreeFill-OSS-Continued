using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using FreeFill.Data;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Pop-up with a search field and a scrolling list of decal thumbnails; clicking one picks it.</summary>
    internal sealed class DecalBrowser
    {
        private const float PopupWidth = 300f;
        private const float PopupHeight = 430f;
        private const int MaxRows = 60;

        private readonly FreeFillPanel owner;
        private readonly UIPanel popup;
        private readonly UITextField search;
        private readonly UIScrollablePanel list;

        private List<PropInfo> sorted;
        private int sortedGeneration = -1;

        public DecalBrowser(FreeFillPanel owner)
        {
            this.owner = owner;
            popup = UiFactory.CreatePopup(L.Get("sec_decal"), PopupWidth, PopupHeight, Hide);
            search = UiFactory.AddTextField(popup, 8f, 40f, PopupWidth - 16f, 30f);
            search.eventTextChanged += (c, t) =>
            {
                ModSettings.LastDecalSearch = t ?? string.Empty;
                Rebuild();
            };
            list = UiFactory.AddScrollList(popup, 8f, 78f, PopupWidth - 16f, PopupHeight - 86f);
        }

        public void Toggle()
        {
            if (popup.isVisible)
            {
                Hide();
                return;
            }
            search.text = ModSettings.RememberSearch.value ? ModSettings.LastDecalSearch : string.Empty;
            owner.PlacePopup(popup);
            popup.isVisible = true;
            popup.BringToFront();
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

        // Decal assets sorted by name; re-sorted when the asset list changed.
        private List<PropInfo> Sorted()
        {
            if (sorted == null || sortedGeneration != RegionManager.AssetCacheGeneration)
            {
                sorted = new List<PropInfo>(RegionManager.GetDecalAssets());
                sorted.Sort((x, y) => string.Compare(x.name, y.name, StringComparison.Ordinal));
                sortedGeneration = RegionManager.AssetCacheGeneration;
            }
            return sorted;
        }

        // Rebuilds the visible rows for the current search text (at most MaxRows thumbnails are created).
        private void Rebuild()
        {
            UiFactory.Clear(list);
            string filter = (search.text ?? string.Empty).Trim();
            string current = FreeFillUI.CurrentStyle.DecalName;
            float rowWidth = list.width - 2f;

            int shown = 0;
            bool more = false;

            // First row: no decal at all (only decorations).
            string noneText = L.Get("no_decal");
            if (filter.Length == 0 || noneText.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                UIButton none = list.AddUIComponent<UIButton>();
                none.atlas = UiAtlas.Game;
                none.size = new Vector2(rowWidth, 36f);
                none.normalBgSprite = current != null && current.Length == 0 ? "ButtonMenuFocused" : "ButtonMenu";
                none.hoveredBgSprite = "ButtonMenuHovered";
                none.pressedBgSprite = "ButtonMenuPressed";
                none.text = noneText;
                none.textScale = 0.75f;
                none.textHorizontalAlignment = UIHorizontalAlignment.Left;
                none.textPadding = new RectOffset(12, 4, 0, 0);
                none.eventClick += (c, p) =>
                {
                    owner.PickDecal(string.Empty);
                    Hide();
                };
            }

            List<PropInfo> assets = Sorted();
            for (int i = 0; i < assets.Count; i++)
            {
                PropInfo info = assets[i];
                string name = info.name;
                string display = FreeFillPanel.DisplayName(name);
                if (filter.Length > 0 &&
                    display.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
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
                row.normalBgSprite = name == current ? "ButtonMenuFocused" : "ButtonMenu";
                row.hoveredBgSprite = "ButtonMenuHovered";
                row.pressedBgSprite = "ButtonMenuPressed";
                row.text = display;
                row.textScale = 0.75f;
                row.textHorizontalAlignment = UIHorizontalAlignment.Left;
                row.textPadding = new RectOffset(44, 4, 0, 0);
                new ThumbView(row, new Vector2(30f, 30f), new Vector2(3f, 3f)).Show(info);

                string picked = name;
                row.eventClick += (c, p) =>
                {
                    owner.PickDecal(picked);
                    Hide();
                };
            }

            if (shown == 0 || more)
            {
                UILabel note = list.AddUIComponent<UILabel>();
                note.text = shown == 0 ? L.Get("browse_none") : L.Get("browse_more");
                note.textScale = 0.75f;
                note.isInteractive = false;
            }
            list.scrollPosition = Vector2.zero;
        }
    }
}
