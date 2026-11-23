using System;
using ColossalFramework.UI;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>
    /// A square button in the look of the game's own option bars (OptionBase sprites) that shows one of the
    /// mod's icons. It can be toggled on (highlighted), greyed out and carries a tooltip.
    /// </summary>
    internal sealed class IconButton
    {
        private readonly UIButton button;
        private readonly UITextureSprite icon;
        private string iconName;
        private bool active;
        private bool enabled = true;

        public UIButton Button
        {
            get { return button; }
        }

        public IconButton(UIComponent parent, string iconName, string tooltip, float size, Action onClick)
        {
            this.iconName = iconName;

            button = parent.AddUIComponent<UIButton>();
            button.atlas = UiAtlas.Game;
            button.size = new Vector2(size, size);
            button.tooltip = tooltip;
            button.playAudioEvents = true;
            button.normalBgSprite = "OptionBase";
            button.hoveredBgSprite = "OptionBaseHovered";
            button.pressedBgSprite = "OptionBasePressed";
            button.disabledBgSprite = "OptionBaseDisabled";

            icon = button.AddUIComponent<UITextureSprite>();
            icon.isInteractive = false;
            icon.size = new Vector2(size, size);
            icon.relativePosition = Vector3.zero;

            button.eventClick += (c, p) =>
            {
                if (enabled && onClick != null)
                    onClick();
            };

            Apply();
        }

        /// <summary>Shows another icon (used by the expand/collapse arrow).</summary>
        public void SetIcon(string name)
        {
            if (iconName == name)
                return;
            iconName = name;
            Apply();
        }

        /// <summary>Highlights the button (toggled on).</summary>
        public void SetActive(bool value)
        {
            if (active == value)
                return;
            active = value;
            Apply();
        }

        /// <summary>Greys the button out and makes it ignore clicks.</summary>
        public void SetEnabled(bool value)
        {
            if (enabled == value)
                return;
            enabled = value;
            Apply();
        }

        private void Apply()
        {
            button.isEnabled = enabled;
            button.normalBgSprite = active && enabled ? "OptionBaseFocused" : "OptionBase";
            IconState state = !enabled ? IconState.Disabled : (active ? IconState.Active : IconState.Normal);
            Texture2D tex = UiAtlas.Icon(iconName, state);
            if (tex != null)
                icon.texture = tex;
        }
    }
}
