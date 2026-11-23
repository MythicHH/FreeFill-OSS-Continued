using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Builders for the standard game UI pieces the pop-ups need: pop-up panels, text fields, scrolling lists and text buttons.</summary>
    internal static class UiFactory
    {
        /// <summary>A movable pop-up panel with a title and a close button, hidden at first.</summary>
        public static UIPanel CreatePopup(string title, float width, float height, Action onClose)
        {
            UIPanel popup = UIView.GetAView().AddUIComponent(typeof(UIPanel)) as UIPanel;
            popup.atlas = UiAtlas.Game;
            popup.backgroundSprite = "SubcategoriesPanel";
            popup.size = new Vector2(width, height);
            popup.isVisible = false;

            UIDragHandle handle = popup.AddUIComponent<UIDragHandle>();
            handle.size = new Vector2(width, 36f);
            handle.relativePosition = Vector3.zero;
            handle.target = popup;

            UILabel label = popup.AddUIComponent<UILabel>();
            label.text = title;
            label.textScale = 0.9f;
            label.isInteractive = false;
            label.relativePosition = new Vector3(10f, 10f);

            IconButton close = new IconButton(popup, "close", L.Get("tt_close"), 28f, onClose);
            close.Button.relativePosition = new Vector3(width - 8f - 28f, 4f);
            return popup;
        }

        public static UITextField AddTextField(UIComponent parent, float x, float y, float width, float height)
        {
            UITextField field = parent.AddUIComponent<UITextField>();
            field.atlas = UiAtlas.Game;
            field.size = new Vector2(width, height);
            field.relativePosition = new Vector3(x, y);
            field.normalBgSprite = "TextFieldPanel";
            field.hoveredBgSprite = "TextFieldPanelHovered";
            field.focusedBgSprite = "TextFieldPanel";
            field.selectionSprite = "EmptySprite";
            field.selectionBackgroundColor = new Color32(0, 172, 234, 255);
            field.textColor = new Color32(0, 0, 0, 255);
            field.textScale = 0.8f;
            field.padding = new RectOffset(6, 6, 8, 0);
            field.builtinKeyNavigation = true;
            field.isInteractive = true;
            field.readOnly = false;
            field.selectOnFocus = true;
            return field;
        }

        /// <summary>A vertically scrolling list with a scroll bar on its right side.</summary>
        public static UIScrollablePanel AddScrollList(UIComponent parent, float x, float y, float width, float height)
        {
            const float barWidth = 12f;

            UIScrollablePanel list = parent.AddUIComponent<UIScrollablePanel>();
            list.relativePosition = new Vector3(x, y);
            list.size = new Vector2(width - barWidth - 2f, height);
            list.autoLayout = true;
            list.autoLayoutDirection = LayoutDirection.Vertical;
            list.autoLayoutPadding = new RectOffset(0, 0, 0, 2);
            list.clipChildren = true;
            list.scrollWheelDirection = UIOrientation.Vertical;
            list.builtinKeyNavigation = true;

            UIScrollbar bar = parent.AddUIComponent<UIScrollbar>();
            bar.orientation = UIOrientation.Vertical;
            bar.size = new Vector2(barWidth, height);
            bar.relativePosition = new Vector3(x + width - barWidth, y);
            bar.incrementAmount = 40f;

            UISlicedSprite track = bar.AddUIComponent<UISlicedSprite>();
            track.atlas = UiAtlas.Game;
            track.spriteName = "ScrollbarTrack";
            track.size = bar.size;
            track.relativePosition = Vector3.zero;
            bar.trackObject = track;

            UISlicedSprite thumb = track.AddUIComponent<UISlicedSprite>();
            thumb.atlas = UiAtlas.Game;
            thumb.spriteName = "ScrollbarThumb";
            bar.thumbObject = thumb;

            list.verticalScrollbar = bar;
            return list;
        }

        /// <summary>Removes and destroys every child of a list.</summary>
        public static void Clear(UIComponent list)
        {
            var children = new List<UIComponent>(list.components);
            for (int i = 0; i < children.Count; i++)
            {
                list.RemoveUIComponent(children[i]);
                UnityEngine.Object.Destroy(children[i].gameObject);
            }
        }
    }
}
