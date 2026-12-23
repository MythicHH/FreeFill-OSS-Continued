## 0.28.2
- Snapping: networks that paint no gravel or ruined ground snap to the pavement edge again. The ruin-only snapping dropped such roads completely (no lines along the segment, no junction or dead-end corners); they now offer their pavement edge itself (offset 0), and smart corner fitting works on them too. Roads with a gravel strip are unchanged (the ruin edge, 1.5 m out).

## 0.29.0
- Grid section: how many decals are drawn along X and Z (Count X / Count Z; `~` = as many as fit) and the size of one decal in metres (Size X / Size Z; `~` while neither stretch nor scale was changed). The count cuts the fill to whole decals of the decal lattice in the texture's own axes, starting at the corner of the fill; the size shows and sets the stretch (size = native size x scale x stretch).
- Fills are selected after drawing (option "Select fills after drawing" in the pause menu, on by default). A new fill takes the root menu style, also when a fill is selected, so changes to the selected fill do not carry over to the next one.

## 0.28.1
- Merge repair: removed the duplicated `SnapHelper.RuinWidthFor` and the leftover `.rej` files; `OwnedAreas.cs` is the 0.26.2 version again (real 81 Tiles 2 and Network Anarchy options); CHANGES.md and THIRD-PARTY-NOTICES.md are complete again (no duplicate 0.28.0 entry).

## 0.28.0
- Network decorations now follow the Intersection Marking Tool: only decoration walls and fences (`DecorationWallAI`, no roads) are offered and drawn; the mesh scale uses the mesh length (`m_segmentLength`) and `m_halfWidth` (the previous scale used the piece length, which stretched the meshes wrongly: thin, overlapping and horizontal parts); every segment mesh that needs no flags is drawn (also the turned-around ones), with the surface or height maps they require, near pieces one by one (500 m) and far ones through the combined LOD batches up to the render distance; the side orientation is the one of the IMT (clockwise normal); the ground lift is gone.
- Ruin edge: it is only used for roads that paint gravel or ruined ground (`NetInfo.m_createGravel` / `m_createRuining`); the obstacles use the same offset curves as the snap lines (offset along the normal of the corner and end curves) so snap lines and cut-outs agree.
- THIRD-PARTY-NOTICES.md: the network rendering follows the IMT code.

## 0.27.0
- Snapping: all snapping to the road/pavement texture is gone; the only road lines are the outer edge of the ruin strip along roads, around road ends and at junction corners (smart detection and corner fitting use the ruin edge too). `RoadEdge`, the per-fill edge level, pavement chains and the road-level lookup were removed.
- Owned tiles: without 81 Tiles 2 the tile is looked up in the vanilla 5 x 5 grid (`GameAreaManager.IsUnlocked`); decorations use the same check as the tool (they had their own that ignored the option).
- Options sliders show their value to the right (child of the slider).
- The decoration picker remembers its tab with the search text.
- Networks can be inverted (full-width toggle).
- Side handles have a larger grab area.

## 0.26.2
- Owned tiles: Network Anarchy is read through its real switch (`NetworkAnarchy.NetworkAnarchy.Anarchy`) like 81 Tiles 2; the name guessing, instance lookups and the catch-all are gone. Network Anarchy added to THIRD-PARTY-NOTICES.md (MIT, Quboid).

## 0.26.1
- Owned tiles: the 81 Tiles 2 integration reads the real option (`GameAreaManagerPatches.CrossTheLine`, "build outside of owned tiles") instead of guessing names. 81 Tiles 2 added to THIRD-PARTY-NOTICES.md (MIT, algernon).

## 0.26.0
- The decal and decoration pickers remember their search text while the game runs (option "Remember searches", on by default, applies to both).
- Owned tiles: the toggles of 81 Tiles 2 and Network Anarchy are also read when they are stored as the game's SavedBool settings (most mods do), with a wider name match ("build outside / anywhere / unowned"). The names found are logged with debug logging on.
- "Auto-open on decal select" is off by default.
- Faster opening: the tool component and the decoration controls are created when the panel is built, `IsActive()` no longer looks up the component every call, and the per-frame string allocations of the decoration section are gone.

