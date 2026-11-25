using ColossalFramework;
using ColossalFramework.UI;
using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Tool
{
    /// <summary>
    /// State shared between the panel and the tool: the current style, the selected fill and the
    /// pointer and keyboard state of the UI.
    /// </summary>
    public static class FreeFillUI
    {
        // Style that new fills get; while a fill is selected it mirrors that fill's style.
        public static readonly DecalStyle CurrentStyle = new DecalStyle();

        // The style of the root menu (nothing selected): what the panel shows when no fill is selected
        // and what new fills get. Changes made while a fill is selected only change that fill.
        public static readonly DecalStyle DefaultStyle = new DecalStyle();

        // Rectangles predict their orientation from nearby objects while smart detection is on.
        public static bool RectAlign
        {
            get { return CurrentStyle.SmartDetection; }
        }

        // Selected fill (Edit mode).
        private static FillRegion selected;

        public static FillRegion Selected
        {
            get { return selected; }
            set
            {
                FillRegion old = selected;
                if (old == null && value != null)
                {
                    // Leaving the root menu: remember its style (it may have been changed without a fill).
                    DefaultStyle.CopyFrom(CurrentStyle);
                }
                selected = value;
                if (value != null && value.Style != null)
                    CurrentStyle.CopyFrom(value.Style);
                else if (old != null && value == null)
                    CurrentStyle.CopyFrom(DefaultStyle);
            }
        }

        // True while the panel is shown.
        public static bool PanelVisible;

        /// <summary>True while a text field of the panel has keyboard focus (the game's own focus tracking).</summary>
        public static bool KeyboardFocus
        {
            get { return UIView.HasInputFocus(); }
        }

        /// <summary>Copies the selected fill's style into the panel's style (after undo or redo).</summary>
        public static void SyncStyleFromSelected()
        {
            if (selected != null && selected.Style != null)
                CurrentStyle.CopyFrom(selected.Style);
        }

        /// <summary>Clears the selection when its fill no longer exists (deleted, or its creation was undone).</summary>
        public static void ValidateSelection()
        {
            if (selected != null && !RegionManager.Regions.Contains(selected))
                Selected = null;
        }

        /// <summary>
        /// Copies the current style into the selected fill (undoable, consecutive changes merge
        /// into one step).
        /// </summary>
        public static void ApplyToSelected()
        {
            if (Selected != null)
            {
                UndoStack.MergeStyleChange(Selected, CurrentStyle.Clone());
                Selected.Style = CurrentStyle.Clone();
                Selected.Dirty = true;
            }
            else
            {
                // Root menu: the change is remembered for new fills.
                DefaultStyle.CopyFrom(CurrentStyle);
            }
        }

        /// <summary>True when the pointer is over the panel (or any other game UI), so map clicks belong to the UI.</summary>
        public static bool PointerOverUI()
        {
            return PanelVisible && UIView.IsInsideUI();
        }

        /// <summary>Deactivates the tool.</summary>
        public static void CloseTool()
        {
            PanelVisible = false;
            Selected = null;

            var controller = ToolsModifierControl.toolController;
            if (controller == null)
                return;

            var tool = controller.gameObject.GetComponent<FreeFillTool>();
            if (tool != null)
            {
                foreach (ToolBase t in controller.Tools)
                {
                    if (t is DefaultTool)
                    {
                        controller.CurrentTool = t;
                        break;
                    }
                }
                tool.enabled = false;
            }
        }
    }
}
