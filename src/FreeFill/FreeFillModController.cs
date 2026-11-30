using System;
using System.Reflection;
using ColossalFramework;
using ColossalFramework.UI;
using FreeFill.Data;
using FreeFill.Tool;
using FreeFill.UI;
using UnityEngine;

namespace FreeFill
{
    /// <summary>
    /// Per-frame glue of the mod: keeps the native panel and the floating button alive, handles the F5 hotkey,
    /// opens the tool when a decal is picked or a placed fill is clicked, and watches the road network.
    /// </summary>
    public class FreeFillModController : MonoBehaviour
    {
        // Draggable in-game button that toggles the tool.
        private FreeFillFloatingButton floatingButton;

        // Number of failed attempts to build the panel (it is given up after a few).
        private int panelFailures;

        /// <summary>
        /// Per-frame work: floating button, native panel, F5 hotkey, network-change detection and decal auto-open.
        /// </summary>
        private void Update()
        {
            if (!ToolsModifierControl.isGame)
                return;

            EnsureFloatingButton();
            UpdateButtonVisibility();
            EnsurePanel();

            if (Input.GetKeyDown(KeyCode.F5) && !UuiIntegration.Registered)
                FreeFillTool.ToggleActive();

            FreeFillUI.PanelVisible = FreeFillTool.IsActive();
            if (FreeFillPanel.Instance != null)
                FreeFillPanel.Instance.Refresh();

            RegionManager.CheckNetworkChanged();
            WatchDecalSelection();
            WatchFillClicks();
        }