## 0.25.4
- Pause menu options: the render distance and max regions sliders show their exact value to the right of the slider.

## 0.25.3 (audit)
- Removed my own workarounds: the catch-all around `SnapHelper.Snap`, the catch-alls around decoration building and rendering (errors now surface through the per-region handler with a stack trace), and the reflection hack for the options layout (the shortened labels remain the fix for the clipping).
- Removed pointless try/catch around `Input.GetKey` (Ctrl/Shift).
- Network decorations use the render distance of the mod settings instead of a hard-coded 200 m.

## 0.25.2
- Build fixes: `CheckFlags` takes `NetSegment.Flags2` too; the options helper panel is found by reflection (no `UIHelper` type needed).

## 0.25.1
- Network decorations: mitred ribbon (neighbouring segments share their corner points, so no overlap or gap at the corners of a fill) and only the plain segment parts are drawn (`NetInfo.Segment.CheckFlags` with no flags): flag-dependent parts were the perpendicular rectangles at every joint.
- Pause menu options (not the in-game panel): checkbox labels wrap with their real height, controls have minimum heights and 10 px between them, so they no longer clip into each other.

## 0.25.0
- Guidelines (edge extensions, parallel/perpendicular guides) only capture the cursor within 5 px (0.25-2.5 m); the sticky range is 1.25x.
- A fill can have no decal: the decal browser has a "No decal" row at the top; only decorations are drawn then.
- The name is "FreeFill OSS Continued" in the content manager, panel title, UUI button, options and messages.
- Informational log lines only appear with "Debug logging" (off by default).
- Shorter option labels so they no longer overlap in the pause menu options.

## 0.24.2
- Random spacing off greys out the random amount slider.
- Prop and tree decorations are drawn as full meshes only, within the asset's LOD switch distance (and the mod render distance). Virtual instances in the game's LOD batches made some props throw `ArgumentNullException` in `PropInstance.RenderLod` every frame, made tree LODs flicker and disturbed other trees. The temporary change of `PropInfo.m_maxRenderDistance` is gone.
- Decals no longer vanish at low angles close to a large fill: pieces are drawn with a cube mesh copy with huge bounds (Unity culled by the bounds of the unit cube at the piece centre).
- New logo (assets/icon40.png, icon80.png).

## 0.24.1
- Network decorations: the end tangent of each rendered segment points along the travel direction (it was reversed, so every segment overshot its end and stuck out over the corners).

## 0.24.0
- Overlay lines (outline, guides, handles) are drawn within +-60 m of their height instead of +-5 m, so they no longer vanish where the terrain is bumpy.
- Prop and tree decorations use the render distance of the mod settings instead of the asset's own (restored after each draw).
- The decal is cut out under network decorations on the edge (centre line plus half the network width on both sides), so it no longer projects onto them.

## 0.23.0
- Bend dots: a click only starts a curve inside the drawn dot (my hit-test edit had made the nearest dot win from anywhere, which hijacked node creation and everything else).
- Network decorations: nodes on sharp corners, even divisions in between (curves followed by short segments), only segments rendered (no node pieces: no spikes or flicker), heights never below the ground between nodes.
- Edge decorations have a Jitter row (default 0; fill default 50 %); networks ignore it.
- Arrows: section headers have the arrow on the right, vertically centred; the right-column strip arrow is centred in the strip.
- Snapping: removed the road-surface line inside the pavement (invisible third line); the ruin edge of rounded road ends is offset along the true normal of the arc.

## 0.22.1
- Distance `~`: root cause fixed. Sliders report their own value when resized, shown or moved by the layout; the panel treated that as a change by the player, wrote a number over the `~` and (after release) applied the master value to both X and Z. Events carrying the value the panel itself set are now ignored (and cancel a pending change). The per-frame text check was removed again.

