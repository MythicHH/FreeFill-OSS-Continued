using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using ColossalFramework.UI;
using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Tool
{
    /// <summary>
    /// The drawing tool: polygon and rectangle drawing, editing of existing fills, snapping and the
    /// overlay.
    /// </summary>
    public class FreeFillTool : ToolBase
    {
        /// <summary>Draw (click for a polygon, drag for a rectangle) or Edit (select and reshape a fill).</summary>
        public enum ToolMode
        {
            Draw,
            Edit,
        }

        public ToolMode CurrentMode
        {
            get { return mode; }
            set
            {
                if (value == mode)
                    return;

                mode = value;
                if (mode != ToolMode.Edit)
                    lastDrawMode = mode;
                ClearPending();
                SnapHelper.Last = default(SnapResult);
                if (mode != ToolMode.Edit)
                    selected = null;
            }
        }

        // Current mode. It is changed through CurrentMode.
        private ToolMode mode = ToolMode.Draw;

        // Drawing mode to return to when Edit mode is left with the hotkey.
        private ToolMode lastDrawMode = ToolMode.Draw;

        // Points of the polygon being drawn, the curve handle of the edge that ends at each point
        // and what each point snapped to.
        private readonly List<Vector3> pending = new List<Vector3>();
        private readonly List<Vector3?> pendingHandles = new List<Vector3?>();
        private readonly List<SnapKind> pendingKinds = new List<SnapKind>();

        // Direction of the target each point snapped to (null when it had none); later points can
        // continue that angle.
        private readonly List<Vector2?> pendingDirs = new List<Vector2?>();

        // A press that started on the panel belongs to the panel until it is released.
        private bool pressedOnPanel;

        // Dragging right after placing a point bends the edge just drawn; the drag only counts after
        // a few pixels.
        private bool bendingDraft;
        private Vector2 bendDownScreen;
        private const float BendDragPixels = 8f;

        // Drawing starts with a press while nothing is placed: a click places the first point, a drag
        // draws a rectangle.
        private bool drawPressing;
        private Vector2 pressScreen;
        private SnapResult pressSnap;
        private const float RectDragPixels = 10f;

        // End points of the edge being bent while drawing (so a bend that moved them can be undone by moving away).
        private Vector3 bendOrigA;
        private Vector3 bendOrigB;

        // Rectangle drag state: first corner, orientation axis and current corners.
        private bool rectDragging;
        private Vector3 rectStart;
        private Vector2 rectU = new Vector2(1f, 0f);
        private Vector3[] rectQuad;

        // What each rectangle corner snapped to (for the overlay).
        private readonly SnapKind[] rectSnapKind = new SnapKind[4];

        // Edge bending in Edit mode.
        private bool bendingEdge;
        private int bendEdge = -1;
        private List<Vector3?> handlesBeforeDrag;

        // Whole-side resize in Edit mode: the side stays parallel and moves along its normal.
        private bool sideDragging;
        private int sideEdge = -1;
        private Vector3 sideStartHit;
        private Vector2 sideNormal;
        private Vector3 sideOrigA;
        private Vector3 sideOrigB;
        private Vector3? sideOrigHandle;

        // Drags of the two axis lines in the centre (red = texture X, blue = texture Z): they resize
        // the fill along the axis, or stretch the texture while Shift is held.
        private bool axisDragging;
        private int axisIndex;
        private float axisSign = 1f;
        private float axisAnchor;
        private bool axisStretch;
        private Vector3 axisCentre;
        private Vector2 axisDir;
        private float axisStartProj;
        private Vector2 axisStartTiling;

        // Shift on a side handle stretches the texture instead of moving the side.
        private bool sideStretch;
        private Vector3 sideCentre;
        private float sideStartDist;
        private int sideStretchAxis;
        private Vector2 sideStartTiling;

        // Texture rotation with the handle in the centre of the fill.
        private bool rotating;
        private float rotStartMouseAngle;
        private float rotStartStyleAngle;

        // Rectangle orientation prediction: true when the axis came from the first corner; last used
        // axis; guide points near the far corner.
        private bool rectUFromStart;
        private static Vector2 lastRectU = new Vector2(1f, 0f);
        private readonly List<Vector3> guideBuf = new List<Vector3>();

        // Rectangles with a diagonal longer than this (metres) are free: no prediction changes and
        // no corner snapping or guides.
        private const float LargeRectangle = 100f;

        private FillRegion selected
        {
            get { return FreeFillUI.Selected; }
            set { FreeFillUI.Selected = value; }
        }

        // Vertex drag state (Edit mode) and the vertices before the drag, for undo.
        private int dragVertex = -1;
        private bool draggingVertex;
        private List<Vector3> verticesBeforeDrag;

        // Terrain point under the mouse.
        private Vector3 mouseHit;
        private bool hasMouseHit;

        // Position of the cursor marker.
        private Vector3 cursorPos;
        private bool cursorValid;

        // Outline of the shape being drawn, rendered as a preview fill.
        public static List<Vector3> PreviewPoints { get; private set; }

        // The single tool instance.
        public static FreeFillTool Instance { get; private set; }

        /// <summary>True while this tool is the game's current tool.</summary>
        public static bool IsActive()
        {
            ToolController controller = ToolsModifierControl.toolController;
            if (controller == null)
                return false;
            // Looked up once: this is asked several times every frame.
            if (toolComponent == null)
                toolComponent = controller.gameObject.GetComponent<FreeFillTool>();
            return toolComponent != null && toolComponent.enabled && controller.CurrentTool == toolComponent;
        }

        // The tool component of the tool controller.
        private static FreeFillTool toolComponent;

        /// <summary>Activates the tool or returns to the default tool.</summary>
        public static void ToggleActive()
        {
            if (IsActive())
                FreeFillUI.CloseTool();
            else
                Create();
        }

        /// <summary>Creates the tool object.</summary>
        public static FreeFillTool Create()
        {
            ToolController controller = ToolsModifierControl.toolController;
            if (controller == null)
            {
                Log.Warning("Create: toolController is null.");
                return null;
            }

            FreeFillTool tool = EnsureCreated();
            if (tool == null)
                return null;

            if (!tool.enabled)
                tool.enabled = true;

            if (controller.CurrentTool != tool)
                controller.CurrentTool = tool;

            Log.Message($"Create: activated (enabled={tool.enabled}, isCurrent={controller.CurrentTool == tool}).");
            return tool;
        }

        /// <summary>Returns the tool, creating it when needed.</summary>
        public static FreeFillTool EnsureCreated()
        {
            ToolController controller = ToolsModifierControl.toolController;
            if (controller == null)
                return null;

            FreeFillTool tool = controller.gameObject.GetComponent<FreeFillTool>();
            if (tool == null)
            {
                ToolBase current = controller.CurrentTool;
                tool = controller.gameObject.AddComponent<FreeFillTool>();
                tool.enabled = false;
                if (current != null && controller.CurrentTool != current)
                    controller.CurrentTool = current;
            }
            toolComponent = tool;
            return tool;
        }

        /// <summary>Picking a decal in Edit mode with nothing selected goes back to creating fills.</summary>
        public void LeaveEditIfNothingSelected()
        {
            if (mode == ToolMode.Edit && selected == null)
                CurrentMode = lastDrawMode;
        }

        /// <summary>Leaves Edit mode and returns to the last drawing mode.</summary>
        public void EnterDrawMode()
        {
            if (mode == ToolMode.Edit)
                CurrentMode = lastDrawMode;
            selected = null;
        }

        /// <summary>Initialises the base tool.</summary>
        protected override void Awake()
        {
            base.Awake();
            PreviewPoints = new List<Vector3>();
        }

        /// <summary>Starts a session: loads the snap settings and clears the draft.</summary>
        protected override void OnEnable()
        {
            base.OnEnable();
            Instance = this;
            SnapHelper.SyncFromSettings();
        }

        /// <summary>Ends the session and clears the draft and the preview.</summary>
        protected override void OnDisable()
        {
            base.OnDisable();
            if (Instance == this)
                Instance = null;
            ClearPending();
            draggingVertex = false;
            SnapHelper.Last = default(SnapResult);
        }

        /// <summary>Handles mouse and keyboard events: clicks, drags, hotkeys, undo and redo.</summary>
        protected override void OnToolGUI(Event e)
        {
            // Escape always works first, whether or not the panel or a text field has focus.
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (escapeFrame != Time.frameCount)
                    HandleEscape();
                e.Use();
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0)
                pressedOnPanel = FreeFillUI.PointerOverUI();
            if (pressedOnPanel && e.button == 0 && (e.type == EventType.MouseUp || e.type == EventType.MouseDrag))
            {
                if (e.type == EventType.MouseUp)
                    pressedOnPanel = false;
                return;
            }

            if (FreeFillUI.PointerOverUI())
                return;

            // While a text field of the panel has focus, typing must not trigger tool hotkeys.
            if (FreeFillUI.KeyboardFocus && (e.type == EventType.KeyDown || e.type == EventType.KeyUp))
                return;

            HandleUndoRedoKeys(e);

            ToolController controller = ToolsModifierControl.toolController;
            if (controller != null && controller.IsInsideUI)
                return;

            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.E)
                {
                    CurrentMode = mode == ToolMode.Edit ? lastDrawMode : ToolMode.Edit;
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    ClosePolygon();
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Delete)
                {
                    if (selected != null)
                    {
                        DeleteSelected();
                        e.Use();
                        return;
                    }
                }
                if (e.keyCode == KeyCode.Backspace)
                {
                    if (pending.Count > 0)
                    {
                        PendingRemoveLast();
                        UpdatePreview();
                        e.Use();
                        return;
                    }

                    // Backspace works like Delete when there is no shape being drawn.
                    if (selected != null)
                    {
                        DeleteSelected();
                        e.Use();
                        return;
                    }
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                HandleLeftDown();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                HandleLeftUp();
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 0)
            {
                HandleLeftDrag();
                e.Use();
            }
            else if (e.type == EventType.MouseDown && e.button == 1)
            {
                if (mode == ToolMode.Edit && selected != null && selected.Points.Count > 3)
                {
                    int v = FindVertexUnderMouse();
                    if (v >= 0)
                    {
                        DeleteVertex(v);
                        e.Use();
                        return;
                    }
                }
                if (mode == ToolMode.Edit && selected != null)
                {
                    int ce = FindBendDotUnderMouse(true);
                    if (ce >= 0)
                    {
                        StraightenEdge(ce);
                        e.Use();
                        return;
                    }
                }
                if (mode == ToolMode.Draw && pending.Count > 0 && !rectDragging && !drawPressing)
                {
                    // Right click takes back the last placed point instead of dropping the whole shape.
                    PendingRemoveLast();
                    bendingDraft = false;
                    if (pending.Count == 0)
                        ClearPending();
                    else
                        UpdatePreview();
                    e.Use();
                    return;
                }
                Cancel();
                e.Use();
            }
        }

        // Frame in which Escape was last handled (the controller and the tool GUI both listen).
        private static int escapeFrame = -1;

        /// <summary>
        /// Escape: cancels a shape that is being drawn, otherwise closes FreeFill. The game's pause menu
        /// only comes with the next press.
        /// </summary>
        public static void HandleEscape()
        {
            escapeFrame = Time.frameCount;
            FreeFillTool tool = Instance;
            if (tool != null && (tool.pending.Count > 0 || tool.rectDragging || tool.drawPressing))
            {
                tool.ClearPending();
                return;
            }
            FreeFillUI.CloseTool();
        }

        /// <summary>Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z.</summary>
        private static void HandleUndoRedoKeys(Event e)
        {
            if (e.type == EventType.KeyDown && e.control)
            {
                if (e.keyCode == KeyCode.Z)
                {
                    UndoStack.Undo();
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Y)
                {
                    UndoStack.Redo();
                    e.Use();
                }
            }
        }

        private readonly List<Vector3> angleRefBuf = new List<Vector3>();

        // Cache of the cursor snap (see OnToolUpdate).
        private int lastSnapState = -1;
        private Vector3 lastSnapPos;
        private float lastSnapTime;
        private SnapResult lastSnapResult;

        // Outline hash of the last routed preview.
        private int lastRouteHash;

        /// <summary>Snap of the cursor while drawing: angles are measured from the last placed point.</summary>
        private SnapResult SnapForDraw()
        {
            angleRefBuf.Clear();
            Vector2? soft = null;
            int n = pending.Count;
            if (n > 0)
            {
                angleRefBuf.Add(pending[n - 1]);
                if (n >= 2)
                    soft = new Vector2(pending[n - 1].x - pending[n - 2].x, pending[n - 1].z - pending[n - 2].z);
            }
            SnapHelper.ExtraRays.Clear();
            for (int i = 0; i < n; i++)
            {
                if (pendingDirs[i].HasValue)
                    SnapHelper.ExtraRays.Add(new Vector4(pending[i].x, pending[i].z, pendingDirs[i].Value.x, pendingDirs[i].Value.y));
            }
            SnapResult result = SnapHelper.Snap(mouseHit, n > 0 ? pending : null, null, -1, angleRefBuf, soft);
            SnapHelper.ExtraRays.Clear();
            return result;
        }

        /// <summary>Snap used for a click: the snap the cursor already shows, or the raw position.</summary>
        private SnapResult SnapForClick()
        {
            if (SnapHelper.Last.Snapped)
                return SnapHelper.Last;
            return SnapForDraw();
        }

        /// <summary>
        /// Left press in the current mode. Drawing: with nothing placed yet the press waits to see whether
        /// it becomes a click (first point) or a drag (rectangle); later presses place points at once.
        /// </summary>
        private void HandleLeftDown()
        {
            if (!hasMouseHit)
                return;

            if (mode == ToolMode.Edit)
            {
                HandleEditDown();
                return;
            }

            if (pending.Count == 0)
            {
                drawPressing = true;
                rectDragging = false;
                pressScreen = Input.mousePosition;
                pressSnap = SnapForClick();
                return;
            }

            AddPolygonPoint(SnapForClick());
            bendingDraft = pending.Count >= 2;
            bendDownScreen = Input.mousePosition;
            if (bendingDraft)
            {
                bendOrigA = pending[pending.Count - 2];
                bendOrigB = pending[pending.Count - 1];
            }
            UpdatePreview();
        }

        /// <summary>Places a polygon point (closes the polygon when the first point is hit).</summary>
        private void AddPolygonPoint(SnapResult sr)
        {
            if (sr.Kind == SnapKind.Close && pending.Count >= 3)
            {
                ClosePolygon();
                return;
            }

            // A click right on the first point closes the polygon even when something else snapped
            // there at the same time.
            if (pending.Count >= 3)
            {
                float cx = sr.Position.x - pending[0].x;
                float cz = sr.Position.z - pending[0].z;
                float closeR = Mathf.Max(0.3f, SnapHelper.WorldPerPixel(pending[0]) * 10f);
                if (cx * cx + cz * cz < closeR * closeR)
                {
                    ClosePolygon();
                    return;
                }
            }
            if (!OwnedAreas.IsAllowed(sr.Position))
                return;
            if (pending.Count > 0)
            {
                Vector3 last = pending[pending.Count - 1];
                float dx = last.x - sr.Position.x;
                float dz = last.z - sr.Position.z;
                if (dx * dx + dz * dz < 0.0025f)
                    return;
            }
            if (sr.Kind == SnapKind.Road && sr.HasEdge && pending.Count > 0)
            {
                Vector3 lp = pending[pending.Count - 1];
                Vector2 onLine = SnapHelper.ProjectToLine(lp, sr.EdgeA, sr.EdgeB);
                float offx = onLine.x - lp.x;
                float offz = onLine.y - lp.z;
                float off = Mathf.Sqrt(offx * offx + offz * offz);
                if (off > 0.01f && off < 0.75f)
                {
                    pending[pending.Count - 1] = new Vector3(onLine.x, lp.y, onLine.y);
                }
            }
            PendingAdd(sr.Position, sr.Kind, sr.HasDir ? (Vector2?)sr.Dir : null);
        }

        /// <summary>Starts a rectangle at the press position; its orientation comes from the surroundings.</summary>
        private void BeginRectangle()
        {
            rectDragging = true;
            rectStart = pressSnap.Position;
            rectU = lastRectU;
            rectUFromStart = false;
            if (FreeFillUI.RectAlign)
            {
                Vector2 predicted;
                if (pressSnap.HasDir)
                {
                    rectU = SameSideAs(pressSnap.Dir, lastRectU);
                    rectUFromStart = true;
                }
                else if (PredictRectAxis(rectStart, true, out predicted))
                {
                    rectU = predicted;
                    rectUFromStart = true;
                }
            }
            rectQuad = null;
        }

        /// <summary>
        /// Left press in Edit mode, by priority: vertex, side handle, bend dot, rotate circle, edge
        /// (inserts a vertex), fill (selects it).
        /// </summary>
        private void HandleEditDown()
        {
            if (selected != null)
            {
                int vertex = FindVertexUnderMouse();
                if (vertex >= 0)
                {
                    dragVertex = vertex;
                    draggingVertex = true;
                    verticesBeforeDrag = new List<Vector3>(selected.Points);
                    handlesBeforeDrag = selected.SnapshotHandles();
                    return;
                }

                int side = FindSideHandleUnderMouse();
                if (side >= 0)
                {
                    BeginSideDrag(side);
                    return;
                }

                int dot = FindBendDotUnderMouse(false);
                if (dot >= 0)
                {
                    BeginBend(dot);
                    return;
                }

                int centreHit = HitCenter();
                if (centreHit == 1)
                {
                    BeginRotate();
                    return;
                }
                if (centreHit >= 2)
                {
                    BeginAxisDrag((centreHit - 2) / 2, (centreHit % 2 == 0) ? 1f : -1f);
                    return;
                }

                Vector3 insertPos;
                int edge = FindEdgeUnderMouse(out insertPos);
                if (edge >= 0)
                {
                    if (ShiftHeld())
                    {
                        BeginBend(edge);
                        return;
                    }
                    verticesBeforeDrag = new List<Vector3>(selected.Points);
                    handlesBeforeDrag = selected.SnapshotHandles();
                    dragVertex = selected.InsertVertex(edge, insertPos);
                    draggingVertex = true;
                    return;
                }
            }

            selected = FindRegionUnderMouse();
        }

        /// <summary>Mouse drag in the current mode.</summary>
        private void HandleLeftDrag()
        {
            if (!hasMouseHit)
                return;

            if (mode == ToolMode.Draw && drawPressing && !rectDragging)
            {
                if (Vector2.Distance(Input.mousePosition, pressScreen) > RectDragPixels)
                    BeginRectangle();
            }

            if (mode == ToolMode.Draw && rectDragging)
            {
                // The rectangle itself follows the mouse in OnToolUpdate.
            }
            else if (mode == ToolMode.Draw && bendingDraft && pending.Count >= 2)
            {
                if (Vector2.Distance(Input.mousePosition, bendDownScreen) > BendDragPixels)
                {
                    int last = pending.Count - 1;
                    Vector3 na;
                    Vector3 nb;
                    Vector3 mid = BendMid(bendOrigA, bendOrigB, null, out na, out nb);
                    pending[last - 1] = na;
                    pending[last] = nb;
                    pendingHandles[last] = FillRegion.HandleFromMid(na, nb, mid);
                    UpdatePreview();
                }
            }
            else if (mode == ToolMode.Edit && bendingEdge && selected != null && bendEdge >= 0 && bendEdge < selected.Points.Count
                && verticesBeforeDrag != null && verticesBeforeDrag.Count == selected.Points.Count)
            {
                selected.EnsureHandles();
                int next = (bendEdge + 1) % selected.Points.Count;
                Vector3 na;
                Vector3 nb;
                Vector3 target = BendMid(verticesBeforeDrag[bendEdge], verticesBeforeDrag[next], selected, out na, out nb);
                selected.Points[bendEdge] = na;
                selected.Points[next] = nb;
                Vector3 chordMid = (na + nb) * 0.5f;
                float dx = target.x - chordMid.x;
                float dz = target.z - chordMid.z;
                if (dx * dx + dz * dz < 0.04f)
                    selected.Handles[bendEdge] = null;
                else
                    selected.Handles[bendEdge] = FillRegion.HandleFromMid(na, nb, new Vector3(target.x, chordMid.y, target.z));
                selected.Dirty = true;
            }
            else if (mode == ToolMode.Edit && sideDragging && selected != null)
            {
                DragSide();
            }
            else if (mode == ToolMode.Edit && axisDragging && selected != null)
            {
                DragAxis();
            }
            else if (mode == ToolMode.Edit && rotating && selected != null)
            {
                DragRotate();
            }
            else if (mode == ToolMode.Edit && draggingVertex && selected != null && dragVertex >= 0 && dragVertex < selected.Points.Count)
            {
                SnapResult sr = SnapHelper.Snap(mouseHit, null, selected, dragVertex, NeighbourRefs(dragVertex), null);
                SnapHelper.Last = sr;
                if (OwnedAreas.IsAllowed(sr.Position))
                {
                    selected.Points[dragVertex] = sr.Position;
                    selected.Dirty = true;
                }
            }
        }

        /// <summary>Mouse release: finishes the rectangle or records the finished edit as one undo step.</summary>
        private void HandleLeftUp()
        {
            bendingDraft = false;
            if (mode == ToolMode.Draw && drawPressing)
            {
                drawPressing = false;
                bool wasRect = rectDragging;
                if (wasRect)
                    UpdateRect();
                rectDragging = false;
                if (wasRect && rectQuad != null)
                {
                    CloseRectangle();
                }
                else
                {
                    ClearPreview();
                    FinishClick();
                }
            }

            if (rotating)
            {
                rotating = false;
            }

            if (sideDragging)
            {
                sideDragging = false;
                sideStretch = false;
                sideEdge = -1;
                if (selected != null && verticesBeforeDrag != null && handlesBeforeDrag != null)
                {
                    var hAfter = selected.SnapshotHandles();
                    List<Vector3> pAfter = new List<Vector3>(selected.Points);
                    if (HandlesDiffer(handlesBeforeDrag, hAfter) || PointsDiffer(verticesBeforeDrag, pAfter))
                        UndoStack.Record(new VerticesChangedCommand(selected, verticesBeforeDrag, pAfter, handlesBeforeDrag, hAfter));
                }
                verticesBeforeDrag = null;
                handlesBeforeDrag = null;
            }

            if (axisDragging)
            {
                axisDragging = false;
                if (!axisStretch && selected != null && verticesBeforeDrag != null && handlesBeforeDrag != null)
                {
                    var hAfter = selected.SnapshotHandles();
                    List<Vector3> pAfter = new List<Vector3>(selected.Points);
                    if (HandlesDiffer(handlesBeforeDrag, hAfter) || PointsDiffer(verticesBeforeDrag, pAfter))
                        UndoStack.Record(new VerticesChangedCommand(selected, verticesBeforeDrag, pAfter, handlesBeforeDrag, hAfter));
                }
                verticesBeforeDrag = null;
                handlesBeforeDrag = null;
            }

            if (bendingEdge)
            {
                bendingEdge = false;
                bendEdge = -1;
                SnapHelper.CurveGuide = null;
                if (selected != null && verticesBeforeDrag != null && handlesBeforeDrag != null)
                {
                    var hAfter = selected.SnapshotHandles();
                    if (HandlesDiffer(handlesBeforeDrag, hAfter) || PointsDiffer(verticesBeforeDrag, selected.Points))
                        UndoStack.Record(new VerticesChangedCommand(selected, verticesBeforeDrag, new List<Vector3>(selected.Points), handlesBeforeDrag, hAfter));
                }
                verticesBeforeDrag = null;
                handlesBeforeDrag = null;
            }

            if (draggingVertex)
            {
                draggingVertex = false;
                dragVertex = -1;
                SnapHelper.Last = default(SnapResult);

                if (selected != null && verticesBeforeDrag != null)
                {
                    List<Vector3> after = new List<Vector3>(selected.Points);
                    bool changed = verticesBeforeDrag.Count != after.Count;
                    if (!changed)
                    {
                        for (int i = 0; i < verticesBeforeDrag.Count; i++)
                        {
                            if (verticesBeforeDrag[i] != after[i])
                            {
                                changed = true;
                                break;
                            }
                        }
                    }
                    if (changed)
                        UndoStack.Record(new VerticesChangedCommand(selected, verticesBeforeDrag, after, handlesBeforeDrag, selected.SnapshotHandles()));
                }
                verticesBeforeDrag = null;
                handlesBeforeDrag = null;
            }
        }

        /// <summary>Deletes the selected fill (undoable).</summary>
        public void DeleteSelected()
        {
            if (selected == null)
                return;
            UndoStack.Do(new RemoveRegionCommand(selected));
            selected = null;

            // Back to the mode that was used before editing.
            if (mode == ToolMode.Edit)
                CurrentMode = lastDrawMode;
        }

        /// <summary>
        /// Release of a plain click while drawing: opens the fill under the cursor for editing when
        /// nothing snapped (hold Shift to draw there anyway), otherwise places the first point.
        /// </summary>
        private void FinishClick()
        {
            if (ModSettings.ClickToEdit.value && !ShiftHeld() && !pressSnap.Snapped)
            {
                FillRegion under = FindRegionUnderMouse();
                if (under != null)
                {
                    EditRegion(under);
                    return;
                }
            }
            AddPolygonPoint(pressSnap);
            bendingDraft = false;
            UpdatePreview();
        }

        /// <summary>Neighbours of a vertex of the selected fill; angles are measured from them.</summary>
        private List<Vector3> NeighbourRefs(int index)
        {
            angleRefBuf.Clear();
            if (selected != null && selected.Points.Count >= 3 && index >= 0 && index < selected.Points.Count)
            {
                int count = selected.Points.Count;
                angleRefBuf.Add(selected.Points[(index + count - 1) % count]);
                angleRefBuf.Add(selected.Points[(index + 1) % count]);
            }
            return angleRefBuf;
        }

        /// <summary>Deletes a vertex of the selected fill (undoable).</summary>
        private void DeleteVertex(int index)
        {
            if (selected == null || selected.Points.Count <= 3 || index < 0 || index >= selected.Points.Count)
                return;
            selected.EnsureHandles();
            List<Vector3> before = new List<Vector3>(selected.Points);
            List<Vector3?> hBefore = selected.SnapshotHandles();
            var tmp = new FillRegion();
            tmp.Points.AddRange(before);
            tmp.Handles.AddRange(hBefore);
            tmp.RemoveVertex(index);
            UndoStack.Do(new VerticesChangedCommand(selected, before, tmp.Points, hBefore, tmp.Handles));
        }

        /// <summary>Makes a curved edge straight again (undoable).</summary>
        private void StraightenEdge(int edge)
        {
            if (selected == null || edge < 0 || edge >= selected.Points.Count)
                return;
            selected.EnsureHandles();
            List<Vector3> pts = new List<Vector3>(selected.Points);
            List<Vector3?> hBefore = selected.SnapshotHandles();
            List<Vector3?> hAfter = new List<Vector3?>(hBefore);
            hAfter[edge] = null;
            UndoStack.Do(new VerticesChangedCommand(selected, pts, new List<Vector3>(pts), hBefore, hAfter));
        }

        /// <summary>Starts bending an edge.</summary>
        private void BeginBend(int edge)
        {
            selected.EnsureHandles();
            bendingEdge = true;
            bendEdge = edge;
            verticesBeforeDrag = new List<Vector3>(selected.Points);
            handlesBeforeDrag = selected.SnapshotHandles();
        }

        /// <summary>True when two handle lists differ.</summary>
        private static bool HandlesDiffer(List<Vector3?> a, List<Vector3?> b)
        {
            if (a.Count != b.Count)
                return true;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].HasValue != b[i].HasValue)
                    return true;
                if (a[i].HasValue && a[i].Value != b[i].Value)
                    return true;
            }
            return false;
        }

        /// <summary>True when two point lists differ.</summary>
        private static bool PointsDiffer(List<Vector3> a, List<Vector3> b)
        {
            if (a.Count != b.Count)
                return true;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return true;
            }
            return false;
        }

        /// <summary>Unit direction flipped, if needed, so that it points the same way as the reference.</summary>
        private static Vector2 SameSideAs(Vector2 d, Vector2 reference)
        {
            Vector2 n = d.normalized;
            return Vector2.Dot(n, reference) < 0f ? -n : n;
        }

        /// <summary>
        /// Where the bend of a curved edge goes: the cursor, or, when it is near a curve, the point that
        /// gives the edge the same radius as that curve (the end points may move onto the curve).
        /// </summary>
        private Vector3 BendMid(Vector3 a, Vector3 b, FillRegion ignore, out Vector3 newA, out Vector3 newB)
        {
            newA = a;
            newB = b;
            BendSnap bs;
            if (SnapHelper.SnapBend(a, b, mouseHit, ignore, out bs))
            {
                newA = bs.A;
                newB = bs.B;
                return bs.Mid;
            }

            // Not near a curve: the bend point snaps like any other point (edges, roads, buildings, other decals).
            SnapHelper.ExtraRays.Clear();
            SnapResult point = SnapHelper.Snap(mouseHit, null, ignore, ignore != null ? SnapHelper.IgnoreWholeRegion : -1);
            if (point.Snapped)
                return new Vector3(point.Position.x, mouseHit.y, point.Position.z);
            return mouseHit;
        }

        /// <summary>Search radius (metres) for orientation prediction.</summary>
        private static float PredictRadius(Vector3 at)
        {
            return Mathf.Clamp(SnapHelper.WorldPerPixel(at) * 45f, 8f, 30f);
        }

        /// <summary>
        /// Predicts the rectangle axis from the closest oriented object around a point. With
        /// lookWide the radius is four times larger, so even a loosely related wall or road gives
        /// the dominant direction.
        /// </summary>
        private bool PredictRectAxis(Vector3 at, bool lookWide, out Vector2 axis)
        {
            axis = lastRectU;
            float radius = PredictRadius(at);
            Vector2 dir;
            float dist;
            if (SnapHelper.PredictDirection(at, radius, out dir, out dist) ||
                (lookWide && SnapHelper.PredictDirection(at, radius * 4f, out dir, out dist)))
            {
                axis = SameSideAs(dir, lastRectU);
                return true;
            }
            return false;
        }

        /// <summary>World position of the side handle: next to the bend dot, along the edge.</summary>
        private bool SideHandlePosition(int edge, out Vector3 position)
        {
            position = Vector3.zero;
            if (selected == null || edge < 0 || edge >= selected.Points.Count)
                return false;
            selected.EnsureHandles();
            int count = selected.Points.Count;
            Vector3 ea = selected.Points[edge];
            Vector3 eb = selected.Points[(edge + 1) % count];
            Vector3 mid = selected.Handles[edge].HasValue ? FillRegion.MidOfHandle(ea, eb, selected.Handles[edge].Value) : (ea + eb) * 0.5f;
            float tx = eb.x - ea.x;
            float tz = eb.z - ea.z;
            float len = Mathf.Sqrt(tx * tx + tz * tz);
            if (len < 0.5f)
                return false;
            float offset = Mathf.Min(SnapHelper.WorldPerPixel(mid) * 42f, len * 0.3f);
            position = new Vector3(mid.x + tx / len * offset, mid.y, mid.z + tz / len * offset);

            // No handle when it would crowd a vertex: the player needs room to grab (and delete) the vertex.
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 sh = cam.WorldToScreenPoint(position);
                Vector3 sa = cam.WorldToScreenPoint(ea);
                Vector3 sb = cam.WorldToScreenPoint(eb);
                if (sh.z > 0f)
                {
                    Vector2 h2 = new Vector2(sh.x, sh.y);
                    if (Vector2.Distance(h2, new Vector2(sa.x, sa.y)) < 28f || Vector2.Distance(h2, new Vector2(sb.x, sb.y)) < 28f)
                        return false;
                }
            }
            return true;
        }

        /// <summary>Edge whose side handle is under the mouse, or -1.</summary>
        private int FindSideHandleUnderMouse()
        {
            Camera cam = Camera.main;
            if (selected == null || cam == null)
                return -1;
            int best = -1;
            float bestDist = 18f;
            for (int ed = 0; ed < selected.Points.Count; ed++)
            {
                Vector3 world;
                if (!SideHandlePosition(ed, out world))
                    continue;
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f)
                    continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), Input.mousePosition);
                Vector3 ea = selected.Points[ed];
                Vector3 eb = selected.Points[(ed + 1) % selected.Points.Count];
                float limit = BendDotPixels(cam, ea, eb, selected.Handles[ed].HasValue) + 9f;
                if (d < limit && d < bestDist)
                {
                    bestDist = d;
                    best = ed;
                }
            }
            return best;
        }

        /// <summary>Starts moving a side.</summary>
        private void BeginSideDrag(int edge)
        {
            selected.EnsureHandles();
            int count = selected.Points.Count;
            sideDragging = true;
            sideEdge = edge;
            sideOrigA = selected.Points[edge];
            sideOrigB = selected.Points[(edge + 1) % count];
            sideOrigHandle = selected.Handles[edge];
            sideStartHit = mouseHit;
            float tx = sideOrigB.x - sideOrigA.x;
            float tz = sideOrigB.z - sideOrigA.z;
            float len = Mathf.Max(Mathf.Sqrt(tx * tx + tz * tz), 1e-4f);
            sideNormal = new Vector2(-tz / len, tx / len);
            verticesBeforeDrag = new List<Vector3>(selected.Points);
            handlesBeforeDrag = selected.SnapshotHandles();

            // Shift: stretch the texture along the axis closest to the side's normal.
            sideStretch = ShiftHeld();
            if (sideStretch)
            {
                sideCentre = RegionCentre(selected);
                Vector2 ax;
                Vector2 az;
                TextureAxes(selected.Style.Angle, out ax, out az);
                sideStretchAxis = Mathf.Abs(sideNormal.x * ax.x + sideNormal.y * ax.y) >= Mathf.Abs(sideNormal.x * az.x + sideNormal.y * az.y) ? 0 : 1;
                Vector3 sideMid = (sideOrigA + sideOrigB) * 0.5f;
                sideStartDist = (sideMid.x - sideCentre.x) * sideNormal.x + (sideMid.z - sideCentre.z) * sideNormal.y;
                if (Mathf.Abs(sideStartDist) < 0.5f)
                    sideStartDist = sideStartDist < 0f ? -0.5f : 0.5f;
                sideStartTiling = selected.Style.Tiling;
            }
        }

        /// <summary>Shift + side handle: the texture is stretched along one axis, the fill stays as it is.</summary>
        private void DragSideStretch()
        {
            SnapHelper.Last = default(SnapResult);
            float cur = (mouseHit.x - sideCentre.x) * sideNormal.x + (mouseHit.z - sideCentre.z) * sideNormal.y;
            float scale = Mathf.Clamp(cur / sideStartDist, 0.05f, 20f);
            Vector2 t = sideStartTiling;
            if (sideStretchAxis == 0)
                t.x = Mathf.Clamp(t.x * scale, 0.25f, 5f);
            else
                t.y = Mathf.Clamp(t.y * scale, 0.25f, 5f);
            Vector2 now = FreeFillUI.CurrentStyle.Tiling;
            if (Mathf.Approximately(now.x, t.x) && Mathf.Approximately(now.y, t.y))
                return;
            FreeFillUI.CurrentStyle.Tiling = t;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>
        /// Moves both end points of the side along its normal, so the side stays parallel (a
        /// rectangle stays rectangular). Both end points snap to the targets that the toggles allow;
        /// the side takes the offset of the closest snap.
        /// </summary>
        private void DragSide()
        {
            int count = selected.Points.Count;
            if (sideEdge < 0 || sideEdge >= count)
                return;
            if (sideStretch)
            {
                DragSideStretch();
                return;
            }
            float t0 = (mouseHit.x - sideStartHit.x) * sideNormal.x + (mouseHit.z - sideStartHit.z) * sideNormal.y;
            float t = t0;
            float bestGap = float.MaxValue;
            SnapResult shown = default(SnapResult);
            for (int end = 0; end < 5; end++)
            {
                // The ends and three points between them: any part of the side can catch a target.
                Vector3 origin = Vector3.Lerp(sideOrigA, sideOrigB, end / 4f);
                Vector3 probe = new Vector3(origin.x + sideNormal.x * t0, mouseHit.y, origin.z + sideNormal.y * t0);
                SnapResult sr = SnapHelper.Snap(probe, null, selected, SnapHelper.IgnoreWholeRegion, null, null);
                if (!sr.Snapped)
                    continue;
                float tc = (sr.Position.x - origin.x) * sideNormal.x + (sr.Position.z - origin.z) * sideNormal.y;
                if (sr.HasEdge)
                {
                    // Where the normal through the end point meets the snapped edge.
                    float ex = sr.EdgeB.x - sr.EdgeA.x;
                    float ez = sr.EdgeB.z - sr.EdgeA.z;
                    float denom = sideNormal.x * ez - sideNormal.y * ex;
                    float el = Mathf.Sqrt(ex * ex + ez * ez);
                    if (el > 1e-4f && Mathf.Abs(denom) > 0.05f * el)
                        tc = ((sr.EdgeA.x - origin.x) * ez - (sr.EdgeA.z - origin.z) * ex) / denom;
                }
                float gap = Mathf.Abs(tc - t0);
                if (gap < bestGap)
                {
                    bestGap = gap;
                    t = tc;
                    shown = sr;
                    shown.Position = new Vector3(origin.x + sideNormal.x * tc, probe.y, origin.z + sideNormal.y * tc);
                }
            }
            SnapHelper.Last = shown;
            if (selected.Points.Count > 0 && !OwnedAreas.IsAllowed(new Vector3(sideOrigA.x + sideNormal.x * t, sideOrigA.y, sideOrigA.z + sideNormal.y * t)))
                return;

            Vector3 shift = new Vector3(sideNormal.x * t, 0f, sideNormal.y * t);
            selected.Points[sideEdge] = sideOrigA + shift;
            selected.Points[(sideEdge + 1) % count] = sideOrigB + shift;
            if (sideOrigHandle.HasValue)
                selected.Handles[sideEdge] = sideOrigHandle.Value + shift;
            selected.Dirty = true;
        }

        /// <summary>Centre of the bounds of a fill; the rotate circle sits there.</summary>
        private Vector3 RegionCentre(FillRegion region)
        {
            Vector3 min = region.Points[0];
            Vector3 max = region.Points[0];
            for (int i = 1; i < region.Points.Count; i++)
            {
                min = Vector3.Min(min, region.Points[i]);
                max = Vector3.Max(max, region.Points[i]);
            }
            return (min + max) * 0.5f;
        }

        /// <summary>
        /// Radius (metres) of the rotate circle: the same circle that the texture marker moves on. It stays
        /// within the fill.
        /// </summary>
        private float RotateRadius(FillRegion region, Vector3 centre)
        {
            Vector3 min = region.Points[0];
            Vector3 max = region.Points[0];
            for (int i = 1; i < region.Points.Count; i++)
            {
                min = Vector3.Min(min, region.Points[i]);
                max = Vector3.Max(max, region.Points[i]);
            }

            // The handle scales with the fill (so it grows as the camera gets closer) but stays
            // between 18 and 90 pixels on the screen.
            float wpp = SnapHelper.WorldPerPixel(centre);
            float radius = Mathf.Min(max.x - min.x, max.z - min.z) * 0.22f;
            radius = Mathf.Clamp(radius, wpp * 18f, wpp * 90f);
            return Mathf.Max(radius, 0.4f);
        }

        /// <summary>True while the texture is being rotated.</summary>
        public static bool IsRotating
        {
            get { return Instance != null && Instance.rotating; }
        }

        /// <summary>Centre of the selected fill and its texture angle while it is being rotated (for the angle read-out).</summary>
        public static bool TryGetRotateReadout(out Vector3 centre, out float angle)
        {
            centre = Vector3.zero;
            angle = 0f;
            FreeFillTool t = Instance;
            if (t == null || !t.rotating || t.selected == null || !t.selected.IsValid)
                return false;
            centre = t.RegionCentre(t.selected);
            angle = t.selected.Style.Angle;
            return true;
        }

        /// <summary>Texture axes in world XZ for an angle: X (red) and Z (blue).</summary>
        private static void TextureAxes(float angleDeg, out Vector2 axisX, out Vector2 axisZ)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            axisX = new Vector2(Mathf.Cos(a), -Mathf.Sin(a));
            axisZ = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
        }

        /// <summary>
        /// What of the centre handle is under the mouse: 0 nothing, 1 the ring (rotate), 2 the red
        /// line (texture X, 2 = positive end, 3 = negative), 4 and 5 the blue line (texture Z). They must be clicked on; the inside of the
        /// ring does nothing.
        /// </summary>
        private int HitCenter()
        {
            if (selected == null || !selected.IsValid || !hasMouseHit)
                return 0;
            Vector3 c = RegionCentre(selected);
            float r = RotateRadius(selected, c);
            float tol = Mathf.Max(SnapHelper.WorldPerPixel(c) * 8f, 0.15f);
            float dx = mouseHit.x - c.x;
            float dz = mouseHit.z - c.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (Mathf.Abs(dist - r) <= tol)
                return 1;
            if (dist > r + tol)
                return 0;
            Vector2 ax;
            Vector2 az;
            TextureAxes(selected.Style.Angle, out ax, out az);
            float offX = Mathf.Abs(dx * az.x + dz * az.y);
            float offZ = Mathf.Abs(dx * ax.x + dz * ax.y);
            float alongX = dx * ax.x + dz * ax.y;
            float alongZ = dx * az.x + dz * az.y;

            // Four half lines: +X, -X, +Z, -Z (2..5).
            if (offX <= tol && offX <= offZ)
                return alongX >= 0f ? 2 : 3;
            if (offZ <= tol)
                return alongZ >= 0f ? 4 : 5;
            return 0;
        }

        /// <summary>True while an axis line or the ring is being dragged.</summary>
        private float AxisProjection(Vector3 world)
        {
            return (world.x - axisCentre.x) * axisDir.x + (world.z - axisCentre.z) * axisDir.y;
        }

        /// <summary>Starts dragging an axis line (0 = X, 1 = Z); Shift stretches the texture.</summary>
        private void BeginAxisDrag(int index, float sign)
        {
            selected.EnsureHandles();
            axisDragging = true;
            axisIndex = index;
            axisSign = sign;
            axisStretch = ShiftHeld();
            axisCentre = RegionCentre(selected);
            Vector2 ax;
            Vector2 az;
            TextureAxes(selected.Style.Angle, out ax, out az);
            axisDir = (index == 0 ? ax : az) * sign;
            axisStartProj = AxisProjection(mouseHit);
            if (axisStartProj < 0.3f)
                axisStartProj = 0.3f;

            // Resizing only moves the selected end: the far end of the fill along the axis stays put.
            axisAnchor = float.MaxValue;
            for (int i = 0; i < selected.Points.Count; i++)
            {
                float pr = AxisProjection(selected.Points[i]);
                if (pr < axisAnchor)
                    axisAnchor = pr;
            }
            if (axisAnchor > axisStartProj - 0.3f)
                axisAnchor = axisStartProj - 0.3f;
            axisStartTiling = selected.Style.Tiling;
            verticesBeforeDrag = new List<Vector3>(selected.Points);
            handlesBeforeDrag = selected.SnapshotHandles();
        }

        /// <summary>Applies the axis drag: stretches the texture (Shift) or scales the fill about its centre along the axis.</summary>
        private void DragAxis()
        {
            float scale = axisStretch
                ? Mathf.Clamp(AxisProjection(mouseHit) / axisStartProj, 0.05f, 20f)
                : Mathf.Clamp((AxisProjection(mouseHit) - axisAnchor) / (axisStartProj - axisAnchor), 0.05f, 20f);
            if (axisStretch)
            {
                Vector2 t = axisStartTiling;
                if (axisIndex == 0)
                    t.x = Mathf.Clamp(t.x * scale, 0.25f, 5f);
                else
                    t.y = Mathf.Clamp(t.y * scale, 0.25f, 5f);
                Vector2 cur = FreeFillUI.CurrentStyle.Tiling;
                if (Mathf.Approximately(cur.x, t.x) && Mathf.Approximately(cur.y, t.y))
                    return;
                FreeFillUI.CurrentStyle.Tiling = t;
                FreeFillUI.ApplyToSelected();
                return;
            }

            if (verticesBeforeDrag == null || handlesBeforeDrag == null
                || verticesBeforeDrag.Count != selected.Points.Count || handlesBeforeDrag.Count != selected.Points.Count)
                return;
            selected.EnsureHandles();
            for (int i = 0; i < verticesBeforeDrag.Count; i++)
            {
                selected.Points[i] = ScaleAlongAxis(verticesBeforeDrag[i], scale);
                selected.Handles[i] = handlesBeforeDrag[i].HasValue ? (Vector3?)ScaleAlongAxis(handlesBeforeDrag[i].Value, scale) : null;
            }
            selected.Dirty = true;
        }

        private Vector3 ScaleAlongAxis(Vector3 p, float scale)
        {
            float along = AxisProjection(p) - axisAnchor;
            float shift = along * (scale - 1f);
            return new Vector3(p.x + axisDir.x * shift, p.y, p.z + axisDir.y * shift);
        }

        /// <summary>Angle of the mouse around the fill's centre in degrees.</summary>
        private float MouseAngleAroundCentre()
        {
            Vector3 c = RegionCentre(selected);
            return Mathf.Atan2(mouseHit.z - c.z, mouseHit.x - c.x) * Mathf.Rad2Deg;
        }

        /// <summary>Starts rotating the texture.</summary>
        private void BeginRotate()
        {
            rotating = true;
            rotStartMouseAngle = MouseAngleAroundCentre();
            rotStartStyleAngle = selected.Style.Angle;
        }

        /// <summary>
        /// Turns the texture with the mouse. The texture is sampled with the world rotated by
        /// +Angle, so it appears turned by -Angle: following the mouse counter-clockwise lowers
        /// Angle. Ctrl snaps to the angle step.
        /// </summary>
        private void DragRotate()
        {
            float turned = Mathf.DeltaAngle(rotStartMouseAngle, MouseAngleAroundCentre());
            float angle = rotStartStyleAngle - turned;
            angle = Mathf.Repeat(angle + 180f, 360f) - 180f;
            if (SnapHelper.CtrlHeld())
                angle = Mathf.Round(angle / SnapHelper.AngleStepDeg) * SnapHelper.AngleStepDeg;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, FreeFillUI.CurrentStyle.Angle)) < 0.01f)
                return;
            FreeFillUI.CurrentStyle.Angle = angle;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>True while Shift is held.</summary>
        private static bool ShiftHeld()
        {
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        /// <summary>Adds a point to the polygon being drawn.</summary>
        private void PendingAdd(Vector3 p, SnapKind kind, Vector2? dir)
        {
            pending.Add(p);
            pendingHandles.Add(null);
            pendingKinds.Add(kind);
            pendingDirs.Add(dir);
        }

        /// <summary>Removes the last point of the polygon being drawn.</summary>
        private void PendingRemoveLast()
        {
            int last = pending.Count - 1;
            if (last < 0)
                return;
            pending.RemoveAt(last);
            pendingHandles.RemoveAt(last);
            pendingKinds.RemoveAt(last);
            pendingDirs.RemoveAt(last);
        }

        /// <summary>Creates the fill from the drawn points and curve handles (undoable).</summary>
        private void ClosePolygon()
        {
            if (mode != ToolMode.Draw)
                return;

            if (pending.Count >= 3 && !OwnedAreas.IsAllowed(pending))
                return;

            // Points that coincide with their neighbour (several snaps at one place) are merged, so
            // the fill is always valid.
            var pts = new List<Vector3>();
            var hs = new List<Vector3?>();
            for (int pi = 0; pi < pending.Count; pi++)
            {
                if (pts.Count > 0 && SnapHelper.Sq2D(pts[pts.Count - 1], pending[pi]) < 0.0025f)
                    continue;
                pts.Add(pending[pi]);
                hs.Add(pi > 0 ? pendingHandles[pi] : null);
            }
            while (pts.Count > 1 && SnapHelper.Sq2D(pts[0], pts[pts.Count - 1]) < 0.0025f)
            {
                pts.RemoveAt(pts.Count - 1);
                hs.RemoveAt(hs.Count - 1);
            }

            if (pts.Count >= 3)
            {
                var region = new FillRegion();
                region.Points.AddRange(pts);
                region.EnsureHandles();
                for (int he = 0; he < pts.Count - 1; he++)
                    region.Handles[he] = hs[he + 1];
                region.Style = StyleForNewRegion();
                region.CurveSubdiv = Mathf.Clamp(ModSettings.CurveSubdiv.value, 1, 32);
                region.Dirty = true;
                UndoStack.Do(new AddRegionCommand(region));
                SelectDrawn(region);
            }

            ClearPending();
        }

        /// <summary>
        /// Style for a new fill: the root menu style. With nothing selected that is the panel style; with a fill
        /// selected the panel shows that fill, so the remembered root style is used (changes made to a selected fill
        /// do not carry over to the next one).
        /// </summary>
        private static DecalStyle StyleForNewRegion()
        {
            return FreeFillUI.Selected == null ? FreeFillUI.CurrentStyle.Clone() : FreeFillUI.DefaultStyle.Clone();
        }

        /// <summary>Selects a fill that was just drawn (option "Select fills after drawing").</summary>
        private static void SelectDrawn(FillRegion region)
        {
            if (ModSettings.SelectAfterDraw.value)
                FreeFillUI.Selected = region;
        }

        /// <summary>
        /// Recomputes the rectangle between the first corner and the cursor. The orientation is
        /// predicted from the objects around the corners (it is not tied to the camera or the map);
        /// corners snap where something is close and the far corner lines up with nearby vertices.
        /// Large rectangles stay free of all that.
        /// </summary>
        private void UpdateRect()
        {
            rectQuad = null;
            for (int i = 0; i < 4; i++)
                rectSnapKind[i] = SnapKind.None;
            if (!rectDragging || !hasMouseHit)
                return;

            Vector3 a = rectStart;
            SnapResult sb = SnapHelper.Last;
            Vector3 b = sb.Snapped ? sb.Position : mouseHit;
            float spanX = b.x - a.x;
            float spanZ = b.z - a.z;
            bool large = spanX * spanX + spanZ * spanZ > LargeRectangle * LargeRectangle;

            if (FreeFillUI.RectAlign && !rectUFromStart && !large && !SnapHelper.CtrlHeld())
            {
                Vector2 predicted;
                rectU = PredictRectAxis(b, false, out predicted) ? predicted : lastRectU;
            }

            if (SnapHelper.CtrlHeld())
            {
                // Ctrl: the orientation is a multiple of the angle step.
                float stepAngle = Mathf.Round(Mathf.Atan2(rectU.y, rectU.x) * Mathf.Rad2Deg / SnapHelper.AngleStepDeg) * SnapHelper.AngleStepDeg * Mathf.Deg2Rad;
                rectU = new Vector2(Mathf.Cos(stepAngle), Mathf.Sin(stepAngle));
            }

            Vector2 u = rectU;
            Vector2 v = new Vector2(-u.y, u.x);
            float du = spanX * u.x + spanZ * u.y;
            float dv = spanX * v.x + spanZ * v.y;
            float rawDu = du;
            float rawDv = dv;
            bool square = ShiftHeld();
            bool farSnapped = sb.Snapped && sb.Kind != SnapKind.Angle;

            if (farSnapped)
            {
                rectSnapKind[2] = sb.Kind;
            }
            else if (!square && !large)
            {
                bool duSnapped = false;
                bool dvSnapped = false;
                Vector3 c1 = new Vector3(a.x + u.x * du, a.y, a.z + u.y * du);
                Vector3 c2 = new Vector3(a.x + v.x * dv, a.y, a.z + v.y * dv);
                SnapResult s1 = SnapHelper.Snap(c1, null, null, -1);
                SnapResult s2 = SnapHelper.Snap(c2, null, null, -1);
                if (s1.Snapped)
                {
                    du = (s1.Position.x - a.x) * u.x + (s1.Position.z - a.z) * u.y;
                    rectSnapKind[1] = s1.Kind;
                    duSnapped = true;
                }
                if (s2.Snapped)
                {
                    dv = (s2.Position.x - a.x) * v.x + (s2.Position.z - a.z) * v.y;
                    rectSnapKind[3] = s2.Kind;
                    dvSnapped = true;
                }

                if (!duSnapped || !dvSnapped)
                {
                    float tolerance = Mathf.Clamp(SnapHelper.WorldPerPixel(b) * 10f, 0.3f, 2f);
                    guideBuf.Clear();
                    SnapHelper.CollectGuidePoints(b, PredictRadius(b), guideBuf);
                    float bestU = tolerance;
                    float bestV = tolerance;
                    float guideU = du;
                    float guideV = dv;
                    for (int g = 0; g < guideBuf.Count; g++)
                    {
                        float gu = (guideBuf[g].x - a.x) * u.x + (guideBuf[g].z - a.z) * u.y;
                        float gv = (guideBuf[g].x - a.x) * v.x + (guideBuf[g].z - a.z) * v.y;
                        if (!duSnapped && Mathf.Abs(gu - du) < bestU)
                        {
                            bestU = Mathf.Abs(gu - du);
                            guideU = gu;
                        }
                        if (!dvSnapped && Mathf.Abs(gv - dv) < bestV)
                        {
                            bestV = Mathf.Abs(gv - dv);
                            guideV = gv;
                        }
                    }
                    if (!duSnapped && !Mathf.Approximately(guideU, du))
                    {
                        du = guideU;
                        rectSnapKind[2] = SnapKind.Vertex;
                    }
                    if (!dvSnapped && !Mathf.Approximately(guideV, dv))
                    {
                        dv = guideV;
                        rectSnapKind[2] = SnapKind.Vertex;
                    }
                }
            }

            if (square)
            {
                float side = Mathf.Max(Mathf.Abs(du), Mathf.Abs(dv));
                du = du < 0f ? -side : side;
                dv = dv < 0f ? -side : side;
            }

            if (Mathf.Abs(du) < 1f || Mathf.Abs(dv) < 1f)
            {
                // Snapping made the rectangle flat: fall back to the plain cursor span so the fill is still created.
                du = rawDu;
                dv = rawDv;
                if (square)
                {
                    float side2 = Mathf.Max(Mathf.Abs(du), Mathf.Abs(dv));
                    du = du < 0f ? -side2 : side2;
                    dv = dv < 0f ? -side2 : side2;
                }
                for (int rk = 0; rk < 4; rk++)
                    rectSnapKind[rk] = SnapKind.None;
                if (Mathf.Abs(du) < 1f || Mathf.Abs(dv) < 1f)
                    return;
            }

            float y = (a.y + b.y) * 0.5f;
            Vector3 p0 = new Vector3(a.x, y, a.z);
            Vector3 p1 = new Vector3(a.x + u.x * du, y, a.z + u.y * du);
            Vector3 p2 = new Vector3(a.x + u.x * du + v.x * dv, y, a.z + u.y * du + v.y * dv);
            Vector3 p3 = new Vector3(a.x + v.x * dv, y, a.z + v.y * dv);
            rectQuad = new[] { p0, p1, p2, p3 };
            rectSnapKind[0] = SnapKind.None;
        }

        /// <summary>
        /// Creates the fill from the rectangle.
        /// </summary>
        private void CloseRectangle()
        {
            Vector3[] rect = rectQuad;
            if (rect != null && OwnedAreas.IsAllowed(rect))
            {
                var region = new FillRegion();
                region.Points.AddRange(rect);
                region.EnsureHandles();
                region.Style = StyleForNewRegion();
                region.Dirty = true;
                lastRectU = rectU;
                UndoStack.Do(new AddRegionCommand(region));
                SelectDrawn(region);
            }
            rectQuad = null;
            ClearPreview();
        }

        /// <summary>Cancels the shape being drawn, or leaves the tool when nothing is being drawn.</summary>
        private void Cancel()
        {
            if (pending.Count > 0 || rectDragging || drawPressing)
                ClearPending();
            else if (selected != null)
                selected = null;
            else
                FreeFillUI.CloseTool();
        }

        /// <summary>Clears every draft and drag state.</summary>
        private void ClearPending()
        {
            pending.Clear();
            pendingHandles.Clear();
            pendingKinds.Clear();
            pendingDirs.Clear();
            SnapHelper.ExtraRays.Clear();
            bendingDraft = false;
            bendingEdge = false;
            rectQuad = null;
            rectDragging = false;
            drawPressing = false;
            ClearPreview();
        }

        /// <summary>Vertex of the selected fill under the mouse, or -1.</summary>
        private int FindVertexUnderMouse()
        {
            List<Vector3> pts = selected != null ? selected.Points : null;
            if (pts == null)
                return -1;

            // Pick radius in screen pixels.
            const float pickRadius = 12f;
            Camera cam = Camera.main;
            if (cam == null)
                return -1;

            int best = -1;
            float bestDist = pickRadius;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 screen = cam.WorldToScreenPoint(pts[i]);
                if (screen.z <= 0f)
                    continue;
                float dist = Vector2.Distance(new Vector2(screen.x, screen.y), Input.mousePosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>
        /// Edge under the mouse, measured in screen pixels along the edges as drawn (curved edges
        /// are picked on the curve). Returns the edge index and the point where a new vertex would
        /// go.
        /// </summary>
        private int FindEdgeUnderMouse(out Vector3 insertPos)
        {
            insertPos = Vector3.zero;
            Camera cam = Camera.main;
            if (selected == null || selected.Points.Count < 3 || cam == null)
                return -1;

            Vector2 m = Input.mousePosition;
            float best = 10f;
            int bestEdge = -1;
            var samples = new List<Vector3>();
            int count = selected.Points.Count;
            for (int ed = 0; ed < count; ed++)
            {
                samples.Clear();
                selected.EdgeSamples(ed, samples);
                for (int k = 0; k < samples.Count - 1; k++)
                {
                    Vector3 sa = cam.WorldToScreenPoint(samples[k]);
                    Vector3 sb = cam.WorldToScreenPoint(samples[k + 1]);
                    if (sa.z <= 0f || sb.z <= 0f)
                        continue;
                    float d = DistanceToSegment2D(m, new Vector2(sa.x, sa.y), new Vector2(sb.x, sb.y));
                    if (d < best)
                    {
                        best = d;
                        bestEdge = ed;
                        Vector2 proj;
                        ProjectToSegmentXZ(mouseHit, samples[k], samples[k + 1], out proj);
                        insertPos = new Vector3(proj.x, mouseHit.y, proj.y);
                    }
                }
            }
            return bestEdge;
        }

        /// <summary>Size (pixels) of the bend dot of an edge: it follows the length of the edge on the screen, like the centre ring follows the fill.</summary>
        private static float BendDotPixels(Camera cam, Vector3 ea, Vector3 eb, bool curved)
        {
            if (cam == null)
                return 5f;
            Vector3 a = cam.WorldToScreenPoint(ea);
            Vector3 b = cam.WorldToScreenPoint(eb);
            if (a.z <= 0f || b.z <= 0f)
                return 4f;
            float len = Vector2.Distance(new Vector2(a.x, a.y), new Vector2(b.x, b.y));
            return Mathf.Clamp(len * 0.06f, 3.5f, 12f) * (curved ? 1.25f : 1f);
        }

        /// <summary>
        /// Edge whose bend dot (the middle of the edge or of its curve) is under the mouse, or -1.
        /// </summary>
        private int FindBendDotUnderMouse(bool curvedOnly)
        {
            Camera cam = Camera.main;
            if (selected == null || cam == null)
                return -1;
            selected.EnsureHandles();
            int count = selected.Points.Count;
            int best = -1;
            float bestDist = float.MaxValue;
            for (int ed = 0; ed < count; ed++)
            {
                if (curvedOnly && !selected.Handles[ed].HasValue)
                    continue;
                Vector3 ea = selected.Points[ed];
                Vector3 eb = selected.Points[(ed + 1) % count];
                Vector3 mid = selected.Handles[ed].HasValue ? FillRegion.MidOfHandle(ea, eb, selected.Handles[ed].Value) : (ea + eb) * 0.5f;
                Vector3 sp = cam.WorldToScreenPoint(mid);
                if (sp.z <= 0f)
                    continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), Input.mousePosition);
                // Only inside the drawn dot (plus a small margin): a click anywhere else must add a node,
                // move a side or select, not start a curve.
                float limit = BendDotPixels(cam, ea, eb, selected.Handles[ed].HasValue) + 3f;
                if (d < limit && d < bestDist)
                {
                    bestDist = d;
                    best = ed;
                }
            }
            return best;
        }

        /// <summary>Distance from a point to a segment in screen space.</summary>
        private static float DistanceToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ba = b - a;
            float t = Vector2.Dot(p - a, ba) / Mathf.Max(ba.sqrMagnitude, 1e-6f);
            t = Mathf.Clamp01(t);
            return Vector2.Distance(p, a + ba * t);
        }

        /// <summary>Closest point of a segment to a point in the XZ plane.</summary>
        private static void ProjectToSegmentXZ(Vector3 p, Vector3 a, Vector3 b, out Vector2 closest)
        {
            Vector2 pa = new Vector2(p.x - a.x, p.z - a.z);
            Vector2 ba = new Vector2(b.x - a.x, b.z - a.z);
            float t = (pa.x * ba.x + pa.y * ba.y) / Mathf.Max(ba.sqrMagnitude, 1e-6f);
            t = Mathf.Clamp01(t);
            closest = new Vector2(a.x, a.z) + ba * t;
        }

        /// <summary>Fill under the mouse (for selection in Edit mode).</summary>
        private FillRegion FindRegionUnderMouse()
        {
            Vector2 p = new Vector2(mouseHit.x, mouseHit.z);
            for (int i = RegionManager.Regions.Count - 1; i >= 0; i--)
            {
                FillRegion r = RegionManager.Regions[i];
                if (r.IsValid && PointInPolygon(p, r.GetOutline()))
                    return r;
            }
            return null;
        }

        /// <summary>Point-in-polygon test in the XZ plane.</summary>
        private static bool PointInPolygon(Vector2 p, Vector3[] poly)
        {
            bool inside = false;
            int j = poly.Length - 1;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = new Vector2(poly[i].x, poly[i].z);
                Vector2 b = new Vector2(poly[j].x, poly[j].z);
                if ((a.y > p.y) != (b.y > p.y))
                {
                    float cross = (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x;
                    if (p.x < cross)
                        inside = !inside;
                }
                j = i;
            }
            return inside;
        }

        /// <summary>
        /// Per-frame update: finds the mouse position, snaps the cursor and updates the preview.
        /// </summary>
        protected override void OnToolUpdate()
        {
            hasMouseHit = TryRaycast(out mouseHit);

            FreeFillUI.ValidateSelection();

            bool overUi = FreeFillUI.PointerOverUI();
            ToolController controller = ToolsModifierControl.toolController;
            if (controller != null && controller.IsInsideUI)
                overUi = true;

            bool dragging = draggingVertex || sideDragging || bendingEdge || rotating || axisDragging;
            if (!hasMouseHit || overUi)
            {
                if (!dragging)
                    SnapHelper.Last = default(SnapResult);
            }
            else if (mode == ToolMode.Draw)
            {
                // The snap scans roads, buildings and fills; it is only repeated when something it depends on changed.
                int stateKey = pending.Count * 8 + (rectDragging ? 1 : 0) + (SnapHelper.CtrlHeld() ? 2 : 0) + (SnapHelper.SnapStraight ? 4 : 0)
                    + (SnapHelper.SnapNetworks ? 64 : 0) + (SnapHelper.SnapBuildings ? 128 : 0) + (SnapHelper.SnapDecals ? 256 : 0)
                    + (SnapHelper.SnapZoning ? 512 : 0)
                    + RegionManager.Regions.Count * 1024;
                float mdx = mouseHit.x - lastSnapPos.x;
                float mdz = mouseHit.z - lastSnapPos.z;
                if (stateKey != lastSnapState || mdx * mdx + mdz * mdz > 0.0001f || Time.unscaledTime > lastSnapTime + 0.5f)
                {
                    lastSnapState = stateKey;
                    lastSnapPos = mouseHit;
                    lastSnapTime = Time.unscaledTime;
                    lastSnapResult = rectDragging ? SnapHelper.Snap(mouseHit, null, null, -1) : SnapForDraw();
                }
                SnapHelper.Last = lastSnapResult;
            }
            else if (mode == ToolMode.Edit && !dragging)
            {
                SnapHelper.Last = default(SnapResult);
                SnapHelper.Guides.Clear();
            }

            cursorValid = hasMouseHit && !overUi && mode == ToolMode.Draw;
            cursorPos = SnapHelper.Last.Snapped ? SnapHelper.Last.Position : mouseHit;

            if (mode == ToolMode.Draw && pending.Count > 0)
            {
                UpdatePreview();
            }
            else if (mode == ToolMode.Draw && rectDragging)
            {
                UpdateRect();
                UpdatePreview();
            }
            else if (mode == ToolMode.Draw && PreviewPoints != null && PreviewPoints.Count > 0)
            {
                ClearPreview();
            }
        }

        /// <summary>Rebuilds the preview outline of the shape being drawn.</summary>
        private void UpdatePreview()
        {
            if (PreviewPoints == null)
                PreviewPoints = new List<Vector3>();

            PreviewPoints.Clear();

            if (mode == ToolMode.Draw && pending.Count > 0)
            {
                var raw = new List<Vector3>();
                int segs = FillRegion.CurveSegments(ModSettings.CurveSubdiv.value);
                int pn = pending.Count;
                for (int i = 0; i < pn; i++)
                {
                    if (i + 1 < pn)
                        FillRegion.AppendEdge(raw, pending[i], pending[i + 1], pendingHandles[i + 1], segs);
                    else
                        raw.Add(pending[i]);
                }
                if (hasMouseHit && !(bendingDraft && pendingHandles[pn - 1].HasValue))
                    raw.Add(SnapHelper.Last.Snapped ? SnapHelper.Last.Position : mouseHit);
                PreviewPoints.AddRange(raw);
                UpdateRoutedPreview(raw);
            }
            else if (mode == ToolMode.Draw && rectDragging && hasMouseHit)
            {
                if (rectQuad != null)
                {
                    PreviewPoints.AddRange(rectQuad);
                    PreviewPoints.Add(rectQuad[0]);
                    UpdateRoutedPreview(new List<Vector3>(rectQuad));
                }
                else
                {
                    previewPieces = null;
                }
            }
        }

        // The shape being drawn as it will be filled (routed around obstacles and other fills); refreshed a
        // few times per second.
        private List<Vector3[]> previewPieces;
        private float nextRoute;

        /// <summary>Computes the routed preview of the outline being drawn.</summary>
        private void UpdateRoutedPreview(List<Vector3> outline)
        {
            DecalStyle style = FreeFillUI.CurrentStyle;
            if (style.Override || !style.SmartDetection || outline.Count < 3)
            {
                previewPieces = null;
                previewEdges.Clear();
                return;
            }
            if (Time.unscaledTime < nextRoute)
                return;
            int hash = outline.Count;
            unchecked
            {
                // Anything that changes the routed result goes into the hash, not only the outline.
                hash = hash * 31 + (style.Override ? 1 : 0) + (style.SmartDetection ? 2 : 0);
                hash = hash * 31 + RegionManager.Regions.Count + Obstacles.Generation * 977;
                for (int hi = 0; hi < outline.Count; hi++)
                    hash = hash * 31 + (int)(outline[hi].x * 20f) * 7 + (int)(outline[hi].z * 20f);
            }
            if (hash == lastRouteHash && previewPieces != null)
                return;
            lastRouteHash = hash;
            nextRoute = Time.unscaledTime + 0.15f;
            try
            {
                previewPieces = RegionManager.PreviewPieces(outline.ToArray(), style);
                BuildPreviewEdges();
            }
            catch (System.Exception ex)
            {
                previewPieces = null;
                previewEdges.Clear();
                Log.Warning("route preview failed: " + ex.Message);
            }
        }

        // Edges of the routed preview that are drawn (pairs of points); cuts between pieces of the same
        // fill are left out.
        private readonly List<Vector3> previewEdges = new List<Vector3>();
        private readonly Dictionary<long, int> edgeCount = new Dictionary<long, int>();

        private static long QuantizedPoint(Vector3 p)
        {
            return ((long)Mathf.RoundToInt(p.x * 50f) << 32) ^ (uint)Mathf.RoundToInt(p.z * 50f);
        }

        private static long EdgeKey(Vector3 a, Vector3 b)
        {
            long qa = QuantizedPoint(a);
            long qb = QuantizedPoint(b);
            return qa < qb ? unchecked(qa * 1000003L + qb) : unchecked(qb * 1000003L + qa);
        }

        /// <summary>
        /// Collects the outer edges of the preview pieces. An edge is skipped when the other side of it
        /// lies inside another piece (a cut between pieces of the same fill), which also covers
        /// edges that only partly touch.
        /// </summary>
        private void BuildPreviewEdges()
        {
            previewEdges.Clear();
            if (previewPieces == null)
                return;
            int count = previewPieces.Count;
            if (count > 300)
            {
                BuildPreviewEdgesCoarse();
                return;
            }

            var areas = new float[count];
            for (int pi = 0; pi < count; pi++)
                areas[pi] = PieceArea(previewPieces[pi]);

            for (int pi = 0; pi < count; pi++)
            {
                Vector3[] piece = previewPieces[pi];
                float sign = areas[pi] >= 0f ? 1f : -1f;
                for (int k = 0; k < piece.Length; k++)
                {
                    Vector3 a = piece[k];
                    Vector3 b = piece[(k + 1) % piece.Length];
                    float ex = b.x - a.x;
                    float ez = b.z - a.z;
                    float el = Mathf.Sqrt(ex * ex + ez * ez);
                    if (el < 0.02f)
                        continue;
                    float px = (a.x + b.x) * 0.5f + ez / el * sign * 0.04f;
                    float pz = (a.z + b.z) * 0.5f - ex / el * sign * 0.04f;
                    bool covered = false;
                    for (int qi = 0; qi < count && !covered; qi++)
                    {
                        if (qi != pi && PointInConvex(previewPieces[qi], px, pz, areas[qi] >= 0f ? 1f : -1f))
                            covered = true;
                    }
                    if (covered)
                        continue;
                    previewEdges.Add(a);
                    previewEdges.Add(b);
                }
            }
        }

        /// <summary>Old edge matching for very large previews: edges used by exactly one piece.</summary>
        private void BuildPreviewEdgesCoarse()
        {
            edgeCount.Clear();
            for (int pi = 0; pi < previewPieces.Count; pi++)
            {
                Vector3[] piece = previewPieces[pi];
                for (int k = 0; k < piece.Length; k++)
                {
                    long key = EdgeKey(piece[k], piece[(k + 1) % piece.Length]);
                    int n;
                    edgeCount.TryGetValue(key, out n);
                    edgeCount[key] = n + 1;
                }
            }
            for (int pj = 0; pj < previewPieces.Count; pj++)
            {
                Vector3[] piece = previewPieces[pj];
                for (int k = 0; k < piece.Length; k++)
                {
                    Vector3 a = piece[k];
                    Vector3 b = piece[(k + 1) % piece.Length];
                    if (edgeCount[EdgeKey(a, b)] > 1)
                        continue;
                    previewEdges.Add(a);
                    previewEdges.Add(b);
                }
            }
        }

        /// <summary>Signed area of a piece in the XZ plane.</summary>
        private static float PieceArea(Vector3[] p)
        {
            float area = 0f;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 c = p[i];
                Vector3 n = p[(i + 1) % p.Length];
                area += c.x * n.z - n.x * c.z;
            }
            return area * 0.5f;
        }

        /// <summary>Point-in-convex-polygon test (sign = +1 for counter-clockwise pieces).</summary>
        private static bool PointInConvex(Vector3[] poly, float px, float pz, float sign)
        {
            for (int i = 0; i < poly.Length; i++)
            {
                Vector3 a = poly[i];
                Vector3 b = poly[(i + 1) % poly.Length];
                float cross = ((b.x - a.x) * (pz - a.z) - (b.z - a.z) * (px - a.x)) * sign;
                if (cross < 0f)
                    return false;
            }
            return true;
        }

        /// <summary>Clears the preview.</summary>
        private void ClearPreview()
        {
            previewPieces = null;
            previewEdges.Clear();
            if (PreviewPoints != null)
                PreviewPoints.Clear();
        }

        /// <summary>Line width in metres for a given width in pixels.</summary>
        private static float LineWidth(Vector3 at, float pixels)
        {
            return Mathf.Clamp(SnapHelper.WorldPerPixel(at) * pixels, 0.04f, 3f);
        }

        /// <summary>Draws a circle outline as short segments.</summary>
        private static void DrawRing(OverlayEffect overlay, RenderManager.CameraInfo cameraInfo, Color color, Vector3 centre, float radius, float width)
        {
            const int Segments = 48;
            Vector3 prev = centre + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= Segments; i++)
            {
                float ang = i * Mathf.PI * 2f / Segments;
                Vector3 p = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
                overlay.DrawSegment(cameraInfo, color, new Segment3(prev, p), width, 0f, centre.y - OverlayYRange, centre.y + OverlayYRange, false, true);
                prev = p;
            }
        }

        /// <summary>
        /// Draws the overlay: the cursor and the lines it snapped to, the outline being drawn (and where
        /// it is routed around obstacles) and, for the selected fill, the vertices, bend dots, side
        /// handles and the rotate circle.
        /// </summary>
        // Height range (metres around the start of a line) in which overlay lines are drawn on the terrain: a small
        // range made lines vanish where the terrain between two points is bumpy.
        private const float OverlayYRange = 60f;

        public override void RenderOverlay(RenderManager.CameraInfo cameraInfo)
        {
            base.RenderOverlay(cameraInfo);

            var overlay = Singleton<RenderManager>.instance.OverlayEffect;

            if (mode == ToolMode.Draw || draggingVertex || sideDragging)
            {
                for (int gi = 0; gi < SnapHelper.Guides.Count; gi++)
                {
                    GuideLine gl = SnapHelper.Guides[gi];
                    Color gc = SnapColor(gl.Kind);
                    gc.a = 0.55f;
                    overlay.DrawSegment(cameraInfo, gc, new Segment3(gl.A, gl.B), LineWidth(gl.A, 1.5f), 0f, gl.A.y - OverlayYRange, gl.A.y + OverlayYRange, false, true);
                }
            }

            if (SnapHelper.CurveGuide != null && (bendingEdge || bendingDraft))
            {
                Vector3[] cg = SnapHelper.CurveGuide;
                for (int ci = 0; ci < cg.Length - 1; ci++)
                    overlay.DrawSegment(cameraInfo, new Color(1f, 0.6f, 0.15f, 0.7f), new Segment3(cg[ci], cg[ci + 1]), LineWidth(cg[ci], 2f), 0f, cg[ci].y - OverlayYRange, cg[ci].y + OverlayYRange, false, true);
            }

            if (cursorValid)
            {
                SnapResult cs = SnapHelper.Last;
                float dot = Mathf.Clamp(SnapHelper.WorldPerPixel(cursorPos) * 7f, 0.3f, 6f);
                Color dc = cs.Snapped ? SnapColor(cs.Kind) : new Color(1f, 1f, 1f, 0.95f);
                if (!OwnedAreas.IsAllowed(cursorPos))
                    dc = new Color(1f, 0.2f, 0.2f, 0.95f);
                overlay.DrawCircle(cameraInfo, new Color(0f, 0f, 0f, 0.55f), cursorPos, dot * 1.5f, cursorPos.y - OverlayYRange, cursorPos.y + OverlayYRange, false, true);
                overlay.DrawCircle(cameraInfo, dc, cursorPos, dot, cursorPos.y - OverlayYRange, cursorPos.y + OverlayYRange, false, true);
                if (cs.Constraints >= 2)
                    DrawRing(overlay, cameraInfo, dc, cursorPos, dot * 1.4f, LineWidth(cursorPos, 1.5f));
            }

            if (mode == ToolMode.Draw && PreviewPoints != null && PreviewPoints.Count >= 2)
            {
                Color trail = new Color(1f, 1f, 1f, previewPieces != null ? 0.35f : 0.75f);
                for (int i = 0; i < PreviewPoints.Count - 1; i++)
                {
                    Vector3 a = PreviewPoints[i];
                    Vector3 b = PreviewPoints[i + 1];
                    overlay.DrawSegment(cameraInfo, trail, new Segment3(a, b), LineWidth(a, 2f), 0f, a.y - OverlayYRange, a.y + OverlayYRange, false, true);
                }

                if (previewPieces != null)
                {
                    Color routed = new Color(0.35f, 1f, 0.5f, 0.95f);
                    for (int ei = 0; ei + 1 < previewEdges.Count; ei += 2)
                    {
                        Vector3 ra = previewEdges[ei];
                        Vector3 rb = previewEdges[ei + 1];
                        overlay.DrawSegment(cameraInfo, routed, new Segment3(ra, rb), LineWidth(ra, 2.5f), 0f, ra.y - OverlayYRange, ra.y + OverlayYRange, false, true);
                    }
                }

                if (pending.Count >= 2)
                {
                    Vector3 end = PreviewPoints[PreviewPoints.Count - 1];
                    Vector3 start = pending[0];
                    overlay.DrawSegment(cameraInfo, new Color(1f, 1f, 1f, 0.25f), new Segment3(end, start), LineWidth(end, 1.5f), 0f, end.y - OverlayYRange, end.y + OverlayYRange, false, true);
                }

                foreach (Vector3 p in pending)
                {
                    float rad = Mathf.Clamp(SnapHelper.WorldPerPixel(p) * 4f, 0.25f, 4f);
                    overlay.DrawCircle(cameraInfo, new Color(1f, 1f, 1f, 0.9f), p, rad * 2f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                }

                for (int i = 1; i < pending.Count; i++)
                {
                    if (!pendingHandles[i].HasValue)
                        continue;
                    Vector3 mid = FillRegion.MidOfHandle(pending[i - 1], pending[i], pendingHandles[i].Value);
                    float rad = Mathf.Clamp(SnapHelper.WorldPerPixel(mid) * 3.5f, 0.2f, 3f);
                    overlay.DrawCircle(cameraInfo, new Color(1f, 0.6f, 0.15f, 0.95f), mid, rad * 2f, mid.y - OverlayYRange, mid.y + OverlayYRange, false, true);
                }
            }

            if (mode == ToolMode.Draw && rectDragging && rectQuad != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = rectQuad[i];
                    bool snappedCorner = rectSnapKind[i] != SnapKind.None || i == 0;
                    float rad = Mathf.Clamp(SnapHelper.WorldPerPixel(p) * (snappedCorner ? 6f : 4f), 0.3f, 6f);
                    Color c = snappedCorner ? SnapColor(i == 0 ? SnapKind.Vertex : rectSnapKind[i]) : new Color(1f, 1f, 1f, 0.8f);
                    overlay.DrawCircle(cameraInfo, c, p, rad * 2f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                }
            }

            if (selected != null && selected.IsValid)
            {
                Vector3[] outline = selected.GetOutline();
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector3 a = outline[i];
                    Vector3 b = outline[(i + 1) % outline.Length];
                    overlay.DrawSegment(cameraInfo, Color.cyan, new Segment3(a, b), LineWidth(a, 2f), 0f, a.y - OverlayYRange, a.y + OverlayYRange, false, true);
                }

                for (int i = 0; i < selected.Points.Count; i++)
                {
                    Vector3 p = selected.Points[i];
                    float rad = Mathf.Clamp(SnapHelper.WorldPerPixel(p) * 5f, 0.3f, 5f);
                    Color c = i == dragVertex ? Color.yellow : Color.white;
                    overlay.DrawCircle(cameraInfo, c, p, rad * 2f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                }

                // Rotate circle: a large circle in the centre; the texture axes and the marker on it show the
                // current orientation.
                Vector3 centre = RegionCentre(selected);
                float ringRadius = RotateRadius(selected, centre);
                float ringWidth = LineWidth(centre, 2.5f);
                Color rotColor = rotating ? Color.yellow : new Color(0.95f, 0.35f, 0.95f, 0.95f);
                float texRad = selected.Style.Angle * Mathf.Deg2Rad;
                Vector3 axisU = new Vector3(Mathf.Cos(texRad), 0f, -Mathf.Sin(texRad));
                Vector3 axisV = new Vector3(Mathf.Sin(texRad), 0f, Mathf.Cos(texRad));
                DrawRing(overlay, cameraInfo, rotColor, centre, ringRadius, ringWidth);
                for (int tick = 0; tick < 24; tick++)
                {
                    float ta = tick * 15f * Mathf.Deg2Rad;
                    float inner = ringRadius * (tick % 6 == 0 ? 0.78f : 0.9f);
                    Vector3 t0 = centre + new Vector3(Mathf.Cos(ta), 0f, Mathf.Sin(ta)) * inner;
                    Vector3 t1 = centre + new Vector3(Mathf.Cos(ta), 0f, Mathf.Sin(ta)) * ringRadius;
                    overlay.DrawSegment(cameraInfo, new Color(rotColor.r, rotColor.g, rotColor.b, 0.6f), new Segment3(t0, t1), LineWidth(centre, 1.2f), 0f, centre.y - OverlayYRange, centre.y + OverlayYRange, false, true);
                }
                // Four half lines from the centre: red = texture X (+ and -), blue = texture Z.
                for (int hl = 0; hl < 4; hl++)
                {
                    int axisNo = hl / 2;
                    float sgn = hl % 2 == 0 ? 1f : -1f;
                    Vector3 dirW = (axisNo == 0 ? axisU : axisV) * sgn;
                    bool active = axisDragging && axisIndex == axisNo && Mathf.Approximately(axisSign, sgn);
                    Color col = active ? Color.yellow
                        : (axisNo == 0 ? new Color(1f, 0.3f, 0.3f, 0.95f) : new Color(0.35f, 0.55f, 1f, 0.95f));
                    overlay.DrawSegment(cameraInfo, col, new Segment3(centre, centre + dirW * ringRadius), LineWidth(centre, 3f), 0f, centre.y - OverlayYRange, centre.y + OverlayYRange, false, true);
                }
                Vector3 marker = centre + axisU * ringRadius;
                float markerRad = Mathf.Clamp(SnapHelper.WorldPerPixel(centre) * 6f, 0.3f, 5f);
                overlay.DrawCircle(cameraInfo, rotColor, marker, markerRad * 2f, marker.y - OverlayYRange, marker.y + OverlayYRange, false, true);

                // Side handles: small rectangles lying along their side.
                for (int sh = 0; sh < selected.Points.Count; sh++)
                {
                    Vector3 sideWorld;
                    if (!SideHandlePosition(sh, out sideWorld))
                        continue;
                    Vector3 sa = selected.Points[sh];
                    Vector3 sb = selected.Points[(sh + 1) % selected.Points.Count];
                    float sx = sb.x - sa.x;
                    float sz = sb.z - sa.z;
                    float sl = Mathf.Sqrt(sx * sx + sz * sz);
                    if (sl < 1e-4f)
                        continue;
                    Vector3 along = new Vector3(sx / sl, 0f, sz / sl);
                    float wpp = SnapHelper.WorldPerPixel(sideWorld);
                    Color sideColor = (sideDragging && sh == sideEdge) ? Color.yellow : new Color(1f, 0.5f, 0.05f, 1f);
                    float halfLen = wpp * 16f;
                    float thick = Mathf.Max(wpp * 12f, 0.2f);
                    overlay.DrawSegment(cameraInfo, new Color(0f, 0f, 0f, 0.75f), new Segment3(sideWorld - along * (halfLen + wpp * 2f), sideWorld + along * (halfLen + wpp * 2f)),
                        thick + wpp * 4f, 0f, sideWorld.y - OverlayYRange, sideWorld.y + OverlayYRange, false, true);
                    overlay.DrawSegment(cameraInfo, sideColor, new Segment3(sideWorld - along * halfLen, sideWorld + along * halfLen),
                        thick, 0f, sideWorld.y - OverlayYRange, sideWorld.y + OverlayYRange, false, true);
                }

                selected.EnsureHandles();
                int pc = selected.Points.Count;
                for (int i = 0; i < pc; i++)
                {
                    bool curved = selected.Handles[i].HasValue;
                    Vector3 ea = selected.Points[i];
                    Vector3 eb = selected.Points[(i + 1) % pc];
                    Vector3 mid = curved ? FillRegion.MidOfHandle(ea, eb, selected.Handles[i].Value) : (ea + eb) * 0.5f;
                    float rad = SnapHelper.WorldPerPixel(mid) * BendDotPixels(Camera.main, ea, eb, curved);
                    Color c = (bendingEdge && i == bendEdge) ? Color.yellow
                        : (curved ? new Color(0.75f, 0.55f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.5f));
                    overlay.DrawCircle(cameraInfo, c, mid, rad * 2f, mid.y - OverlayYRange, mid.y + OverlayYRange, false, true);
                }
            }

            SnapResult snap = SnapHelper.Last;
            if (snap.Snapped && (mode == ToolMode.Draw || draggingVertex || sideDragging))
            {
                Vector3 p = snap.Position;
                float rad = Mathf.Clamp(SnapHelper.WorldPerPixel(p) * 7f, 0.4f, 6f);
                if (snap.OnExtension && snap.HasDir)
                {
                    // A snap on the unlimited extension of an edge gets a rectangle like the drag handles.
                    Vector3 dir3 = new Vector3(snap.Dir.x, 0f, snap.Dir.y);
                    float wp = SnapHelper.WorldPerPixel(p);
                    overlay.DrawSegment(cameraInfo, new Color(0f, 0f, 0f, 0.75f), new Segment3(p - dir3 * (wp * 16f), p + dir3 * (wp * 16f)),
                        Mathf.Max(wp * 16f, 0.2f), 0f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                    overlay.DrawSegment(cameraInfo, new Color(1f, 0.5f, 0.05f, 1f), new Segment3(p - dir3 * (wp * 13f), p + dir3 * (wp * 13f)),
                        Mathf.Max(wp * 12f, 0.16f), 0f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                }
                else
                {
                    overlay.DrawCircle(cameraInfo, SnapColor(snap.Kind), p, rad * 2f, p.y - OverlayYRange, p.y + OverlayYRange, false, true);
                }
            }
        }

        /// <summary>Indicator colour for a kind of snap.</summary>
        private static Color SnapColor(SnapKind kind)
        {
            switch (kind)
            {
                case SnapKind.Close: return new Color(0.3f, 1f, 0.4f, 0.95f);
                case SnapKind.Vertex: return new Color(1f, 0.9f, 0.2f, 0.95f);
                case SnapKind.Edge: return new Color(0.3f, 0.9f, 1f, 0.95f);
                case SnapKind.Road: return new Color(1f, 0.6f, 0.15f, 0.95f);
                case SnapKind.Building: return new Color(0.5f, 1f, 0.5f, 0.95f);
                case SnapKind.Angle: return new Color(0.85f, 0.6f, 1f, 0.95f);
                case SnapKind.ZoningCenter: return new Color(1f, 0.45f, 0.75f, 0.95f);
                case SnapKind.ZoningCorner: return new Color(0.95f, 0.2f, 0.45f, 0.95f);
                case SnapKind.ZoningEdgeMid: return new Color(0.85f, 0.7f, 0.4f, 0.95f);
                default: return new Color(1f, 1f, 1f, 0.95f);
            }
        }

        /// <summary>The topmost fill under the mouse pointer (null when there is none); usable while the tool is inactive.</summary>
        public static FillRegion PickRegionAtMouse()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return null;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastInput input = new RaycastInput(ray, cam.farClipPlane);
            input.m_ignoreTerrain = false;
            input.m_ignoreNodeFlags = NetNode.Flags.All;
            input.m_ignoreSegmentFlags = NetSegment.Flags.All;
            input.m_ignoreBuildingFlags = Building.Flags.All;

            RaycastOutput output;
            if (!RayCast(input, out output))
                return null;

            Vector2 p = new Vector2(output.m_hitPos.x, output.m_hitPos.z);
            for (int i = RegionManager.Regions.Count - 1; i >= 0; i--)
            {
                FillRegion r = RegionManager.Regions[i];
                if (r.IsValid && PointInPolygon(p, r.GetOutline()))
                    return r;
            }
            return null;
        }

        /// <summary>Switches to Edit mode with the given fill selected.</summary>
        public void EditRegion(FillRegion region)
        {
            CurrentMode = ToolMode.Edit;
            selected = region;
        }

        /// <summary>Terrain point under the mouse.</summary>
        private bool TryRaycast(out Vector3 hit)
        {
            hit = Vector3.zero;
            Camera cam = Camera.main;
            if (cam == null)
                return false;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastInput input = new RaycastInput(ray, cam.farClipPlane);
            input.m_ignoreTerrain = false;
            input.m_ignoreNodeFlags = NetNode.Flags.All;
            input.m_ignoreSegmentFlags = NetSegment.Flags.All;
            input.m_ignoreBuildingFlags = Building.Flags.All;

            RaycastOutput output;
            if (RayCast(input, out output))
            {
                hit = output.m_hitPos;
                return true;
            }
            return false;
        }
    }
}
