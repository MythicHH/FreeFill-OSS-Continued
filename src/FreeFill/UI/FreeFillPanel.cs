using System;
using System.Globalization;
using ColossalFramework.UI;
using FreeFill.Data;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>
    /// The tool panel, built from the game's own UI components and sprites: modes and history, the
    /// snapping toggles, smart detection and override, the current decal, its distance and random
    /// spacing on the left; on the right two dropdowns that exclude each other: Colour (red, green,
    /// blue, alpha) and Scaling (X, Z and the overall scale).
    /// </summary>
    internal sealed class FreeFillPanel
    {
        public static FreeFillPanel Instance { get; private set; }

        private const float Pad = 8f;
        private const float IconSize = 36f;
        private const float GroupWidth = 252f;
        private const float LeftW = 2f * Pad + GroupWidth;
        private const float StripW = 26f;
        private const float RightX = LeftW + StripW + 4f;
        private const float OpenWidth = RightX + GroupWidth + Pad;
        private const float ClosedWidth = LeftW + StripW + Pad;
        private const float RowHeight = 26f;

        /// <summary>A slider with a value field and, optionally, a reset button.</summary>
        private sealed class SliderRow
        {
            public UISlider Slider;
            public UITextField Field;
            public IconButton Reset;
            public UILabel Label;

            // Whether the row can be used, and whether its value differs from the default (the reset button is only active then).
            public bool Enabled = true;
            public bool Changed = true;

            // Value last shown (NaN forces the text to be rewritten).
            public float Last = float.NaN;
            public bool LastAmb;

            // Value the slider was last set to by the panel itself (NaN = not set yet). An event with this
            // value did not come from the player.
            public float Shown = float.NaN;

            // Text format of the field, and the value of the row that changes the look (baking a tile
            // is slow), which is applied when the slider is released.
            public string Format = "0";
            public string Suffix = string.Empty;
            public float Mult = 1f;
            public Action<float> OnValue;
            public bool Debounce;
            public bool HasPending;
            public float Pending;
            public float PendingTime;
        }

        private UIPanel root;
        private bool refreshing;

        private IconButton drawBtn, editBtn, undoBtn, redoBtn, deleteBtn;
        private IconButton straightBtn, guidesBtn, curvesBtn, networksBtn, buildingsBtn, decalsBtn, zoningBtn;
        private IconButton smartBtn, overBtn;
        private IconButton paneArrow;
        private UIButton randomBar;
        private UIPanel paneStrip, paneContent;
        private UIDragHandle dragHandle;
        private IconButton closeBtn;

        // Collapsible sections of the right pane.
        private sealed class Section
        {
            public UIButton Header;
            public UITextureSprite Arrow;
            public UIPanel Body;
            public ColossalFramework.SavedBool Open;
            public string Title;
        }

        private readonly System.Collections.Generic.List<Section> sections = new System.Collections.Generic.List<Section>();
        // Decorations: which zone is shown, and the controls of the entries of that zone.
        private sealed class EntryUI
        {
            public int Index;
            public UIButton Pick;
            public ThumbView Thumb;
            public UILabel Label;
            public IconButton Remove;
            public SliderRow Gap, Mid, Jitter, Angle;
            public UIButton Invert;
            public bool ShownSet;
            public DecorKind ShownKind;
            public string ShownName;
        }

        private DecorZone decorZone = DecorZone.Edge;
        private UIPanel decorBody;
        private Section decorSection;
        private UIButton zoneEdgeBtn, zoneFillBtn;
        private readonly System.Collections.Generic.List<EntryUI> entryUIs = new System.Collections.Generic.List<EntryUI>();
        private int decorLayoutHash;
        private DecorBrowser decorBrowser;

        // Scrolling of the right pane.
        private float scrollY;
        private float contentHeight;
        private UIPanel scrollBar;
        private const float PaneMaxHeight = 520f;
        private const float HeaderHeight = 32f;

        private UIButton decalButton;
        private ThumbView decalThumb;
        private UILabel decalLabel;
        private string shownDecal;
        private Color32 decalDefault = new Color32(255, 255, 255, 255);

        private SliderRow distRow, spaceXRow, spaceZRow, randomRow, scaleRow, stretchXRow, stretchZRow, alphaRow;
        private SliderRow gridCountXRow, gridCountZRow, gridSizeXRow, gridSizeZRow;
        private readonly SliderRow[] colorRows = new SliderRow[3];
        private float leftBottom;
        private float rightBottom;

        // Angle read-out that follows the centre handle while rotating.
        private UILabel angleLabel;

        private DecalBrowser browser;

        public static void Create()
        {
            if (Instance != null)
                return;
            var panel = new FreeFillPanel();
            panel.Build();

            // The decoration controls are built now, not when the panel is first shown.
            panel.BuildDecorBody(FreeFillUI.CurrentStyle);
            Instance = panel;
        }

        public static void Destroy()
        {
            if (Instance != null)
            {
                Instance.Dispose();
                Instance = null;
            }
            UiAtlas.Clear();
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            UIView view = UIView.GetAView();
            root = view.AddUIComponent(typeof(UIPanel)) as UIPanel;
            root.name = "FreeFillPanel";
            root.atlas = UiAtlas.Game;
            root.backgroundSprite = "SubcategoriesPanel";
            root.size = new Vector2(OpenWidth, 430f);
            root.isVisible = false;

            // The drag handle is the first child, so everything else sits on top of it.
            UIDragHandle handle = root.AddUIComponent<UIDragHandle>();
            handle.size = new Vector2(OpenWidth, 36f);
            handle.relativePosition = Vector3.zero;
            handle.target = root;
            dragHandle = handle;

            UILabel title = AddLabel(root, FreeFillMod.ModName + " " + FreeFillMod.ModVersion, Pad + 2f, 10f, 0.8f);
            title.textColor = new Color32(255, 255, 255, 255);

            closeBtn = new IconButton(root, "close", L.Get("tt_close"), 28f, () => FreeFillTool.ToggleActive());
            closeBtn.Button.relativePosition = new Vector3(OpenWidth - Pad - 28f, 4f);

            float y = 40f;

            // Modes and history.
            UIPanel modes = AddGroup(Pad, y, IconSize + 16f);
            drawBtn = new IconButton(modes, "draw", L.Get("tt_draw"), IconSize, () => SetMode(FreeFillTool.ToolMode.Draw));
            editBtn = new IconButton(modes, "edit", L.Get("tt_edit"), IconSize, () => SetMode(FreeFillTool.ToolMode.Edit));
            undoBtn = new IconButton(modes, "undo", L.Get("btn_undo"), IconSize, () => UndoStack.Undo());
            redoBtn = new IconButton(modes, "redo", L.Get("btn_redo"), IconSize, () => UndoStack.Redo());
            deleteBtn = new IconButton(modes, "delete", L.Get("btn_delete_sel"), IconSize, OnDelete);
            FinishGroup(modes);
            y += modes.height + 6f;

            // Snapping: two rows, since a group only fits six icons.
            AddSectionLabel(L.Get("sec_snap"), Pad, y);
            y += 16f;
            UIPanel snap = AddGroup(Pad, y, IconSize + 16f);
            straightBtn = new IconButton(snap, "snap_straight", L.Get("tt_snap_straight"), IconSize, () => ToggleSnap(0));
            guidesBtn = new IconButton(snap, "snap_guides", L.Get("tt_guides"), IconSize, () => ToggleSnap(5));
            curvesBtn = new IconButton(snap, "snap_curves", L.Get("tt_snap_curves"), IconSize, () => ToggleSnap(1));
            networksBtn = new IconButton(snap, "snap_networks", L.Get("tt_snap_networks"), IconSize, () => ToggleSnap(2));
            FinishGroup(snap);
            y += snap.height + 6f;
            UIPanel snap2 = AddGroup(Pad, y, IconSize + 16f);
            buildingsBtn = new IconButton(snap2, "snap_buildings", L.Get("tt_snap_buildings"), IconSize, () => ToggleSnap(3));
            decalsBtn = new IconButton(snap2, "snap_fills", L.Get("tt_snap_decals"), IconSize, () => ToggleSnap(4));
            zoningBtn = new IconButton(snap2, "snap_zoning", L.Get("tt_snap_zoning"), IconSize, () => ToggleSnap(6));
            FinishGroup(snap2);
            y += snap2.height + 6f;

            // Fill options.
            AddSectionLabel(L.Get("sec_options"), Pad, y);
            y += 16f;
            UIPanel options = AddGroup(Pad, y, IconSize + 16f);
            smartBtn = new IconButton(options, "smart", L.Get("tt_smart"), IconSize, () => ToggleStyle(0));
            overBtn = new IconButton(options, "override", L.Get("tt_override"), IconSize, () => ToggleStyle(1));
            FinishGroup(options);
            y += options.height + 6f;

            // Decal.
            AddSectionLabel(L.Get("sec_decal"), Pad, y);
            y += 16f;
            UIPanel decal = AddGroup(Pad, y, IconSize + 16f);
            decal.autoLayout = false;
            decalButton = decal.AddUIComponent<UIButton>();
            decalButton.atlas = UiAtlas.Game;
            decalButton.size = new Vector2(IconSize, IconSize);
            decalButton.relativePosition = new Vector3(Pad, Pad);
            decalButton.normalBgSprite = "OptionBase";
            decalButton.hoveredBgSprite = "OptionBaseHovered";
            decalButton.pressedBgSprite = "OptionBasePressed";
            decalButton.tooltip = L.Get("tt_decal");
            decalButton.eventClick += (c, p) => OpenBrowser();
            decalThumb = new ThumbView(decalButton, new Vector2(IconSize - 4f, IconSize - 4f), new Vector2(2f, 2f));

            decalLabel = AddLabel(decal, string.Empty, Pad + IconSize + 8f, Pad + 11f, 0.8f);
            decalLabel.autoSize = false;
            decalLabel.size = new Vector2(GroupWidth - IconSize - 3f * Pad - 8f, 20f);
            decalLabel.textColor = new Color32(40, 44, 52, 255);
            y += decal.height + 6f;

            // Master distance: sets the X and Z spacing together; shows ~ when they differ.
            AddSectionLabel(L.Get("lbl_distance"), Pad, y);
            y += 16f;
            UIPanel distPanel = AddSliderPanel(root, Pad, y, RowHeight + 10f, GroupWidth);
            distRow = AddRow(distPanel, 5f, null, null, DecalSpacing.MinDistance, DecalSpacing.MaxDistance, DecalSpacing.Step, 0.1f,
                OnDistance, ParseDistance, () => OnDistance(1f), true);
            y += distPanel.height + 6f;
            leftBottom = y;

            // The right side is one tall pane that expands and collapses (remembered); a strip
            // along its left edge is the handle.
            paneStrip = root.AddUIComponent<UIPanel>();
            paneStrip.atlas = UiAtlas.Game;
            paneStrip.backgroundSprite = "GenericPanel";
            paneStrip.color = new Color32(150, 156, 166, 255);
            paneStrip.size = new Vector2(StripW, 100f);
            paneStrip.relativePosition = new Vector3(LeftW, 40f);
            paneStrip.tooltip = L.Get("tt_pane");
            paneStrip.eventClick += (c, p) => TogglePane();
            paneStrip.eventMouseEnter += (c, p) => paneStrip.color = new Color32(196, 202, 212, 255);
            paneStrip.eventMouseLeave += (c, p) => paneStrip.color = new Color32(150, 156, 166, 255);
            paneArrow = new IconButton(paneStrip, "arrow_left", string.Empty, 22f, () => { });
            paneArrow.Button.relativePosition = new Vector3(2f, 6f);
            paneArrow.Button.isInteractive = false;

            paneContent = root.AddUIComponent<UIPanel>();
            paneContent.size = new Vector2(GroupWidth, 400f);
            paneContent.relativePosition = new Vector3(RightX, 40f);
            paneContent.clipChildren = true;
            paneContent.eventMouseWheel += (c, p) =>
            {
                scrollY -= p.wheelDelta * 40f;
                LayoutSections();
                p.Use();
            };

            string[] letters = { "R", "G", "B" };
            Color32[] letterColors = { new Color32(205, 40, 40, 255), new Color32(30, 145, 50, 255), new Color32(40, 90, 220, 255) };
            Color32 red = new Color32(205, 40, 40, 255);
            Color32 blue = new Color32(40, 90, 220, 255);
            Color32 dark = new Color32(40, 44, 52, 255);

            // Colour.
            UIPanel colorBody = AddSection(L.Get("lbl_color"), ModSettings.SectionColour, 4f * RowHeight + 14f);
            for (int i = 0; i < 3; i++)
            {
                int channel = i;
                colorRows[i] = AddRow(colorBody, 7f + i * RowHeight, letters[i], letterColors[i], 0f, 255f, 1f, 1f,
                    v => OnChannel(channel, v), ParseNumber, () => ResetChannel(channel), false);
            }
            alphaRow = AddRow(colorBody, 7f + 3f * RowHeight, "A", new Color32(70, 70, 70, 255), 0f, 255f, 1f, 1f,
                OnAlpha, ParseNumber, () => OnAlpha(255f), true);

            // Scaling.
            UIPanel scaleBody = AddSection(L.Get("lbl_scaling"), ModSettings.SectionScaling, 3f * RowHeight + 14f);
            stretchXRow = AddRow(scaleBody, 7f, "X", red, 0.25f, 5f, 0.01f, 0.05f,
                v => OnStretch(0, v), ParsePercent, () => OnStretch(0, 1f), false);
            stretchZRow = AddRow(scaleBody, 7f + RowHeight, "Z", blue, 0.25f, 5f, 0.01f, 0.05f,
                v => OnStretch(1, v), ParsePercent, () => OnStretch(1, 1f), false);
            scaleRow = AddRow(scaleBody, 7f + 2f * RowHeight, L.Get("lbl_scale"), dark, 0.25f, 5f, 0.01f, 0.05f,
                OnScale, ParsePercent, () => OnScale(1f), false);

            // Grid: how many decals are drawn, and how big one decal is in metres.
            UIPanel gridBody = AddSection(L.Get("lbl_grid"), ModSettings.SectionGrid, 4f * RowHeight + 14f);
            gridCountXRow = AddRow(gridBody, 7f, L.Get("lbl_count_x"), dark, 0f, 200f, 1f, 1f,
                v => OnGridCount(0, v), ParseNumber, () => OnGridCount(0, 0f), false);
            gridCountZRow = AddRow(gridBody, 7f + RowHeight, L.Get("lbl_count_z"), dark, 0f, 200f, 1f, 1f,
                v => OnGridCount(1, v), ParseNumber, () => OnGridCount(1, 0f), false);
            gridSizeXRow = AddRow(gridBody, 7f + 2f * RowHeight, L.Get("lbl_size_x"), dark, 0.25f, 5f, 0.01f, 0.05f,
                v => OnStretch(0, v), t => ParseMetres(t, gridSizeXRow), () => OnStretch(0, 1f), false);
            gridSizeZRow = AddRow(gridBody, 7f + 3f * RowHeight, L.Get("lbl_size_z"), dark, 0.25f, 5f, 0.01f, 0.05f,
                v => OnStretch(1, v), t => ParseMetres(t, gridSizeZRow), () => OnStretch(1, 1f), false);

            // Distance (X and Z spacing, random placement).
            UIPanel spaceBody = AddSection(L.Get("lbl_distance"), ModSettings.SectionSpacing, 4f * RowHeight + 14f);
            spaceXRow = AddRow(spaceBody, 7f, "X", red, DecalSpacing.MinDistance, DecalSpacing.MaxDistance, DecalSpacing.Step, 0.1f,
                v => OnSpacing(0, v), ParseDistance, () => OnSpacing(0, 1f), true);
            spaceZRow = AddRow(spaceBody, 7f + RowHeight, "Z", blue, DecalSpacing.MinDistance, DecalSpacing.MaxDistance, DecalSpacing.Step, 0.1f,
                v => OnSpacing(1, v), ParseDistance, () => OnSpacing(1, 1f), true);
            randomBar = AddBarButton(spaceBody, L.Get("lbl_random_on"), L.Get("lbl_random_on"), 8f, 7f + 2f * RowHeight + 1f, GroupWidth - 16f, 24f, ToggleRandom);
            randomRow = AddRow(spaceBody, 7f + 3f * RowHeight, null, null, 0f, 1f, DecalSpacing.RandomStep, 0.05f,
                OnRandom, ParsePercent, () => OnRandom(0f), true);

            // Decorations along the edge and inside of the fill.
            decorSection = AddSectionFull(L.Get("lbl_decor"), ModSettings.SectionDecor, 80f);
            decorBody = decorSection.Body;

            LayoutSections();

            // Angle read-out that follows the centre handle while it is turned.
            angleLabel = view.AddUIComponent(typeof(UILabel)) as UILabel;
            angleLabel.isInteractive = false;
            angleLabel.textScale = 1.3f;
            angleLabel.textColor = new Color32(255, 255, 255, 255);
            angleLabel.atlas = UiAtlas.Game;
            angleLabel.backgroundSprite = "GenericPanel";
            angleLabel.color = new Color32(30, 30, 34, 215);
            angleLabel.padding = new RectOffset(8, 8, 4, 2);
            angleLabel.isVisible = false;

            ApplyOpen();
            PlaceRoot(view);
            root.eventPositionChanged += (c, p) => OnMoved();

            browser = new DecalBrowser(this);
            decorBrowser = new DecorBrowser(this);
        }

        /// <summary>A dropdown of the right pane: a header button that shows or hides its body.</summary>
        private Section AddSectionFull(string title, ColossalFramework.SavedBool open, float bodyHeight)
        {
            var sec = new Section();
            sec.Title = title;
            sec.Open = open;

            sec.Header = paneContent.AddUIComponent<UIButton>();
            sec.Header.atlas = UiAtlas.Game;
            sec.Header.size = new Vector2(GroupWidth, HeaderHeight);
            sec.Header.normalBgSprite = "ButtonMenu";
            sec.Header.hoveredBgSprite = "ButtonMenuHovered";
            sec.Header.pressedBgSprite = "ButtonMenuPressed";
            sec.Header.text = title;
            sec.Header.textScale = 0.8f;
            sec.Header.textHorizontalAlignment = UIHorizontalAlignment.Left;
            sec.Header.textVerticalAlignment = UIVerticalAlignment.Middle;
            sec.Header.textPadding = new RectOffset(10, 4, 0, 0);
            sec.Arrow = sec.Header.AddUIComponent<UITextureSprite>();
            sec.Arrow.isInteractive = false;
            sec.Arrow.size = new Vector2(22f, 22f);
            sec.Arrow.relativePosition = new Vector3(GroupWidth - 22f - 6f, (HeaderHeight - 22f) * 0.5f);
            sec.Header.eventClick += (c, p) =>
            {
                sec.Open.value = !sec.Open.value;
                LayoutSections();
            };

            sec.Body = AddSliderPanel(paneContent, 0f, 0f, bodyHeight, GroupWidth);
            sections.Add(sec);
            return sec;
        }

        private UIPanel AddSection(string title, ColossalFramework.SavedBool open, float bodyHeight)
        {
            return AddSectionFull(title, open, bodyHeight).Body;
        }

        /// <summary>Stacks the headers and the open bodies, scrolled, and sizes the panel to fit.</summary>
        private void LayoutSections()
        {
            float ry = 0f;
            for (int i = 0; i < sections.Count; i++)
            {
                ry += HeaderHeight + 2f;
                if (sections[i].Open.value)
                    ry += sections[i].Body.height + 4f;
            }
            contentHeight = ry;
            float view = Mathf.Min(contentHeight, PaneMaxHeight);
            scrollY = Mathf.Clamp(scrollY, 0f, Mathf.Max(0f, contentHeight - view));

            float y = -scrollY;
            for (int i = 0; i < sections.Count; i++)
            {
                Section sec = sections[i];
                sec.Header.relativePosition = new Vector3(0f, y);
                y += HeaderHeight + 2f;
                bool open = sec.Open.value;
                Texture2D tex = UiAtlas.Icon(open ? "arrow_down" : "arrow_right", IconState.Normal);
                if (tex != null)
                    sec.Arrow.texture = tex;
                sec.Body.isVisible = open;
                if (open)
                {
                    sec.Body.relativePosition = new Vector3(0f, y);
                    y += sec.Body.height + 4f;
                }
            }

            paneContent.height = view;
            rightBottom = 40f + view;

            if (scrollBar == null)
            {
                scrollBar = paneContent.AddUIComponent<UIPanel>();
                scrollBar.atlas = UiAtlas.Game;
                scrollBar.backgroundSprite = "GenericPanel";
                scrollBar.color = new Color32(110, 116, 126, 200);
                scrollBar.isInteractive = false;
                scrollBar.width = 4f;
            }
            bool scrollable = contentHeight > view + 0.5f;
            scrollBar.isVisible = scrollable;
            if (scrollable)
            {
                float barH = Mathf.Max(24f, view * view / contentHeight);
                float travel = view - barH;
                float t = scrollY / Mathf.Max(contentHeight - view, 1f);
                scrollBar.height = barH;
                scrollBar.relativePosition = new Vector3(GroupWidth - 5f, t * travel);
                scrollBar.BringToFront();
            }

            if (root != null && paneContent != null)
                ApplyOpen();
        }

        /// <summary>A full-width button used as a toggle (highlighted while on).</summary>
        private static UIButton AddBarButton(UIComponent parent, string text, string tooltip, float x, float y, float w, float h, Action onClick)
        {
            UIButton b = parent.AddUIComponent<UIButton>();
            b.atlas = UiAtlas.Game;
            b.size = new Vector2(w, h);
            b.relativePosition = new Vector3(x, y);
            b.normalBgSprite = "ButtonMenu";
            b.hoveredBgSprite = "ButtonMenuHovered";
            b.pressedBgSprite = "ButtonMenuPressed";
            b.focusedBgSprite = "ButtonMenu";
            b.text = text;
            b.textScale = 0.75f;
            b.tooltip = tooltip;
            b.playAudioEvents = true;
            b.eventClick += (c, p) => onClick();
            return b;
        }

        private static void SetBarActive(UIButton b, bool on)
        {
            string sprite = on ? "ButtonMenuFocused" : "ButtonMenu";
            if (b.normalBgSprite != sprite)
            {
                b.normalBgSprite = sprite;
                b.focusedBgSprite = sprite;
            }
        }

        private UIPanel AddGroup(float x, float y, float height)
        {
            UIPanel group = root.AddUIComponent<UIPanel>();
            group.atlas = UiAtlas.Game;
            group.backgroundSprite = "GenericPanel";
            group.color = new Color32(206, 206, 206, 255);
            group.size = new Vector2(GroupWidth, height);
            group.relativePosition = new Vector3(x, y);
            group.padding = new RectOffset(8, 8, 8, 8);
            group.autoLayoutPadding = new RectOffset(0, 4, 0, 0);
            group.autoLayoutDirection = LayoutDirection.Horizontal;
            return group;
        }

        private static void FinishGroup(UIPanel group)
        {
            group.autoLayout = true;
        }

        private UIPanel AddSliderPanel(UIComponent parent, float x, float y, float height, float width)
        {
            UIPanel panel = parent.AddUIComponent<UIPanel>();
            panel.atlas = UiAtlas.Game;
            panel.backgroundSprite = "GenericPanel";
            panel.color = new Color32(206, 206, 206, 255);
            panel.size = new Vector2(width, height);
            panel.relativePosition = new Vector3(x, y);
            return panel;
        }

        /// <summary>
        /// One row: an optional label on the left, a slider, a text field with the value and, when an
        /// action is given, a reset button.
        /// </summary>
        private SliderRow AddRow(UIPanel parent, float y, string label, Color32? labelColor, float min, float max, float step, float wheel,
            Action<float> onValue, Func<string, float?> parse, Action onReset, bool debounce)
        {
            var row = new SliderRow();
            row.OnValue = onValue;
            row.Debounce = debounce;
            float x = 8f;
            if (label != null)
            {
                UILabel l = AddLabel(parent, label, x, y + 4f, label.Length == 1 ? 0.95f : 0.75f);
                l.textColor = labelColor.HasValue ? labelColor.Value : new Color32(40, 44, 52, 255);
                x += label.Length == 1 ? 16f : 44f;
                row.Label = l;
            }
            bool withReset = onReset != null;
            float fieldWidth = 44f;
            float resetWidth = 24f;
            float sliderWidth = GroupWidth - x - 8f - fieldWidth - 4f - (withReset ? resetWidth + 4f : 0f);
            row.Slider = AddSlider(parent, x, y + 3f, sliderWidth, 18f, min, max, step);
            row.Slider.scrollWheelAmount = wheel;
            row.Slider.eventValueChanged += (c, v) =>
            {
                if (refreshing)
                    return;

                // The slider also reports its own value when it is resized, shown or moved by the layout.
                // Such an event is not a change by the player and must not apply a value (it would, for
                // example, make the master distance overwrite different X and Z spacings) or replace the "~".
                if (!float.IsNaN(row.Shown) && Mathf.Abs(v - row.Shown) < Mathf.Max(row.Slider.stepSize * 0.5f, 1e-5f))
                {
                    row.HasPending = false;
                    row.Last = float.NaN;
                    return;
                }
                if (row.Debounce)
                {
                    // Applied on release: baking a new tile at every step would stall the game.
                    row.Pending = v;
                    row.HasPending = true;
                    row.PendingTime = Time.unscaledTime;
                    if (!row.Field.hasFocus)
                        row.Field.text = (v * row.Mult).ToString(row.Format, CultureInfo.InvariantCulture) + row.Suffix;
                    return;
                }
                onValue(v);
            };

            row.Field = UiFactory.AddTextField(parent, x + sliderWidth + 4f, y + 2f, fieldWidth, 20f);
            row.Field.textScale = 0.7f;
            row.Field.padding = new RectOffset(4, 4, 5, 0);
            row.Field.horizontalAlignment = UIHorizontalAlignment.Center;
            Action commit = () =>
            {
                if (refreshing)
                    return;
                float? v = parse(row.Field.text);
                if (v.HasValue)
                {
                    row.HasPending = false;
                    onValue(Mathf.Clamp(v.Value, min, max));
                }
            };
            row.Field.eventTextSubmitted += (c, t) =>
            {
                commit();
                row.Field.Unfocus();
            };
            row.Field.eventLostFocus += (c, p) =>
            {
                commit();
                row.Last = float.NaN;
            };

            if (withReset)
            {
                row.Reset = new IconButton(parent, "reset", L.Get("tt_reset"), 22f, onReset);
                row.Reset.Button.relativePosition = new Vector3(GroupWidth - 8f - resetWidth + 1f, y + 2f);
            }
            return row;
        }

        private static UILabel AddLabel(UIComponent parent, string text, float x, float y, float scale)
        {
            UILabel label = parent.AddUIComponent<UILabel>();
            label.text = text;
            label.textScale = scale;
            label.isInteractive = false;
            label.relativePosition = new Vector3(x, y);
            return label;
        }

        private void AddSectionLabel(string text, float x, float y)
        {
            UILabel label = AddLabel(root, text, x + 2f, y, 0.75f);
            label.textColor = new Color32(185, 190, 198, 255);
        }

        private static UISlider AddSlider(UIComponent parent, float x, float y, float width, float height, float min, float max, float step)
        {
            UISlider slider = parent.AddUIComponent<UISlider>();
            slider.size = new Vector2(width, height);
            slider.relativePosition = new Vector3(x, y);

            UISlicedSprite bg = slider.AddUIComponent<UISlicedSprite>();
            bg.atlas = UiAtlas.Game;
            bg.spriteName = "BudgetSlider";
            bg.size = new Vector2(width, 9f);
            bg.relativePosition = new Vector3(0f, (height - 9f) * 0.5f);

            UISlicedSprite thumb = slider.AddUIComponent<UISlicedSprite>();
            thumb.atlas = UiAtlas.Game;
            thumb.spriteName = "SliderBudget";
            slider.thumbObject = thumb;

            slider.stepSize = step;
            slider.minValue = min;
            slider.maxValue = max;
            return slider;
        }

        private void PlaceRoot(UIView view)
        {
            Vector2 res = view.GetScreenResolution();
            float x = ModSettings.PanelX.value;
            float y = ModSettings.PanelY.value;
            if (x < 0f || y < 0f)
            {
                x = res.x - root.width - 14f;
                y = 110f;
            }
            root.absolutePosition = new Vector2(
                Mathf.Clamp(x, 0f, Mathf.Max(0f, res.x - root.width)),
                Mathf.Clamp(y, 0f, Mathf.Max(0f, res.y - 60f)));
        }

        // Keeps the panel on the screen and remembers where the player put it.
        private void OnMoved()
        {
            if (root == null)
                return;
            Vector2 res = UIView.GetAView().GetScreenResolution();
            Vector3 pos = root.absolutePosition;
            float x = Mathf.Clamp(pos.x, 0f, Mathf.Max(0f, res.x - root.width));
            float y = Mathf.Clamp(pos.y, 0f, Mathf.Max(0f, res.y - 60f));
            if (!Mathf.Approximately(x, pos.x) || !Mathf.Approximately(y, pos.y))
                root.absolutePosition = new Vector2(x, y);
            ModSettings.PanelX.value = Mathf.RoundToInt(x);
            ModSettings.PanelY.value = Mathf.RoundToInt(y);
        }

        private void Dispose()
        {
            if (browser != null)
                browser.Dispose();
            if (decorBrowser != null)
                decorBrowser.Dispose();
            if (angleLabel != null)
                UnityEngine.Object.Destroy(angleLabel.gameObject);
            if (root != null)
                UnityEngine.Object.Destroy(root.gameObject);
            root = null;
        }

        // ---------------------------------------------------------------- right pane

        private void TogglePane()
        {
            ModSettings.RightPaneOpen.value = !ModSettings.RightPaneOpen.value;
            ApplyOpen();
        }

        /// <summary>Expands or collapses the right pane and sizes the panel to match.</summary>
        private void ApplyOpen()
        {
            bool open = ModSettings.RightPaneOpen.value;
            float width = open ? OpenWidth : ClosedWidth;
            float height = Mathf.Max(leftBottom, rightBottom) + 2f;
            paneContent.isVisible = open;
            paneArrow.SetIcon(open ? "arrow_left" : "arrow_right");
            paneStrip.height = height - 40f - Pad;
            paneArrow.Button.relativePosition = new Vector3((paneStrip.width - 22f) * 0.5f, (paneStrip.height - 22f) * 0.5f);
            if (!Mathf.Approximately(root.width, width) || !Mathf.Approximately(root.height, height))
                root.size = new Vector2(width, height);
            dragHandle.size = new Vector2(width, 36f);
            closeBtn.Button.relativePosition = new Vector3(width - Pad - 28f, 4f);
        }

        private static void ToggleRandom()
        {
            DecalStyle s = FreeFillUI.CurrentStyle;
            s.RandomOn = !s.RandomOn;
            if (s.RandomOn && s.RandomSpread <= 0f)
                s.RandomSpread = 0.5f;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>Sets whether a row can be used and whether its value differs from the default (greys the slider and the reset button).</summary>
        private static void SetRowEnabled(SliderRow row, bool enabled, bool changed = true)
        {
            row.Enabled = enabled;
            row.Changed = changed;
            if (row.Slider.isEnabled != enabled)
            {
                row.Slider.isEnabled = enabled;
                row.Field.isEnabled = enabled;
            }
            float opacity = enabled ? 1f : 0.4f;
            if (!Mathf.Approximately(row.Slider.opacity, opacity))
            {
                row.Slider.opacity = opacity;
                row.Field.opacity = opacity;
                if (row.Label != null)
                    row.Label.opacity = opacity;
            }
            if (row.Reset != null)
                row.Reset.SetEnabled(enabled && changed);
        }

        // ---------------------------------------------------------------- state -> controls

        /// <summary>Brings every control in line with the tool, the settings and the current style (called every frame).</summary>
        public void Refresh()
        {
            if (root == null)
                return;

            bool visible = FreeFillTool.IsActive();
            if (root.isVisible != visible)
                root.isVisible = visible;
            if (!visible)
            {
                browser.Hide();
                decorBrowser.Hide();
                if (angleLabel != null && angleLabel.isVisible)
                    angleLabel.isVisible = false;
                return;
            }

            refreshing = true;
            try
            {
                FreeFillTool tool = FreeFillTool.Instance;
                FreeFillTool.ToolMode mode = tool != null ? tool.CurrentMode : FreeFillTool.ToolMode.Draw;
                DecalStyle s = FreeFillUI.CurrentStyle;

                drawBtn.SetActive(mode == FreeFillTool.ToolMode.Draw);
                editBtn.SetActive(mode == FreeFillTool.ToolMode.Edit);
                undoBtn.SetEnabled(UndoStack.CanUndo);
                redoBtn.SetEnabled(UndoStack.CanRedo);
                deleteBtn.SetEnabled(FreeFillUI.Selected != null);

                straightBtn.SetActive(ModSettings.SnapStraight.value);
                guidesBtn.SetActive(ModSettings.SnapGuides.value);
                curvesBtn.SetActive(ModSettings.SnapCurves.value);
                networksBtn.SetActive(ModSettings.SnapNetworks.value);
                buildingsBtn.SetActive(ModSettings.SnapBuildings.value);
                decalsBtn.SetActive(ModSettings.SnapDecals.value);
                zoningBtn.SetActive(ModSettings.SnapZoning.value);

                smartBtn.SetActive(s.SmartDetection);
                overBtn.SetActive(s.Override);

                string decalName = s.DecalName ?? string.Empty;
                if (decalName != shownDecal)
                {
                    shownDecal = decalName;
                    PropInfo prop = RegionManager.FindDecal(decalName);
                    decalDefault = prop != null ? (Color32)prop.m_color0 : new Color32(255, 255, 255, 255);
                    decalLabel.text = decalName.Length == 0 ? L.Get("no_decal") : DisplayName(decalName);
                    decalThumb.Show(prop);
                }

                FlushPending(distRow);
                FlushPending(spaceXRow);
                FlushPending(spaceZRow);
                FlushPending(randomRow);
                FlushPending(alphaRow);

                // The master slider shows ~ while X and Z differ; random spacing greys out the three
                // spacing sliders but keeps their values for when it is switched off again.
                bool differ = Mathf.Abs(s.Spacing - s.SpacingZ) > 0.001f;
                ShowRow(distRow, Mathf.Clamp(s.Spacing, DecalSpacing.MinDistance, DecalSpacing.MaxDistance), "0.00", "x", 1f, differ);
                ShowRow(spaceXRow, Mathf.Clamp(s.Spacing, DecalSpacing.MinDistance, DecalSpacing.MaxDistance), "0.00", "x", 1f);
                ShowRow(spaceZRow, Mathf.Clamp(s.SpacingZ, DecalSpacing.MinDistance, DecalSpacing.MaxDistance), "0.00", "x", 1f);
                ShowRow(randomRow, Mathf.Clamp01(s.RandomSpread), "0", "%", 100f);
                SetRowEnabled(distRow, !s.RandomOn, differ || !Mathf.Approximately(s.Spacing, 1f));
                SetRowEnabled(spaceXRow, !s.RandomOn, !Mathf.Approximately(s.Spacing, 1f));
                SetRowEnabled(spaceZRow, !s.RandomOn, !Mathf.Approximately(s.SpacingZ, 1f));
                SetRowEnabled(randomRow, s.RandomOn, s.RandomSpread > 0f);
                SetBarActive(randomBar, s.RandomOn);

                bool customColor = s.Color.HasValue;
                Color32 c = customColor ? s.Color.Value : decalDefault;
                ShowRow(colorRows[0], c.r, "0", string.Empty, 1f, !customColor);
                ShowRow(colorRows[1], c.g, "0", string.Empty, 1f, !customColor);
                ShowRow(colorRows[2], c.b, "0", string.Empty, 1f, !customColor);
                ShowRow(alphaRow, s.Alpha, "0", string.Empty, 1f, s.Alpha == 255);
                ShowRow(stretchXRow, Mathf.Clamp(s.Tiling.x, 0.25f, 5f), "0", "%", 100f);
                ShowRow(stretchZRow, Mathf.Clamp(s.Tiling.y, 0.25f, 5f), "0", "%", 100f);
                ShowRow(scaleRow, Mathf.Clamp(s.Scale, 0.25f, 5f), "0", "%", 100f);
                for (int ci = 0; ci < 3; ci++)
                    SetRowEnabled(colorRows[ci], true, customColor);
                SetRowEnabled(alphaRow, true, s.Alpha != 255);
                SetRowEnabled(stretchXRow, true, !Mathf.Approximately(s.Tiling.x, 1f));
                SetRowEnabled(stretchZRow, true, !Mathf.Approximately(s.Tiling.y, 1f));
                SetRowEnabled(scaleRow, true, !Mathf.Approximately(s.Scale, 1f));

                RefreshGrid(s);
                RefreshDecor(s);

                UpdateAngleLabel();
            }
            finally
            {
                refreshing = false;
            }
        }

        /// <summary>
        /// Sets a row's slider and its text. The text is only formatted when the value changed and is left
        /// alone while the player types in it.
        /// </summary>
        private static void ShowRow(SliderRow row, float value, string format, string suffix, float scale, bool ambiguous = false)
        {
            row.Format = format;
            row.Suffix = suffix;
            row.Mult = scale;
            if (row.Field.hasFocus || row.HasPending)
                return;
            if (!float.IsNaN(row.Last) && Mathf.Approximately(row.Last, value) && row.LastAmb == ambiguous)
                return;
            row.Last = value;
            row.LastAmb = ambiguous;
            row.Shown = value;
            if (!Mathf.Approximately(row.Slider.value, value))
                row.Slider.value = value;
            string text = ambiguous ? "~" : (value * scale).ToString(format, CultureInfo.InvariantCulture) + suffix;
            if (row.Field.text != text)
                row.Field.text = text;
        }

        /// <summary>Applies the value of a debounced slider once the mouse is released.</summary>
        private static void FlushPending(SliderRow row)
        {
            if (!row.HasPending || Input.GetMouseButton(0) || Time.unscaledTime - row.PendingTime < 0.05f)
                return;
            row.HasPending = false;
            row.Last = float.NaN;
            row.OnValue(row.Pending);
        }

        /// <summary>Shows the texture angle at the centre handle while the fill is being rotated.</summary>
        private void UpdateAngleLabel()
        {
            Vector3 centre;
            float angle;
            Camera cam = Camera.main;
            if (angleLabel == null || cam == null || !FreeFillTool.TryGetRotateReadout(out centre, out angle))
            {
                if (angleLabel != null && angleLabel.isVisible)
                    angleLabel.isVisible = false;
                return;
            }
            Vector3 sp = cam.WorldToScreenPoint(centre);
            if (sp.z <= 0f)
            {
                angleLabel.isVisible = false;
                return;
            }
            string text = Mathf.RoundToInt(angle).ToString(CultureInfo.InvariantCulture) + "\u00B0";
            if (angleLabel.text != text)
                angleLabel.text = text;
            Vector2 res = UIView.GetAView().GetScreenResolution();
            angleLabel.isVisible = true;
            angleLabel.absolutePosition = new Vector2(
                sp.x / Screen.width * res.x - angleLabel.width * 0.5f,
                (Screen.height - sp.y) / Screen.height * res.y - angleLabel.height * 0.5f);
            angleLabel.BringToFront();
        }

        // ---------------------------------------------------------------- controls -> state

        private static void SetMode(FreeFillTool.ToolMode mode)
        {
            FreeFillTool tool = FreeFillTool.Instance;
            if (tool != null)
                tool.CurrentMode = mode;
        }

        private static void OnDelete()
        {
            FreeFillTool tool = FreeFillTool.Instance;
            if (tool != null && FreeFillUI.Selected != null)
                tool.DeleteSelected();
        }

        private static void ToggleSnap(int which)
        {
            switch (which)
            {
                case 0:
                    ModSettings.SnapStraight.value = !ModSettings.SnapStraight.value;
                    break;
                case 1:
                    ModSettings.SnapCurves.value = !ModSettings.SnapCurves.value;
                    break;
                case 2:
                    ModSettings.SnapNetworks.value = !ModSettings.SnapNetworks.value;
                    break;
                case 3:
                    ModSettings.SnapBuildings.value = !ModSettings.SnapBuildings.value;
                    break;
                case 5:
                    ModSettings.SnapGuides.value = !ModSettings.SnapGuides.value;
                    break;
                case 6:
                    ModSettings.SnapZoning.value = !ModSettings.SnapZoning.value;
                    break;
                default:
                    ModSettings.SnapDecals.value = !ModSettings.SnapDecals.value;
                    break;
            }
            SnapHelper.SyncFromSettings();
        }

        private static void ToggleStyle(int which)
        {
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (which == 0)
                s.SmartDetection = !s.SmartDetection;
            else
                s.Override = !s.Override;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnScale(float value)
        {
            float v = Mathf.Round(Mathf.Clamp(value, 0.25f, 5f) * 100f) / 100f;
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (Mathf.Approximately(v, s.Scale))
                return;
            s.Scale = v;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnStretch(int axis, float value)
        {
            float v = Mathf.Round(Mathf.Clamp(value, 0.25f, 5f) * 100f) / 100f;
            DecalStyle s = FreeFillUI.CurrentStyle;
            Vector2 t = s.Tiling;
            if (axis == 0)
                t.x = v;
            else
                t.y = v;
            if (Mathf.Approximately(t.x, s.Tiling.x) && Mathf.Approximately(t.y, s.Tiling.y))
                return;
            s.Tiling = t;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnRandom(float value)
        {
            float v = DecalSpacing.QuantizeRandom(value);
            DecalStyle s = FreeFillUI.CurrentStyle;
            bool on = v > 0f;
            if (Mathf.Approximately(v, s.RandomSpread) && on == s.RandomOn)
                return;
            s.RandomSpread = v;
            s.RandomOn = on;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>Master distance: both spacings follow it.</summary>
        private static void OnDistance(float value)
        {
            float v = DecalSpacing.Quantize(value);
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (Mathf.Approximately(v, s.Spacing) && Mathf.Approximately(v, s.SpacingZ))
                return;
            s.Spacing = v;
            s.SpacingZ = v;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnSpacing(int axis, float value)
        {
            float v = DecalSpacing.Quantize(value);
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (axis == 0)
            {
                if (Mathf.Approximately(v, s.Spacing))
                    return;
                s.Spacing = v;
            }
            else
            {
                if (Mathf.Approximately(v, s.SpacingZ))
                    return;
                s.SpacingZ = v;
            }
            FreeFillUI.ApplyToSelected();
        }

        private static void OnAlpha(float value)
        {
            byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (a == s.Alpha)
                return;
            s.Alpha = a;
            FreeFillUI.ApplyToSelected();
        }

        private void OnChannel(int channel, float value)
        {
            DecalStyle s = FreeFillUI.CurrentStyle;
            Color32 c = s.Color.HasValue ? s.Color.Value : decalDefault;
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);
            if (channel == 0)
                c.r = b;
            else if (channel == 1)
                c.g = b;
            else
                c.b = b;
            SetColor(c);
        }

        private void ResetChannel(int channel)
        {
            if (!FreeFillUI.CurrentStyle.Color.HasValue)
                return;
            OnChannel(channel, channel == 0 ? decalDefault.r : channel == 1 ? decalDefault.g : decalDefault.b);
        }

        /// <summary>Applies a colour; a colour equal to the decal's own colour clears the custom colour.</summary>
        private void SetColor(Color32 c)
        {
            DecalStyle s = FreeFillUI.CurrentStyle;
            c.a = 255;
            Color32? next = (c.r == decalDefault.r && c.g == decalDefault.g && c.b == decalDefault.b) ? (Color32?)null : c;
            bool same = (!next.HasValue && !s.Color.HasValue)
                || (next.HasValue && s.Color.HasValue && next.Value.r == s.Color.Value.r && next.Value.g == s.Color.Value.g && next.Value.b == s.Color.Value.b);
            if (same)
                return;
            s.Color = next;
            FreeFillUI.ApplyToSelected();
        }

        // ---------------------------------------------------------------- decoration

        private static DecorEntry GetEntry(int index)
        {
            var list = FreeFillUI.CurrentStyle.Decors;
            return index >= 0 && index < list.Count ? list[index] : null;
        }

        /// <summary>Picks the prop, tree or network of a decoration entry.</summary>
        public void PickDecoration(int index, DecorKind kind, string name)
        {
            DecorEntry e = GetEntry(index);
            if (e == null)
                return;
            e.Kind = kind;
            e.Name = name;
            FreeFillUI.ApplyToSelected();
        }

        private void AddDecor()
        {
            var e = new DecorEntry();
            e.Zone = decorZone;
            e.Jitter = DefaultJitter(decorZone);
            FreeFillUI.CurrentStyle.Decors.Add(e);
            FreeFillUI.ApplyToSelected();
        }

        private static void RemoveDecor(int index)
        {
            var list = FreeFillUI.CurrentStyle.Decors;
            if (index < 0 || index >= list.Count)
                return;
            list.RemoveAt(index);
            FreeFillUI.ApplyToSelected();
        }

        private static void ToggleInvert(int index)
        {
            DecorEntry e = GetEntry(index);
            if (e == null)
                return;
            e.Invert = !e.Invert;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnDecorGap(int index, float value)
        {
            DecorEntry e = GetEntry(index);
            float v = Mathf.Round(Mathf.Clamp(value, 1f, 64f) * 2f) / 2f;
            if (e == null || Mathf.Approximately(v, e.Spacing))
                return;
            e.Spacing = v;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>Default jitter of a new entry: none along an edge, some inside a fill.</summary>
        public static float DefaultJitter(DecorZone zone)
        {
            return zone == DecorZone.Fill ? 0.5f : 0f;
        }

        // The offset of an edge decoration from the edge.
        private static void OnDecorMid(int index, float value)
        {
            DecorEntry e = GetEntry(index);
            float v = Mathf.Round(Mathf.Clamp(value, -10f, 10f) * 10f) / 10f;
            if (e == null || Mathf.Approximately(v, e.Offset))
                return;
            e.Offset = v;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnDecorJitter(int index, float value)
        {
            DecorEntry e = GetEntry(index);
            float v = Mathf.Round(Mathf.Clamp01(value) * 20f) / 20f;
            if (e == null || Mathf.Approximately(v, e.Jitter))
                return;
            e.Jitter = v;
            FreeFillUI.ApplyToSelected();
        }

        private static void OnDecorAngle(int index, float value)
        {
            DecorEntry e = GetEntry(index);
            float v = Mathf.Round(Mathf.Clamp(value, 0f, 360f) / 5f) * 5f;
            if (e == null || Mathf.Approximately(v, e.Rotation))
                return;
            e.Rotation = v;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>Hash of which entries (indices into the style's list) belong to the shown zone and which are networks; changes when the controls must be rebuilt.</summary>
        private int ZoneHash(DecalStyle s)
        {
            unchecked
            {
                int h = (int)decorZone + 1;
                for (int i = 0; i < s.Decors.Count; i++)
                {
                    if (s.Decors[i].Zone == decorZone)
                        h = h * 31 + i * 2 + (s.Decors[i].Kind == DecorKind.Network ? 1 : 0) + 7;
                }
                return h == 0 ? 1 : h;
            }
        }

        /// <summary>Builds the controls of the Decorations dropdown for the shown zone.</summary>
        private void BuildDecorBody(DecalStyle s)
        {
            var old = new System.Collections.Generic.List<UIComponent>(decorBody.components);
            for (int i = 0; i < old.Count; i++)
            {
                decorBody.RemoveUIComponent(old[i]);
                UnityEngine.Object.Destroy(old[i].gameObject);
            }
            entryUIs.Clear();
            decorBrowser.Hide();

            Color32 dark = new Color32(40, 44, 52, 255);
            float half = (GroupWidth - 16f) * 0.5f;

            // Edge | Fill: a dual button with a separator in the middle.
            zoneEdgeBtn = AddBarButton(decorBody, L.Get("zone_edge"), L.Get("tt_zone_edge"), 8f, 6f, half - 1f, 26f, () => SetZone(DecorZone.Edge));
            zoneFillBtn = AddBarButton(decorBody, L.Get("zone_fill"), L.Get("tt_zone_fill"), 8f + half + 1f, 6f, half - 1f, 26f, () => SetZone(DecorZone.Fill));
            UIPanel sep = decorBody.AddUIComponent<UIPanel>();
            sep.atlas = UiAtlas.Game;
            sep.backgroundSprite = "GenericPanel";
            sep.color = new Color32(60, 64, 72, 255);
            sep.isInteractive = false;
            sep.size = new Vector2(2f, 26f);
            sep.relativePosition = new Vector3(8f + half - 1f, 6f);

            float y = 38f;
            for (int i = 0; i < s.Decors.Count; i++)
            {
                if (s.Decors[i].Zone != decorZone)
                    continue;
                var ui = new EntryUI();
                ui.Index = i;
                int index = i;

                ui.Pick = decorBody.AddUIComponent<UIButton>();
                ui.Pick.atlas = UiAtlas.Game;
                ui.Pick.size = new Vector2(IconSize, IconSize);
                ui.Pick.relativePosition = new Vector3(8f, y + 4f);
                ui.Pick.normalBgSprite = "OptionBase";
                ui.Pick.hoveredBgSprite = "OptionBaseHovered";
                ui.Pick.pressedBgSprite = "OptionBasePressed";
                ui.Pick.tooltip = L.Get("tt_decor");
                ui.Pick.eventClick += (c, p) => decorBrowser.Toggle(index, decorZone);
                ui.Thumb = new ThumbView(ui.Pick, new Vector2(IconSize - 4f, IconSize - 4f), new Vector2(2f, 2f));

                ui.Label = AddLabel(decorBody, string.Empty, 8f + IconSize + 8f, y + 15f, 0.8f);
                ui.Label.autoSize = false;
                ui.Label.size = new Vector2(GroupWidth - IconSize - 2f * 8f - 8f - 30f, 20f);
                ui.Label.textColor = dark;

                ui.Remove = new IconButton(decorBody, "delete", L.Get("tt_decor_clear"), 22f, () => RemoveDecor(index));
                ui.Remove.Button.relativePosition = new Vector3(GroupWidth - 8f - 22f, y + 11f);

                ui.Gap = AddRow(decorBody, y + 44f, L.Get("lbl_decor_gap"), dark, 1f, 64f, 0.5f, 1f,
                    v => OnDecorGap(index, v), ParseNumber, () => OnDecorGap(index, 8f), true);
                float ry = y + 44f + RowHeight;
                if (decorZone == DecorZone.Edge)
                {
                    ui.Mid = AddRow(decorBody, ry, L.Get("lbl_decor_offset"), dark, -10f, 10f, 0.1f, 0.5f,
                        v => OnDecorMid(index, v), ParseNumber, () => OnDecorMid(index, 0f), true);
                    ry += RowHeight;
                }
                if (s.Decors[i].Kind != DecorKind.Network)
                {
                    ui.Jitter = AddRow(decorBody, ry, L.Get("lbl_decor_jitter"), dark, 0f, 1f, 0.05f, 0.05f,
                        v => OnDecorJitter(index, v), ParsePercent, () => OnDecorJitter(index, DefaultJitter(decorZone)), true);
                    ry += RowHeight;
                    ui.Angle = AddRow(decorBody, ry, L.Get("lbl_decor_angle"), dark, 0f, 360f, 5f, 15f,
                        v => OnDecorAngle(index, v), ParseNumber, () => OnDecorAngle(index, 0f), true);
                    ry += RowHeight;
                }
                else
                {
                    // Networks: a full-width toggle to draw them the other way round.
                    ui.Invert = AddBarButton(decorBody, L.Get("btn_invert"), L.Get("tt_invert"), 8f, ry + 2f, GroupWidth - 16f, 24f, () => ToggleInvert(index));
                    ry += RowHeight;
                }
                entryUIs.Add(ui);
                y = ry + 10f;
            }

            AddBarButton(decorBody, L.Get("btn_add_decor"), L.Get("btn_add_decor"), 8f, y, GroupWidth - 16f, 26f, AddDecor);
            decorBody.height = y + 26f + 10f;
            decorLayoutHash = ZoneHash(s);
            LayoutSections();
        }

        private void SetZone(DecorZone zone)
        {
            if (decorZone == zone)
                return;
            decorZone = zone;
            decorLayoutHash = 0;
            decorBrowser.Hide();
        }

        /// <summary>Brings the Decorations dropdown in line with the style (rebuilding it when entries or the zone changed).</summary>
        private void RefreshDecor(DecalStyle s)
        {
            if (decorLayoutHash != ZoneHash(s))
                BuildDecorBody(s);

            SetBarActive(zoneEdgeBtn, decorZone == DecorZone.Edge);
            SetBarActive(zoneFillBtn, decorZone == DecorZone.Fill);

            for (int i = 0; i < entryUIs.Count; i++)
            {
                EntryUI ui = entryUIs[i];
                DecorEntry e = GetEntry(ui.Index);
                if (e == null)
                    continue;
                FlushPending(ui.Gap);
                if (ui.Mid != null)
                    FlushPending(ui.Mid);
                if (ui.Jitter != null)
                {
                    FlushPending(ui.Jitter);
                    FlushPending(ui.Angle);
                }

                if (!ui.ShownSet || ui.ShownKind != e.Kind || ui.ShownName != e.Name)
                {
                    ui.ShownSet = true;
                    ui.ShownKind = e.Kind;
                    ui.ShownName = e.Name;
                    ui.Label.text = e.HasAsset ? DisplayName(e.Name) : L.Get("no_decor");
                    ui.Thumb.Show(DecorAssets.Find(e.Kind, e.Name));
                }

                bool has = e.HasAsset;
                ShowRow(ui.Gap, Mathf.Clamp(e.Spacing, 1f, 64f), "0.0", "m", 1f);
                if (ui.Mid != null)
                    ShowRow(ui.Mid, Mathf.Clamp(e.Offset, -10f, 10f), "0.0", "m", 1f);

                SetRowEnabled(ui.Gap, has, !Mathf.Approximately(e.Spacing, 8f));
                if (ui.Mid != null)
                    SetRowEnabled(ui.Mid, has, !Mathf.Approximately(e.Offset, 0f));
                if (ui.Invert != null)
                    SetBarActive(ui.Invert, e.Invert);
                if (ui.Jitter != null)
                {
                    ShowRow(ui.Jitter, Mathf.Clamp01(e.Jitter), "0", "%", 100f);
                    ShowRow(ui.Angle, Mathf.Clamp(e.Rotation, 0f, 360f), "0", "\u00B0", 1f);
                    SetRowEnabled(ui.Jitter, has, !Mathf.Approximately(e.Jitter, DefaultJitter(e.Zone)));
                    SetRowEnabled(ui.Angle, has && e.Kind != DecorKind.Tree, !Mathf.Approximately(e.Rotation, 0f));
                }
            }
        }

        // ---------------------------------------------------------------- grid

        private static void OnGridCount(int axis, float value)
        {
            int v = Mathf.Clamp(Mathf.RoundToInt(value), 0, 200);
            DecalStyle s = FreeFillUI.CurrentStyle;
            if (axis == 0 ? v == s.GridCountX : v == s.GridCountZ)
                return;
            if (axis == 0)
                s.GridCountX = v;
            else
                s.GridCountZ = v;
            FreeFillUI.ApplyToSelected();
        }

        /// <summary>Text typed into a size row (metres) as the stretch value of the slider (the size is native size x scale x stretch).</summary>
        private static float? ParseMetres(string text, SliderRow row)
        {
            float? metres = ParseNumber(text);
            if (!metres.HasValue || row == null || row.Mult <= 0f)
                return null;
            return metres.Value / row.Mult;
        }

        // The decal whose native size the size rows are based on.
        private string gridDecal;
        private Vector2 gridNative = Vector2.one;
        private bool gridHasDecal;

        private void RefreshGrid(DecalStyle s)
        {
            if (gridDecal != s.DecalName)
            {
                gridDecal = s.DecalName;
                gridHasDecal = RegionManager.NativeDecalSize(s, out gridNative);
            }

            // The slider holds the stretch; the field shows the size of one decal in metres.
            float scale = Mathf.Max(s.Scale, 0.01f);
            bool sizeUnchanged = Mathf.Approximately(s.Tiling.x, 1f) && Mathf.Approximately(s.Tiling.y, 1f) && Mathf.Approximately(s.Scale, 1f);
            ShowRow(gridCountXRow, s.GridCountX, "0", string.Empty, 1f, s.GridCountX == 0);
            ShowRow(gridCountZRow, s.GridCountZ, "0", string.Empty, 1f, s.GridCountZ == 0);
            ShowRow(gridSizeXRow, Mathf.Clamp(s.Tiling.x, 0.25f, 5f), "0.0", " m", gridNative.x * scale, sizeUnchanged);
            ShowRow(gridSizeZRow, Mathf.Clamp(s.Tiling.y, 0.25f, 5f), "0.0", " m", gridNative.y * scale, sizeUnchanged);
            SetRowEnabled(gridCountXRow, gridHasDecal, s.GridCountX != 0);
            SetRowEnabled(gridCountZRow, gridHasDecal, s.GridCountZ != 0);
            SetRowEnabled(gridSizeXRow, gridHasDecal, !sizeUnchanged);
            SetRowEnabled(gridSizeZRow, gridHasDecal, !sizeUnchanged);
        }

        // ---------------------------------------------------------------- text parsing

        private static float? ParseNumber(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsDigit(ch) || ch == '.' || ch == '-')
                    sb.Append(ch);
                else if (ch == ',')
                    sb.Append('.');
            }
            float v;
            if (float.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return null;
        }

        private static float? ParsePercent(string text)
        {
            float? v = ParseNumber(text);
            return v.HasValue ? (float?)(v.Value / 100f) : null;
        }

        private static float? ParseDistance(string text)
        {
            return ParseNumber(text);
        }

        // ---------------------------------------------------------------- pop-up

        private void OpenBrowser()
        {
            browser.Toggle();
        }

        /// <summary>Picks a decal: it becomes the current style (and the selected fill's style).</summary>
        public void PickDecal(string name)
        {
            DecalStyle s = FreeFillUI.CurrentStyle;
            s.DecalName = name;
            s.Color = null;
            FreeFillUI.ApplyToSelected();

            // Edit mode with nothing selected: a new decal means the player wants to create fills again.
            FreeFillTool tool = FreeFillTool.Instance;
            if (tool != null)
                tool.LeaveEditIfNothingSelected();
        }

        /// <summary>Opens a pop-up next to the panel (left of it when there is room, otherwise right).</summary>
        public void PlacePopup(UIPanel popup)
        {
            Vector2 res = UIView.GetAView().GetScreenResolution();
            Vector3 pos = root.absolutePosition;
            float x = pos.x - popup.width - 6f;
            if (x < 0f)
                x = pos.x + root.width + 6f;
            x = Mathf.Clamp(x, 0f, Mathf.Max(0f, res.x - popup.width));
            float y = Mathf.Clamp(pos.y, 0f, Mathf.Max(0f, res.y - popup.height));
            popup.absolutePosition = new Vector2(x, y);
        }

        /// <summary>Readable name for a decal asset (strips the workshop id prefix and technical suffixes).</summary>
        public static string DisplayName(string n)
        {
            if (string.IsNullOrEmpty(n))
                return string.Empty;
            int dot = n.IndexOf('.');
            if (dot > 0 && dot < n.Length - 1)
            {
                bool numeric = true;
                for (int i = 0; i < dot; i++)
                {
                    if (!char.IsDigit(n[i]))
                    {
                        numeric = false;
                        break;
                    }
                }
                if (numeric)
                    n = n.Substring(dot + 1);
            }
            if (n.EndsWith("_Data", StringComparison.Ordinal) && n.Length > 5)
                n = n.Substring(0, n.Length - 5);
            return n;
        }
    }
}