## Round 24 (0.22.0)
- Removed the fade and all its code. The Spacing dropdown is now called Distance.
- Decorations: any number of entries, in two zones (Edge | Fill, dual button). Fill entries are spread on a jittered grid inside the fill. New entries and entries without an asset have greyed-out sliders.
- Right pane scrolls (mouse wheel, scroll bar); dropdown headers are taller with a centred arrow; the random toggle is a full-width button; the pane strip highlights on hover; sliders grey out; reset buttons are only active when the value differs from the default; tooltips unified.
- Style changes made while a fill is selected only change that fill; the root menu (nothing selected) keeps the style for new fills (`FreeFillUI.DefaultStyle`).
- Snapping: guidelines only capture the cursor very close to them; no snap points where a road just continues into the next segment; snapping errors can no longer stop the tool (logged once as "snapping failed").
- Bend dots follow the on-screen length of their edge. Random spacing uses 10x10 copies, a faster lattice fade and mirroring in both directions. Distance slider shows ~ reliably.
- Decoration render errors no longer take the decal down.

## Round 23 (0.21.0)
- Smart detection follows the edge the fill was drawn from: starting on the ruin edge uses the ruin edge, on the pavement edge the pavement, on the road surface edge the road (new road-surface snap line inside the pavement). A shape that starts elsewhere takes the first road edge it snaps to. Obstacle cutting and corner fitting both use it; saved per fill.
- Decorations are no longer game objects: like IMT fillers, the placements are computed and the props/trees/networks are rendered every frame (nothing is created in the city, nothing to clean up, no ids in the savegame).

## Round 22 (0.20.0)
- Snapping: the outer edge of the brown ruined ground strip (1.5 m, `SnapHelper.RuinWidth`) along roads and round road ends is a snap target next to the pavement edge and the road end. Pavement fitting still uses the pavement only.
- Right pane: Colour, Scaling, Spacing and Decorations are independent dropdowns (state remembered).
- Decorations: props, trees or networks placed along the edge (browser with Props/Trees/Networks tabs and search; gap, offset, angle). They are real game objects, replaced after the shape is left alone for 0.7 s, removed with the fill (also on undo) and saved with the savegame (ids), not in recovery files.
- Fade: dithered dots (ordered Bayer pattern) beyond the edge, coloured from the decal downscaled once to 8x8; width slider.

## Round 21 (0.19.0)
- Right pane is one collapsible column (remembered): Colour, Scaling (X, Z, Scale) and Spacing (X, Z, random toggle + amount); master Distance shows "~" when X and Z differ, colour/alpha show "~" while untouched; random spacing greys out the spacing sliders but keeps their values.
- Distance steps 0.05, wheel 0.1. Master scale fixed (it was never applied). Undo/redo of style changes (merged per slider drag), sliders follow undo.
- Random spacing: best-candidate placement on a 6x6 tile with random flips (no visible grid).
- Four centre resize lines (resize only towards the clicked end). Bend dot moved away from the side handle. Backspace = Delete.
- Override no longer needs smart detection (it decides whether other fills are covered; smart detection routes around roads/buildings).
- Guidelines toggle (unlimited edge extensions for all fills, buildings and road ends, sticky while the cursor stays near, rectangle marker). Curve radius snap also looks at the edge's ends and middle. Snap toggles removed from the options page.
- Fills are no longer frustum-culled when the camera is close.
- Git: scripts/pack.fish, scripts/apply.fish, GIT-WORKFLOW.md; externals are submodules (not in the zip).

## Round 20 (0.18.0)
- Settings (pause menu > Options > FreeFill): render distance default 12000 m, slider up to 20000 m (new key, old 2000 m value ignored); new toggles for owned tiles (81 Tiles 2 / Network Anarchy aware, best-effort reflection, logged), line-end/unlimited-extension snapping; "English (US)" language (Color).
- Panel: horizontal layout; Colour (R, G, B, A) and Scaling (X, Z, Scale) dropdowns on the right, mutually exclusive; hint text removed; pencil icon for Edit; reset buttons on distance, random spacing, alpha, X, Z, scale; Override greyed out while smart detection is off.
- Distance step 0.1 % (wheel too); bake-affecting sliders apply on release. Scale up to 500 %. New random spacing (baked 4x4 jittered tile).
- Smart detection off = fill drawn exactly as placed (no routing, trimming, fitting or preview). Preview: no stray inner lines, refreshes on style/road changes; non-road networks (power lines, pipes) and duplicate obstacle polygons no longer cut fills.
- Centre handle: scales with the fill (18-90 px), must be clicked on the ring (rotate) or on the red/blue line (resize fill; Shift = stretch texture X/Z); side handles: Shift = stretch; wider orange handles; hidden when a vertex is close; angle read-out at the centre.
- Snapping: unlimited edge extensions with rectangle marker, road ends as points, inherited angles from snapped targets, any number of Ctrl angle lines, side drags test 5 points along the side, curve bend snaps to anything, right click in polygon mode removes the last point, closing/rectangle creation made robust, picking a decal in Edit mode with nothing selected returns to Draw.