        /// <summary>
        /// Escape is handled after every other update of the frame, so FreeFill is closed first and the
        /// game does not see the same press as a request for the pause menu.
        /// </summary>
        private void LateUpdate()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && FreeFillTool.IsActive())
                FreeFillTool.HandleEscape();
        }

        /// <summary>Builds the native panel once the game UI is ready.</summary>
        private void EnsurePanel()
        {
            if (FreeFillPanel.Instance != null || panelFailures >= 3)
                return;
            if (Singleton<LoadingManager>.exists && !Singleton<LoadingManager>.instance.m_loadingComplete)
                return;
            if (UIView.GetAView() == null)
                return;

            try
            {
                FreeFillPanel.Create();

                // Created now, disabled: the first opening then only has to enable it.
                FreeFillTool.EnsureCreated();
            }
            catch (Exception e)
            {
                panelFailures++;
                FreeFillPanel.Destroy();
                Log.Warning("panel could not be built (attempt " + panelFailures + "): " + e);
            }
        }

        /// <summary>Removes the panel when the controller object is destroyed (level unload).</summary>
        private void OnDestroy()
        {
            FreeFillPanel.Destroy();
        }

        // State used to detect when the player picks a decal in the prop tool (auto-open of the
        // panel).
        private bool wasDecalPropTool;
        private string lastDecalSeen;
        private string pendingOpenDecal;
        private int pendingOpenFrames;
        private static FieldInfo propPrefabField;

        /// <summary>
        /// Returns the decal currently selected in the game's prop tool, or null when another tool
        /// is active.
        /// </summary>
        private static PropInfo GetPropToolDecal(ToolBase current)
        {
            if (current == null || !(current is PropTool))
                return null;
            if (propPrefabField == null)
            {
                propPrefabField = current.GetType().GetField("m_prefab",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (propPrefabField == null)
                    return null;
            }
            PropInfo prefab = propPrefabField.GetValue(current) as PropInfo;
            return RegionManager.IsValidDecal(prefab) ? prefab : null;
        }

        /// <summary>Opens the panel (and adopts the decal) when a decal is selected in the prop tool.</summary>
        private void WatchDecalSelection()
        {
            try
            {
                ToolController controller = ToolsModifierControl.toolController;
                ToolBase current = controller != null ? controller.CurrentTool : null;

                PropInfo decal = GetPropToolDecal(current);
                string name = decal != null ? decal.name : null;

                bool trigger = name != null && (!wasDecalPropTool || name != lastDecalSeen);
                wasDecalPropTool = name != null;
                lastDecalSeen = name;

                if (trigger && ModSettings.AutoOpenOnDecal.value && !FreeFillTool.IsActive())
                {
                    pendingOpenDecal = name;
                    pendingOpenFrames = 0;
                }

                if (pendingOpenDecal != null)
                    TryOpenWithDecal(pendingOpenDecal);
            }
            catch (Exception e)
            {
                pendingOpenDecal = null;
                Log.Warning("decal-select watch failed: " + e.Message);
            }
        }

        // Click-to-edit: a click (not a drag) on a placed fill while the default tool is active opens
        // the tool in Edit mode with that fill selected.
        private Vector3 clickDownPos;
        private bool clickDownValid;
        private FillRegion pendingEditRegion;
        private int pendingEditFrames;

        /// <summary>
        /// Detects a plain click on a placed fill while no tool is active and opens it for editing. The
        /// tool is switched on first and the fill is selected as soon as the tool is ready.
        /// </summary>
        private void WatchFillClicks()
        {
            try
            {
                if (pendingEditRegion != null)
                {
                    if (!FreeFillTool.IsActive())
                    {
                        if (pendingEditFrames == 0)
                            FreeFillTool.ToggleActive();
                        pendingEditFrames++;
                        if (pendingEditFrames > 60)
                            pendingEditRegion = null;
                    }
                    else
                    {
                        FreeFillTool opened = FreeFillTool.Instance;
                        if (opened != null)
                            opened.EditRegion(pendingEditRegion);
                        pendingEditRegion = null;
                    }
                    return;
                }

                if (!ModSettings.ClickToEdit.value || RegionManager.Regions.Count == 0 || FreeFillTool.IsActive())
                    return;
                ToolController controller = ToolsModifierControl.toolController;
                if (controller == null || !(controller.CurrentTool is DefaultTool))
                    return;

                if (Input.GetMouseButtonDown(0))
                {
                    clickDownPos = Input.mousePosition;
                    clickDownValid = !UIView.IsInsideUI();
                }
                else if (Input.GetMouseButtonUp(0) && clickDownValid)
                {
                    clickDownValid = false;
                    if (Vector3.Distance(clickDownPos, Input.mousePosition) > 6f || UIView.IsInsideUI())
                        return;
                    FillRegion hit = FreeFillTool.PickRegionAtMouse();
                    if (hit != null)
                    {
                        pendingEditRegion = hit;
                        pendingEditFrames = 0;
                    }
                }
            }
            catch (Exception e)
            {
                pendingEditRegion = null;
                Log.Warning("fill click watch failed: " + e.Message);
            }
        }

        /// <summary>
        /// Activates the tool with the given decal as the current style, retrying for a few frames
        /// until the tool is ready.
        /// </summary>
        private void TryOpenWithDecal(string decalName)
        {
            if (!FreeFillTool.IsActive())
            {
                FreeFillTool.Create();
                pendingOpenFrames++;
                if (!FreeFillTool.IsActive())
                {
                    if (pendingOpenFrames > 60)
                    {
                        Log.Warning("could not open FreeFill for the picked decal.");
                        pendingOpenDecal = null;
                    }
                    return;
                }
            }

            FreeFillTool tool = FreeFillTool.Instance;
            if (tool != null)
                tool.EnterDrawMode();

            DecalStyle s = FreeFillUI.CurrentStyle;
            s.DecalName = decalName;
            s.Color = null;
            pendingOpenDecal = null;
            Log.Message($"auto-opened on decal select: {decalName}.");
        }

        /// <summary>True while the game's photo mode hides the interface.</summary>
        private static bool IsPhotoMode()
        {
            return ToolsModifierControl.GetCurrentTool<CameraTool>() != null;
        }

        /// <summary>Shows the floating button only when the interface should be visible.</summary>
        private void UpdateButtonVisibility()
        {
            if (floatingButton == null)
                return;
            bool wantVisible = !IsPhotoMode() && !UuiIntegration.Registered;
            if (floatingButton.isVisible != wantVisible)
                floatingButton.isVisible = wantVisible;
        }

        /// <summary>Creates the floating button on first use.</summary>
        private void EnsureFloatingButton()
        {
            if (floatingButton != null)
                return;
            if (Singleton<LoadingManager>.exists && !Singleton<LoadingManager>.instance.m_loadingComplete)
                return;

            UIView view = UIView.GetAView();
            if (view == null)
                return;

            floatingButton = view.AddUIComponent(typeof(FreeFillFloatingButton)) as FreeFillFloatingButton;
            if (floatingButton != null)
                Log.Message("floating icon button created.");
        }

        /// <summary>Creates a test fill in front of the camera.</summary>
        public static void TestRegion()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return;
            var seg = new ColossalFramework.Math.Segment3(cam.transform.position, cam.transform.position + cam.transform.forward * 2000f);
            Vector3 pos;
            if (Singleton<TerrainManager>.instance.RayCast(seg, out pos))
                RegionManager.CreateTestRegion(pos);
            else
            {
                pos = cam.transform.position + cam.transform.forward * 300f;
                pos.y = 0f;
                RegionManager.CreateTestRegion(pos);
            }
        }

        /// <summary>Removes every fill (undoable).</summary>
        public static void ClearAll()
        {
            for (int i = RegionManager.Regions.Count - 1; i >= 0; i--)
                Tool.UndoStack.Do(new Tool.RemoveRegionCommand(RegionManager.Regions[i]));
            Tool.FreeFillUI.Selected = null;
        }
    }
}
