using ColossalFramework.UI;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>
    /// Small draggable button in the game's UI that toggles the tool. Its position is saved as a
    /// fraction of the screen.
    /// </summary>
    public class FreeFillFloatingButton : UIPanel
    {
        // The single instance.
        public static FreeFillFloatingButton Instance { get; private set; }

        // Button size in GUI units.
        private const float W = 44f;
        private const float H = 44f;

        // Press position and whether the press became a drag (a drag moves the button, a click
        // toggles the tool).
        private Vector2 downGui;
        private bool dragged;

        /// <summary>Creates the button, restores its position and sets its icon.</summary>
        public override void Awake()
        {
            base.Awake();
            Instance = this;

            size = new Vector2(W, H);
            isInteractive = true;

            Texture2D iconTex = ModIcon.LoadEmbedded("icon80.png") ?? ModIcon.LoadEmbedded("icon40.png");
            if (iconTex != null)
            {
                var icon = AddUIComponent<UITextureSprite>();
                icon.relativePosition = new Vector3(2f, 2f);
                icon.size = new Vector2(W - 4f, H - 4f);
                icon.texture = iconTex;
                icon.isInteractive = false;
            }

            LoadPosition();
        }

        /// <summary>Clears the instance.</summary>
        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this)
                Instance = null;
        }

        /// <summary>Converts a screen position to GUI coordinates (honours the UI scale).</summary>
        private Vector2 ScreenToGui(Vector2 screenPos)
        {
            UIView view = GetUIView();
            if (view == null || view.inputScale <= 0f)
                return screenPos;
            return view.ScreenPointToGUI(screenPos / view.inputScale);
        }

        /// <summary>Starts a press.</summary>
        protected override void OnMouseDown(UIMouseEventParameter p)
        {
            base.OnMouseDown(p);
            downGui = ScreenToGui(p.position);
            dragged = false;
            p.Use();
        }

        /// <summary>Drags the button after the pointer moved far enough.</summary>
        protected override void OnMouseMove(UIMouseEventParameter p)
        {
            base.OnMouseMove(p);
            if (!p.buttons.IsFlagSet(UIMouseButton.Left))
                return;

            Vector2 gui = ScreenToGui(p.position);
            Vector2 delta = gui - downGui;

            if (!dragged && delta.sqrMagnitude > 36f)
                dragged = true;

            if (dragged)
            {
                absolutePosition += new Vector3(delta.x, delta.y, 0f);
                downGui = gui;
                p.Use();
            }
        }

        /// <summary>Ends the press: toggles the tool for a click, saves the position after a drag.</summary>
        protected override void OnMouseUp(UIMouseEventParameter p)
        {
            base.OnMouseUp(p);
            if (dragged)
                SavePosition();
            else
                FreeFillTool.ToggleActive();
            dragged = false;
        }

        /// <summary>Size of the GUI area.</summary>
        private static Vector2 GuiSize()
        {
            UIView view = UIView.GetAView();
            if (view == null)
                return new Vector2(Screen.width, Screen.height);
            Vector2 screen = view.GetScreenResolution();
            float s = view.inputScale > 0f ? view.inputScale : 1f;
            return new Vector2(screen.x / s, screen.y / s);
        }

        /// <summary>Restores the saved position (clamped to the screen).</summary>
        private void LoadPosition()
        {
            Vector2 norm = new Vector2(
                ModSettings.ButtonNormX.value,
                ModSettings.ButtonNormY.value);

            if (norm.x <= 0f || norm.x > 1f || norm.y <= 0f || norm.y > 1f)
                norm = new Vector2(0.92f, 0.55f);

            Vector2 gui = GuiSize();
            absolutePosition = new Vector3(
                norm.x * (gui.x - W),
                norm.y * (gui.y - H));
        }

        /// <summary>Saves the position as a fraction of the screen.</summary>
        private void SavePosition()
        {
            Vector2 gui = GuiSize();
            float nx = Mathf.Clamp01(absolutePosition.x / Mathf.Max(gui.x - W, 1f));
            float ny = Mathf.Clamp01(absolutePosition.y / Mathf.Max(gui.y - H, 1f));
            ModSettings.ButtonNormX.value = nx;
            ModSettings.ButtonNormY.value = ny;
        }
    }
}