## Round 19f (0.17.5)
- Routed preview: the drawn edges are computed once per refresh (hash of edge ends) instead of comparing every edge with every other edge each frame.
- Removed unused using directives.

## Round 19e (0.17.4)
- Network snapping, smart fitting and obstacle routing now follow the rounded end of a dead-end road (the same curve IMT builds between the two corners of a lone segment end) instead of a flat line across it. Respects the Snap networks toggle for snapping, and smart detection / override for fitting and routing.

## Round 19d (0.17.3) - full code pass
- Fix: automatic junction corner fitting (Override on) rejected exactly the corners it should fit (inverted side test); now accepted.
- Robustness: a fill whose build throws is retried after 5 s instead of every frame (log flood and stall); texture cache limits retuned (24 entries / 256 MB, aggressive eviction only over the limit); the rectangle is updated once per frame instead of several times.
- Removed dead code: click/commit diagnostics and road pass counters, outline growing (PolygonOffset), unused UI helpers, unused renderer fields, unused icon, unused FillRegion/RegionManager methods, mode-change stack trace logging.

## Round 19c (0.17.2)
- Performance/crash hardening: baked texture cache is now hard-limited (scrubbing alpha or distance no longer piles up hundreds of MB); obstacle data cached per 64 m cell; polygon pieces of other fills cached; fills outside the view are neither built nor drawn; rebuild log throttled; panel no longer formats strings every frame.

## Round 19b (0.17.1)
- Crash fix: building changes no longer rebuild every smart-detection fill (each fill now only watches the buildings around it, and only roads trigger a global rebuild); snapping no longer rescans the network every frame while the cursor is still; routed preview is throttled and skipped when unchanged; obstacle cutting has a fragment limit.

## Round 19 (0.17.0)
- **Draw**: one Draw mode. Click places polygon points, dragging from an empty start draws a rectangle (only after a 10 px drag, only for new fills). Shift = square, Ctrl = angle steps.
- **Snapping** is now a constraint solver: a position can lie on any number of lines and points at once (crossings of edges, an angle line meeting a wall...). Ctrl angle steps work in every case (polygon, vertex drag with both neighbours, rectangles). Toggles: straight lines, curves, networks, buildings, other decals.
- **Networks**: pavement edges (always the pavement), junction corners, dead-end caps, straight edges continue past their last corner. Targets lie 0.12 m inside the road, so snapped fills overlap the pavement and no gap shows.
- **Curves**: a bend takes the radius of a nearby curve (pavement corner, curved road edge, other fill); end points near that circle move onto it. Ctrl forces it. Alt is no longer used.
- **Smart detection** (replaces pavement fit): fits corners to pavements and, with Override off, routes the fill around roads and buildings (live preview while drawing). **Override textures** (default off) draws over everything underneath.
- **Alpha** replaces Solid (granular, baked in 5 % steps). Colour, alpha and size are in an expandable Appearance section with R/G/B/A labels, text inputs and a reset per row. Distance stays outside.
- Side handles are rectangles; the rotate handle is a large circle (ticks every 15 degrees, texture axes, angle readout in the panel). Side drag snaps by both end points.
- Deleting a fill returns to the previous mode; undoing everything clears the selection; Esc always closes FreeFill first (cancels a shape in progress first).
- Removed: templates, auto distance (the game does not expose the real visible size of a decal; the alpha guess was wrong for Manicured Grass), the 1x button, the rectangle button, tooltip descriptions.

# Changes in this revision

