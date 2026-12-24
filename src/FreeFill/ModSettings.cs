using ColossalFramework;

namespace FreeFill
{
    /// <summary>Persistent mod settings (stored in the game's settings file).</summary>
    public static class ModSettings
    {
        // Name of the settings file.
        private const string SettingsFile = "FreeFill";

        // Fills farther than this from the camera are not drawn (0 = unlimited). The V2 key replaces
        // the old 2000 m default, which made fills vanish too early.
        public static readonly SavedInt RenderDistance = new SavedInt("RenderDistanceV2", SettingsFile, 12000, true);

        // Maximum number of fills drawn per frame (0 = unlimited).
        public static readonly SavedInt MaxRenderCount = new SavedInt("MaxRenderCount", SettingsFile, 500, true);

        // Extra diagnostic log lines.
        public static readonly SavedBool DebugLogging = new SavedBool("DebugLogging", SettingsFile, false, true);

        // UI language (0 = follow the game).
        public static readonly SavedInt LanguageSetting = new SavedInt("Language", SettingsFile, 0, true);

        // Floating button position as a fraction of the screen.
        public static readonly SavedFloat ButtonNormX = new SavedFloat("ButtonNormX", SettingsFile, 0.92f, true);
        public static readonly SavedFloat ButtonNormY = new SavedFloat("ButtonNormY", SettingsFile, 0.55f, true);

        // Panel position in UI pixels (-1 = not placed yet; it then opens near the right edge).
        public static readonly SavedInt PanelX = new SavedInt("PanelX", SettingsFile, -1, true);
        public static readonly SavedInt PanelY = new SavedInt("PanelY", SettingsFile, -1, true);

        // Snapping toggles: straight lines (angles, own edges and extensions), curves (radii),
        // networks (pavement edges), buildings and other decals.
        public static readonly SavedBool SnapStraight = new SavedBool("SnapStraight", SettingsFile, true, true);
        public static readonly SavedBool SnapCurves = new SavedBool("SnapCurvesV2", SettingsFile, true, true);
        public static readonly SavedBool SnapNetworks = new SavedBool("SnapNetworks", SettingsFile, true, true);
        public static readonly SavedBool SnapBuildings = new SavedBool("SnapBuildings", SettingsFile, true, true);
        public static readonly SavedBool SnapDecals = new SavedBool("SnapDecals", SettingsFile, true, true);

        // Zoning cells: snap draft points to cell centres, cell corners and edge midpoints.
        public static readonly SavedBool SnapZoning = new SavedBool("SnapZoning", SettingsFile, true, true);

        // Guidelines: unlimited extensions of edges that new points snap to while the cursor stays near them.
        public static readonly SavedBool SnapGuides = new SavedBool("SnapGuides", SettingsFile, true, true);


        // Refuse to place fills outside the owned tiles (81 Tiles 2 and Network Anarchy are honoured).
        public static readonly SavedBool RespectOwnedTiles = new SavedBool("RespectOwnedTiles", SettingsFile, true, true);

        // Quality of curved edges: more means smoother curves.
        public static readonly SavedInt CurveSubdiv = new SavedInt("CurveSubdiv", SettingsFile, 4, true);

        // Whether the right pane (colour, scaling, spacing) of the panel is expanded.
        public static readonly SavedBool RightPaneOpen = new SavedBool("RightPaneOpen", SettingsFile, true, true);

        // Which dropdowns of the right pane are open.
        public static readonly SavedBool SectionColour = new SavedBool("SectionColour", SettingsFile, false, true);
        public static readonly SavedBool SectionScaling = new SavedBool("SectionScaling", SettingsFile, false, true);
        public static readonly SavedBool SectionGrid = new SavedBool("SectionGrid", SettingsFile, false, true);
        public static readonly SavedBool SectionSpacing = new SavedBool("SectionSpacing", SettingsFile, false, true);
        public static readonly SavedBool SectionDecor = new SavedBool("SectionDecor", SettingsFile, false, true);

        // Open the editor when a placed fill is clicked (tool inactive, or a click inside a fill while drawing).
        public static readonly SavedBool ClickToEdit = new SavedBool("ClickToEdit", SettingsFile, true, true);

        // Open the panel automatically when a decal is picked in the prop tool.
        public static readonly SavedBool AutoOpenOnDecal = new SavedBool("AutoOpenOnDecal", SettingsFile, false, true);

        // Select a fill right after drawing it (its settings can then be changed at once).
        public static readonly SavedBool SelectAfterDraw = new SavedBool("SelectAfterDraw", SettingsFile, true, true);

        // Keep the text typed into the search fields of the pickers when they are closed (decal and decoration pickers).
        public static readonly SavedBool RememberSearch = new SavedBool("RememberSearch", SettingsFile, true, true);

        // The last search texts (kept while the game runs).
        public static string LastDecalSearch = string.Empty;
        public static string LastDecorSearch = string.Empty;

        // The last tab of the decoration picker (0 = props, 1 = trees, 2 = networks).
        public static int LastDecorTab;

        static ModSettings()
        {
            EnsureRegistered();
        }

        // True once the settings file has been registered.
        private static bool registered;

        /// <summary>
        /// Registers the settings file with the game (retried on the next access when it fails).
        /// </summary>
        public static void EnsureRegistered()
        {
            if (registered)
                return;
            try
            {
                GameSettings.AddSettingsFile(new SettingsFile { fileName = SettingsFile });
                registered = true;
                Log.Message("settings file registered.");
            }
            catch (System.Exception e)
            {
                Log.Warning("failed to register settings file (will retry on access): " + e.Message);
            }
        }
    }
}