**Rendering / invisible decals**
- IMT render bundle path in the csproj was wrong, so it was never embedded (DLL ~100 KB). It now resolves to `externals/NodeMarkup/IMT/Resources/imt-win`. A correct build is > 1 MB.
- Shapes with more than 16 vertices (every curved shape) used the flat fallback mesh. They are now split into <= 16-point convex pieces of <= 48 m (`Geometry/PolygonSplitter.cs`), each drawn with the projected Filler material; the world-locked pattern joins seamlessly.
- Decal cube height now covers the terrain range under each piece (was a thin slab, cutting off hills).
- Fallback meshes and baked textures are no longer leaked every rebuild.

**Decal distance**
- Distance is baked into the tile texture at native decal size (gap above 1, overlap below 1), never by scaling. If a bake fails the decal stays at distance 1 instead of silently scaling. No `Shader.Find` dependency. Range 0.25-3, step 0.05.
- The old "overlap layers" (offset copies that spilled outside the shape) are gone.

**Snapping** (`Tool/SnapHelper.cs`): screen-space radius, vertex beats edge, curved roads followed, bridges/tunnels ignored, dragged vertex excluded, click first point to close, Ctrl = strict 15 degree steps, soft straight/perpendicular assist, visible snap indicator.

**Opening on decal pick**: state-based (re-opens every time, not only for a different decal), with retries.

**UI**: single compact panel (Shape / Decal / Distance / Size / Rotation / Snap / actions); decal browser and templates collapse away.

**Other fixes**: selecting a region loads its style into the panel; map clicks work while a text box is focused; Backspace no longer deletes a region; harmony patches are non-fatal; undo/redo release render data; render-distance culling math.

## Round 2
- Rendering: per-piece property block is cleared and fully re-set (IMT's exact sequence); a baked distance tile that comes out (almost) empty is rejected so a decal can never vanish because of it; every region build logs one line (`region built: ... source=...`) and the renderer logs `decal renderer ready (source=...)`.
- Snapping: pick radius 22 px (1-48 m); roads are judged against the terrain under each sample (long sloped roads were skipped as a whole before - this was the "only works up to a certain distance" bug); building half-extent is cells x 4 m (it was halved, so corners sat near the middle); a click now lands exactly where the indicator shows.
- New: separate snap toggles Points / Decals / Roads / Bldgs / Angle. "Decals" snaps to other decals' corners and sides and also continues their straight sides past the corner.
- Cursor dot is always shown while the tool is open (ring colour = what it is snapped to).

## Round 3 (invisible decals)
- `DecalData.BuildPiece`: back to IMT's exact cube convention (centre = middle of vertex heights, `size.y = max(range*2, 1)`); terrain samples only widen the range when plausible (within 60 m of the vertex heights), removing the +6 m margin.
- Colour is set with `SetVector` like IMT.
- Diagnostics: the `region built` line and a one-time `first draw:` line now log material/shader name, shader support, mesh bounds, texture sizes/null flags, colour, repeat, and per-piece position/size/vertex+terrain heights.
- `DecalSpacing`: logs a `baked distance tile` line (native/motif/tile size, ACI alpha channel, visible %) on every successful bake.
- `DecalData.Describe`: repeat now logged with 4 decimals (Vector2.ToString hid it as 0.1) plus angle.

## Round 4 (0.12.1)
- Diagnostics: `region built:` / `first draw:` now log `period=` (tile period relative to native). Version bumped to 0.12.1 so a stale DLL is visible in the log (`v0.12.1 loading extension created`).
- Finding: a log at d = 0.55-0.75 showed `repeat=0.0625` (identical to d = 1.00) although the tile was baked; the source applies `periodScale`, so the tested DLL was stale or older than this source.

## Round 5 (0.12.2)
- Verified in game (screenshots + logs): spacing = pitch only, size constant (d=1.30 -> squares 0.77 of pitch, d=0.70 -> pitch 0.54x of 1.30).
- Open: gaps at d>1 render as solid dark green instead of transparent. Added a one-shot `bake probe` log line (native channel min/max/avg of main + ACI, gap pixel values) to see which channel the Marking shader treats as coverage.

## Round 6 (0.12.3)
- Probe showed natives have A=255 in both diffuse and ACI everywhere (transparency = ACI R only). Gap texels of baked tiles were A=0 in both, which no native has, and rendered as opaque dark pad colour. Gaps now are R=0, A=255 (G/B from the most transparent native texel), diffuse alpha 255 when an ACI map exists.

## Round 7 (0.12.4)
- Game test of 0.12.3: MC Decal Grass 01 gaps are transparent (fixed); Manicured Grass (ACI G=0 everywhere, R min 64) still has opaque dark gaps. Difference vs MC: ACI G (255 in MC).
- Default gap ACI is now R=0, G=255, B=0, A=255 for alpha-map decals. Experiment file `padmode.txt` next to FreeFill.dll (integer 0-7: +1 G=255 else copied from the most transparent native texel, +2 ACI A=0, +4 diffuse A=0; default 1). The mask is part of the bake cache key and is logged (`padmask=`).

## Round 8 (0.12.5)
- padmask 1 (G=255) did not fix Manicured Grass gaps either. New `padmode.txt` value 8 (or 9..15) bakes a 4x4 test-pattern tile (ACI rows x diffuse columns) so one screenshot shows which texel combinations the Marking shader treats as transparent.

## Round 9 (0.12.6)
- `padmode.txt` was not picked up in game, so the gap options are now a "Gap debug" toggle row in the panel under Distance (G255 / ACI-A0 / Diff-A0 / TEST). Applies to the selected region; the mask is part of the bake key.

## Round 10 (0.12.7)
- Test pattern 0.12.5/6 result: with ACI (0,0,0,255), (0,255,0,255), (0,0,0,0) all drawing solid, the only transparent cell is the one with ACI R=255 -> the Marking shader treats ACI R as TRANSPARENCY (inverted), diffuse alpha is ignored. All earlier gap texels had R=0 = solid.
- `EffectiveAlpha` for alpha-in-R maps is now 255-R; gap texels get R=255; the overlap composite stores R = 255-alpha.
- TEST pattern v2: self-identifying (hue = ACI R level, brightness = ACI G/A variant).

## Round 11 (0.12.8)
- Confirmed in game: gaps at d > 1 are transparent (ACI R is transparency, 255 = see-through). Debug scaffolding (panel "Gap debug" row, test pattern, bake probe log, padmode.txt) removed; the verified gap texel (R=255, G=255, B=0, A=255) is a constant.

## Round 12 (0.13.0)
- **Per-edge curves (C)**: the global "Curved (C)" toggle is gone. Every polygon edge can be curved on its own (`FillRegion.Handles`, quadratic Bezier per edge, null = straight). Drawing: click-drag right after placing a point bends the edge just drawn (the dragged point is where the curve passes). Edit mode: orange dot in the middle of a curved edge = drag to reshape, right-click = straighten; Shift+drag on any edge bends it; inserting a node on a curved edge splits the curve and keeps its shape. Handles are saved (`<H e= x= y= z=/>`), undo/redo covers them, old saves with the whole-polygon smoothing are converted to plain vertices on load. Snapping/picking/overlay use `GetOutline()` (curved edges are snapped along the curve).
- **Rectangle (E)**: all four corners snap. The far corner snaps in 2D; if it finds nothing, the two side corners each snap along their own axis. The rectangle is aligned to the edge the first corner snapped to (building wall, road edge, decal side) - toggle "Align to edge" in the panel. Snapped corners are highlighted. Ctrl = square.
- **Road snapping (B)**: elevation is now judged against the final terrain (`SampleDetailHeight`) instead of the raw terrain, which rejected roads in cuts/embankments; wider tolerance; denser sampling (4 m). Every click logs `click snap: ... roads: setting=.. segsExamined=.. near=.. edgesOffered=.. samplesRejected(elevation)=.. rel=[min,max]` so a failure can be diagnosed from the log.
- **Sliver (F)**: when a new point snaps onto a road edge and the previous point is < 0.75 m off that road edge line (e.g. a building corner beside the kerb), the previous point is moved onto the line so the side is flush (`road flush:` log). Every committed region logs its vertices with distance to the nearest road edge and to the 48 m grid (`region committed:`), to prove or exclude the other hypotheses.
- **Mode buttons (D)**: mode changes from the panel are applied in the next `Update` (never mid IMGUI pass), the panel samples the mode on Layout only (Layout/Repaint stay identical), and a press that started on the panel is never treated as a map click. Logs: `panel: mode button -> X` and `mode A -> B (from Caller)`.
- **Auto distance (A)**: analysis at 128 px with a threshold relative to the most opaque texel, stray texels ignored; logs `auto distance 'name' -> x (channel, tex size, maxAlpha, thr, bbox, covered, extent)`. The "Auto" button forces a fresh analysis.

## Round 13 (0.13.1)
- **Mode buttons (D) - real cause found**: `GUILayout.Toggle` returns the value it was given on every non-click event, so the button that is already "on" reported true on every pass. Because the three buttons were checked in order, the stale "on" button of a LATER position overrode a click on an earlier one (e.g. Rectangle -> Polygon, Edit -> anything) and the mode snapped straight back. The log spam in 0.13.0 was the same effect. Now only an off -> on change counts (`ModeButton`).
- **Terrain following**: the raw heightmap sampler returned ~7478 m in the field (`terrValid=False`), so the decal cube never followed the terrain and only a ~1 m slab around the vertex height was drawn. Pieces now sample the final terrain (`SampleDetailHeight`, 4 m grid) first, the raw sampler second, each accepted only if plausible; cube height has +2 m margin. Log: `terrain probe: raw=[..] detail=[..] vert=[..] using=..` (first 8 pieces).

## Round 14 (0.13.2)
- **Mode buttons, rebuilt**: the three mode buttons are now plain `GUILayout.Button`s (true only on a real click) with an "active" style (`PanelSkin.ButtonOn`, same metrics as `Button`), and a click switches the tool mode immediately and unconditionally (the setter ignores the already-active mode). The deferred-apply mechanism and the Toggle logic are gone. The panel title now shows the version (`FreeFill 0.13.2`) so a stale DLL is obvious. Each click logs `panel: click X (panel shows Y, tool is Z)`; each real change logs `mode A -> B (from Caller)`.

## Round 15 (0.14.0)
- **Solid decals (hide the ground)**: native decals are partly see-through (ACI R 64..255), so the terrain showed through. New style option "Solid (hide ground)" (default on, also for old saves): a full-bleed decal becomes fully opaque, a decal with transparent margins keeps its margins/soft edge but its translucent interior becomes solid. Implemented in the baked tile (`DecalSpacing.MakeSolid`), cache key includes the flag, works at distance 1.00 too. Saved as `solid` on the style; toggle in the panel (applies to the selected region).
- **Edge overlap**: slider 0..0.6 m (default 0.10 m, `DecalStyle.EdgeGrow`, saved). The fill outline is grown outward by this amount (`Geometry/PolygonOffset.cs`, mitred, limited to 2x) before it is split and drawn, to close the hairline of ground visible between a fill and the pavement or a neighbouring fill. Snapping still uses the exact, un-grown outline.
- **Pavement-edge snapping**: road edges are no longer "centre line +- half width". Each segment's edges are the Béziers between the corner points the game itself renders (`NetSegment.CalculateCorner`, paired by side), and the rounded pavement corners at junctions are built between neighbouring segments of each node (corners facing the gap, tangents towards the node, like IMT's contour). Road snaps (Edge kind) therefore follow trimmed segment ends and curved kerb corners.
- **Rectangle follows the camera**: the default rectangle axis is the camera's right vector on the ground (screen-aligned); a first corner snapped to a wall / road edge / decal side still aligns to it ("Align to edge"), with the sign chosen to stay close to the view.
- **Curves are discoverable**: Edit mode shows a dot in the middle of EVERY edge (dim = straight, orange = curved); drag it to bend, right-click an orange dot to straighten. Panel shows a one-line tip for Polygon and Edit mode. (Drawing: click-drag right after placing a point.)

## Round 16 (0.15.0)
- **Tighter network snapping**: road edges are captured only within 60 % of the normal pick radius (`SnapHelper.RoadCaptureScale`), and still use the exact pavement-edge curves.
- **Side handles**: in Edit mode every edge has a cyan handle next to its bend dot; dragging it moves the whole side along its normal, so rectangles stay rectangular (curved sides move with it). The side snaps to nearby targets and the change is one undo step.
- **Curve snapping**: while bending an edge (drawing or editing), holding Alt snaps the bend point to the usual targets; the "Curves" toggle in the panel does the same without Alt (useful where the window manager grabs Alt).
- **Rectangles are predicted, not tied to the camera or the map**: the orientation comes from the closest wall, road edge or fill side around the first corner (then the far corner, then a wider search, then the last rectangle's orientation). Every corner snaps, the far corner also lines up with nearby vertices, and rectangles with a diagonal over 100 m stay completely free. Toggle: "Smart orientation".
- **Rotate handle**: the Rotation slider is gone; a purple handle in the centre of the selected fill rotates the texture (the small dot shows its direction, Ctrl = 15 degree steps).
- **Respect other fills**: a fill is trimmed wherever an earlier fill already covers the ground (convex-piece subtraction in `ConvexOps`), unless the new fill has "Override other fills" on, in which case it wins and the others are trimmed instead. Neighbours are rebuilt automatically when a fill is added, removed or edited.
- **Pavement fit** replaces the edge overlap slider: outline corners within 1.2 m of a pavement edge are attracted to it, the outline grows 0.1 m over the edge, and every fitted fill is rebuilt when the road network changes (checked once a second, at most 8 rebuilds per frame). Hidden in Rectangle mode; rectangles are created without it.
- **Pavement choice respected**: the "Pavement" snapping toggle switches road snapping between the pavement outer edge (with the rounded junction corners) and the kerb line (asphalt edge); with it off there is no pavement fit and no junction corner snapping.
- **Favourites removed** completely (decal and template favourites, the filter, the star buttons, the settings and the store). Lists are sorted by name. Templates themselves stay.
- **Comments**: all comments in the source were removed and rewritten in English.
- Templates now carry the solid, pavement fit and override options too.

## Round 17 (0.15.1)
- **Click to edit**: a plain click (not a drag, not over the UI) on a placed fill while the default tool is active switches the tool on in Edit mode with that fill selected. While drawing, a click inside an existing fill away from any snap target (and with nothing being drawn) does the same; hold Shift to draw there anyway. Option "Open editing when a fill is clicked" (options page and panel, default on).
- **Automatic pavement corner**: with Pavement fit on, a polygon corner that is the square corner of a block next to a rounded junction corner is replaced by the samples of the real kerb curve (the edges must run towards the two ends of the arc, the corner must be on the block side of the arc, within 4 m of it). Other corners near a pavement edge are still attracted to it. Rectangles do not use pavement fit. Turned off by the "Pavement" snap toggle.

## Round 18 (0.16.0)
- **UI rewritten with the game's own UI** (same approach as Network Anarchy): the IMGUI panel, its skin and the text lists are gone. The panel is now a draggable game-styled panel (SubcategoriesPanel / GenericPanel / OptionBase sprites, game sliders and text fields) made of icon buttons with tooltips:
  - Row 1: Polygon, Rectangle, Edit | Undo, Redo, Delete selected.
  - Snapping: points, fills, roads, pavement, buildings, angle.
  - Options: solid, override, pavement fit, smart orientation (rectangles), snap curves, custom colour.
  - Decal: thumbnail button opens a searchable thumbnail list; the folder button opens the templates pop-up (click = load, star = default for new fills, bin = delete with a second click, name field + Save).
  - Size and Distance sliders (Distance has Auto and 1.00 shortcuts), red/green/blue sliders for the custom colour, and a short hint for the current mode.
  - Buttons that do not apply to the current mode are greyed out instead of hidden (pavement fit in Rectangle mode, smart orientation outside it), so the layout never jumps.
- The panel position is saved; map clicks over any game UI are ignored by the tool (`UIView.IsInsideUI`), and typing in a text field no longer triggers tool hotkeys (`UIView.HasInputFocus`). The HasInputFocus Harmony patch is removed.
- Icons are generated white glyphs embedded as resources (`Icons/*.png`) and tinted at runtime.
