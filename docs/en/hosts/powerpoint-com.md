# PowerPoint COM add-in (Windows)

> German: [../../de/hosts/powerpoint-com.md](../../de/hosts/powerpoint-com.md)

## Architecture

- `hosts/powerpoint-com/InventaSketch.AddIn` – .NET Framework 4.8 class library, AnyCPU, COM-visible entry class
  `InventaSketch.AddIn.Connect` (`IDTExtensibility2`, `IRibbonExtensibility`). Office interop types come from NuGet and
  are embedded, so the project builds with `dotnet build` and no interop assemblies ship.
- The engine (`InventaSketch.Engine` + modules, netstandard2.0) runs in-process. Library items are created with the
  engine, lowered by `DrawPlanBuilder` with `DrawCapabilities.Full` and written by `ComRenderer` as native shapes:
  `AddShape` (rectangle, rounded rectangle, oval, triangle, diamond), `AddLine` with dash styles and native arrowheads,
  `BuildFreeform` for polylines and Bézier paths, `AddTextbox`, grouping via `Shapes.Range(...).Group()`.
- Each inserted unit is a group (or single shape) named `ISK:<type>:<id>` with tags `ISK_ID`, `ISK_TYPE` and
  `ISK_MODEL` (compressed model payload, ADR-0006). One undo step per insertion (`StartNewUndoEntry`).
- Exchange with LibreOffice (`OnSlide/DocumentMirror`): before saving, every unit's model is mirrored into the custom
  document properties `ISK_MODEL_<id>` (chunks of up to 255 characters, with suffixes `_1`, `_2` …) and its drawn bounds into
  `ISK_BOUNDS_<id>` (LibreOffice format, points); mirrors of deleted units are removed. After opening, shapes named
  `ISK:<type>:<id>` without tags but with a mirrored model (drawn by LibreOffice) get their tags back and are units
  again; the presentation's saved state is kept. Verified 2026-11-20 in both directions with PowerPoint 16 and
  LibreOffice 26.8 (.pptx).
- Ribbon tab **InventaSketch**, generated from the module library: a tools group (Editor, Snap and Context bar
  toggles stored in `%LOCALAPPDATA%\InventaSketch\settings.json`, black-and-white, info), then one group per module
  (basic shapes, annotation, figures, mechanics, kinematics, electrical, machines, automotive, architecture, diagrams)
  with one thumbnail gallery per library category (6 columns, name in the
  tooltip; groups with many categories show icons only so the tab fits on laptop screens). New modules appear without
  ribbon changes. Thumbnails are rendered with GDI+ from the engine primitives and follow the Office theme.
- Floating bar and pie menu show abstract line pictograms (`IconIds`, drawn by `OnSlide/IconPainter`) for views,
  mirror, rotate, duplicate, delete, type and label menus — deliberately not renders of the concrete element; the bar shows a tooltip for the hovered button. Rendering tests
  (`tests/InventaSketch.AddIn.Tests`, Windows) write light and dark PNGs of bar and pie menu for visual review. UI language follows the Office UI language (German if
  the LCID is German, otherwise English).
- Automation object for scripts and tests: `Application.COMAddIns("InventaSketch.AddIn.Connect").Object` with
  `Insert(itemId)`, `Place(itemId)`, `Editor(visible)`, `Command(commandId)`, `LibraryItems()`, `Version()`.
  `Command` runs a bar or pie command on the selected unit (`dup`, `rot90`, `view:<id>`, `act:<action>`, `anim`).
- **Animate as slides** (pie menu of mechanisms, `ObjectType.AnimationFrames`): the slide is duplicated 11 times, each
  copy shows the unit at the next input angle (same name, same stacking position) and gets a Morph transition
  (`ppEffectMorphByObject` = 3954, read from the installed type library) that advances after 0.4 s. One undo step.
  Verified 2026-11-20 with a four-bar linkage.
- Log: `%LOCALAPPDATA%\InventaSketch\addin.log`.
- Logo: `assets/branding/logo.svg` is the single source; `hosts/office-web/scripts/icons.mjs` rasterises it into the
  manifest PNGs and `assets/branding/inventasketch.ico` (16–256 px), which is embedded in the add-in (`Branding`) for the
  title bars of the prompt and the about dialog, the ribbon's About button and collapsed tools group, and is the web
  host's application icon.

## Editing and sharing presentations

- The sidebar and queued placement or editing commands belong to the PowerPoint window and slide that started them.
  Switching windows or slides cancels stale edits. A compatibility finding opens the original shape even after slides
  have been reordered.
- The document mirror can recover a damaged shape payload when its saved model matches the drawing. PowerPoint copies
  can share internal identifiers. The patent check lists each physical copy, and numbering asks the user to resolve
  ambiguous identifiers before changing any reference numbers.
- Replacing a drawing keeps the previous shapes until the replacement has rendered. Native line opacity and
  per-object formatting survive grouped rendering. Switching decimal separators preserves the surrounding character formatting.
- Exporting selected slides to PPTX keeps the models on the selected slides, including legacy web drawings, and
  removes the embedded model records belonging to excluded slides from the exported file.
  If two independently edited copies still share a model ID and both are inside manual PowerPoint groups, the
  export names the affected drawing. Ungroup those copies and save the presentation once to give them separate model records.
- Clean slides checks the selected scope before changing its models. If a drawing sits inside a manual PowerPoint
  group or its model cannot be read, the report identifies the slide and shape so the user can resolve it.

## On-slide interaction (slice 2)

`OnSlide/OnSlideController` adds interaction directly on the slide, following patterns proven in Slidemax:

- **Mapping:** `SlideView` samples `DocumentWindow.PointsToScreenPixelsX/Y` over a wide span (the API rounds) and finds
  the slide pane under the slide centre (`paneClassDC`, or `mdiClass` in Microsoft 365 minus thumbnails, notes and
  scroll bar). Everything runs per-monitor DPI aware (`DpiScope`).
- **Input:** thread-local `WH_MOUSE`/`WH_KEYBOARD` hooks on PowerPoint's UI thread, installed only while a mode is active
  or an InventaSketch unit is selected. Hooks only compute and draw; object-model calls run via `BeginInvoke`.
  Press/release pairs are never split between PowerPoint and the add-in.
- **Overlay:** a click-through layered window over the slide pane (`UpdateLayeredWindow`, per-pixel alpha).
- **Insert at once (2026-11-26):** picking an item in a ribbon gallery, the sidebar, the insert box (pie menu,
  Ctrl+Space) or at a build "+" inserts it immediately and selects it; nothing follows the pointer and the gallery closes.
  Without a selection it lands in the middle of the visible slide, with a selection beside it (on the side the pie was
  opened); parts that fit the selection are still placed where they fit (gear on the shaft, bearing beside the gear).
  Dragging it afterwards snaps as usual. Insert-at-pointer (outline follows the pointer, click places) remains for
  automation and UI tests only.
- **Ribbon menus:** electrical installation and distribution boards share the menu of electrical engineering and
  electronics ("Electrical & installation").
- **Drag with snapping:** pressing inside a selected unit (PowerPoint keeps the handles on the border) moves it with
  the same snapping and red guides; one undo step on release.
- **Resize with snapping:** PowerPoint's resize handles of a selected unit are taken over. Corner handles scale
  uniformly (`Shift`: free), edge handles stretch one axis, `Ctrl` scales about the centre, `Alt` disables snapping.
  The dragged handle snaps to points and alignment guides; with uniform scaling a gear's pitch circle snaps into mesh
  with a neighbouring gear or ring gear. The preview shows the scale factor; on release the unit is re-rendered from
  its model (parameters unchanged, only sizes).
- **Rotate with snapping:** PowerPoint's rotation handle is taken over; the unit rotates about its centre and snaps to
  multiples of 15° within 4° (`Shift`: strict 15° steps, `Alt`: free). The preview shows the angle; on release the
  rotation is applied to the model (box objects rotate, point objects rotate their points) and re-rendered.
- **Keyboard (selected unit, slide focused):** `R` rotate 90° (`Shift+R` back), `X` / `Y` mirror horizontally /
  vertically, `Ctrl+D` duplicate with new ids, `Shift+F10` or the context-menu key open the pie menu, Ctrl+double-click
  selects what is connected with the element (below). Arrow keys, `Del`,
  `Ctrl+C/X/V` stay with PowerPoint; a pasted copy gets new ids automatically when it is selected (no two units ever
  share an id).
- **Theme:** floating bar and pie menu follow the Office theme (dark grey/black, or "use system setting" with a dark
  Windows app theme → dark).
- **Two-point tool:** lines, arrows, dimensions and lead lines are placed like connectors: press at the start point
  and drag to the end point (or click start, click end). Both ends snap to centres, corners, ends and ports of other
  units; curve control points keep their relative position.
- **Point editing:** a selected line/arrow/dimension/lead line shows diamond handles on its points; dragging one
  moves it with the same magnetic snapping (`Alt`: free). These handles take precedence over the resize handles.
- **Convert type and control labels (pie menu):** for lines, arrows, dimensions and lead lines the pie menu has
  "Type ▸" (line, arrow, double arrow, curved arrow, elbow connector, lead line, reference numeral, linear and aligned
  dimension; end points stay, numeral/text, layer, group and colour are kept) and "Label ▸", generated from the type's
  optional parameters: edit texts (numeral, dimension text, prefix/unit), cycle choices (line course straight/curved/
  wavy, object end, terminator, direction), toggles and text size. "← Back" returns to the main menu.
- **Handles on the slide (progressive disclosure, 2026-11-25):** the concept is in
  [docs/en/design/interaction-ux.md](../design/interaction-ux.md). After a selection the slide stays calm: PowerPoint's
  frame, the orange point diamonds of a line, and at most **one** blue "+", at the most useful place to build on. That
  is the free end of a line or cable, the free side of a gear, a free axis end or connection port, the bottom of a
  table, or the triangle below a diagram node. Every other handle fades in as the pointer comes within about 40 logical
  px, and fades out again; Shift shows them all. These are further "+", corner dots, branch and junction handles, lock
  badges, value grips and the other triangles. Where the element is attached to another one, a tiny grey dot marks the
  joint; near it the lock badge appears (grey), under the pointer it turns blue and shows its lead line. All handles
  are placed together (`HandleLayout`): never on top of each other or of PowerPoint's handles, 24 px hit targets, the
  nearest wins.
- **Insert between table rows and columns:** a table also shows small "+" dots on its left border at each inner row line
  and on its top border at each inner column line (fading in near the pointer); a click inserts an empty row or column
  exactly there. The places come from the engine (`IInsertHandles`, Core) and never appear in the bar or the pie.
- **Floating bar:** the same structure for every element, at most four buttons plus "⋯":
  1. The main action, with a short label. Depending on the element this is "Make it …" after a quick add, "Data"
     (charts), "Text" (texts, diagram nodes, tables: the cells), "View" (elements with several views, a dropdown), or
     the first style choice (lines).
  2. Up to three pictograms with tooltips: the element's own telling actions, the view, Insert, sketch, coupler curve,
     explode, motion, select assembly, style dropdowns, rotate 90°/mirror where they change the drawing.
  3. "⋯": the pie menu with everything, grouped.

  A selected corner shows "Split" and "Remove". A selected chart part shows its name, its three most used commands and
  "⋯". Buttons are 32 logical px with a clear hover state. The bar goes above the selection, clear of PowerPoint's
  rotation handle; when that would cover other elements (a coupled gear, the shaft) it goes below, right or left,
  wherever it hides the least (`FloatingBar.Placement`). It is fully opaque within 12 logical px, otherwise 0.92 fading
  over 180 px; below 0.1 it is dismissed until the next selection. Typing hides it. Clicks on the bar never reach the
  slide. Every command stays reachable in the pie menu (UI tests: `CommandIds`, log line "Commands: …").
- **Choices as dropdowns:** a choice in the bar (line type, arrowheads, line style, routing, view, …) shows its current
  value as a pictogram (`ParamOption.Icon`, `ParamDef.WithOptionIcons`) or a short text, with a caret. A click opens a
  list under it with pictogram and label of every option, the current one marked; a click on a row picks, a click
  elsewhere closes. In the pie menu every choice is an entry under "Style ▸" with the same options. Cycle actions over
  the same parameters (`ContextAction.ParamKeys`) are not listed twice.
- **Plan scale on the slide:** plan elements (`ObjectType.UsesPlanScale`: walls, rooms, openings) have "Plan scale …"
  in the pie menu (View ▸); it opens the plan-scale prompt and re-renders the slide.
- **Web add-in units:** model tags split by the web add-in into chunks (`ISK_MODEL`, `ISK_MODEL_2` …, `ISK_MODEL_N`) are
  joined when reading (`SketchUnits.ModelTag`).
- **Quick add (diagrams):** flowchart, UML, ER, BPMN, system and basic elements (`ObjectType.ChainConnector`) show the
  blue triangle below; the triangles on the other sides and the connection ports appear when the pointer comes near.
  Click a triangle: a copy is added on that side (past elements already there) with the kind's connector between the
  facing ports, attached at both ends (`Flow.QuickAdd`); the bar then offers "Make it …", and one click turns the copy
  into another element while the connector stays (`Flow.Replace`). Drag a triangle or port: drop on a port of another
  element to connect both, or on free space to add an element there. One undo step each.
- **Insert fitting parts:** "Insert …" (bar, pie, Ctrl+Space) lists the parts that fit first. A chosen part is placed
  where it fits: the selected unit is tried object by object, shafts first, then the shaft a selected gear sits on. If
  no place is found, the part follows the pointer, and near a shaft the ghost already shows it fitted (a ball bearing
  on the shaft, in the shaft's view and size, "Fits here – click to insert"). The click inserts exactly that; Alt
  places freely. The insert box closes on Esc or a click outside.
- **Pie menu:** right-click on a selected unit, Shift+F10 or "⋯". It has eight fixed places for every element,
  clockwise from the top:
  - Text …
  - Edit ▸ (the element's own commands)
  - Insert …
  - Duplicate
  - Style ▸ (every choice with its options)
  - Delete
  - View ▸ (views, plan scale)
  - Arrange ▸ (rotate, mirror, "Select connected ▸", animate as slides)

  The centre names the element (or the open submenu). Places without content for this element stay greyed with low
  contrast, and a click on them keeps the menu open. Submenus start with "← Back"; long ones continue in "More ▸". The
  hovered entry shows a one-line hint below the ring. Esc or a click outside closes it. The unit is re-rendered from its
  model; native moves and resizes are folded into the model first (`SketchUnits.Read`).

- **Selection look and "select connected" (2026-11-25):** rules in
  [docs/en/design/interaction-ux.md](../design/interaction-ux.md#6a-selection-look-and-select-connected-2026-11-25).
  - Every InventaSketch selection (one element, several, the result of "select connected") shows a soft blue glow along
    the exact outline of its elements, drawn on the overlay under the handles (`OnSlide/SelectionHalo.cs`). Their own
    lines and the inside of their closed shapes stay clear; over an element lying on top the glow still shows, so it is
    clear which of overlapping elements is selected. Light slides get a deeper blue, dark slides (background read from
    the slide or its master) a lighter one.
  - The glow is rendered once per selection, preview and view (widened primitives, a blurred half-resolution mask) and
    cached; inside the mouse and keyboard hooks it is only drawn from the cache. It is hidden while dragging, resizing
    and rotating, and while PowerPoint moves a multi-selection.
  - Pie, Arrange ▸ "Select connected ▸": the kinds that apply to the element (`Connectivity.Options` on a context
    document with every unit of the slide): Net, Moves along, Following elements, Closed loop, Room walls. Hovering an
    entry glows the elements it would add fainter; choosing it selects their shapes. The bar's "select the assembly" is
    "Moves along" (its hover previews the same).
  - Ctrl+double-click on the selected element selects the most meaningful kind (`Connectivity.AutoKind`). Ctrl+A is left
    to PowerPoint ("select all").
  - Command ids `connect:net|coupled|chain|loop|walls` (automation `Command`; `assembly` = `connect:coupled`); log lines
    "Halo: selected=…; connected=…" and "Select connected (kind): n units: …"; UI scenario `select-connected`.

- **Colour by medium and names across slides (2026-11-26):** rules in
  [docs/en/design/interaction-ux.md](../design/interaction-ux.md#6b-colour-by-medium-and-names-that-belong-together-2026-11-26).
  - More ▸ "Colour by medium" ▸ Off (own colours) / By medium: part of the slide style (`colors=medium` in `ISK_STYLE`),
    every unit of the slide is redrawn in one undo step and new units take it (`Connect.ApplyColorBy`). The colours are
    applied by the engine at render time (`LineMedia`), so turning it off restores the original look; cabinet cores keep
    their real colour. "Insert legend" in the same menu adds the colours used on the slide as one unit (annotation lines
    and texts, top right).
  - Conductor and line role: the dropdown "Conductor ▸" (electrical lines), "Line role ▸" (fluid lines) or
    "Fluid (DIN 2403) ▸" (process lines) in the bar and the pie (`act:line.role=<value>`).
  - Designations: "Designation …" and "Value label …" (`act:line.ref`, `act:line.value`) on every connection line without
    its own designation, "End markers" (`act:line.ref.ends`) once it has one, "Designation …" (`act:elem.ref`) on elements
    with connection ports and no designator of their own. Every unit keeps its designations in the shape tag `ISK_REFS`;
    when a unit is drawn, designations found on other slides become continuation markers "→ W3, slide 4"
    (`OnSlide/Continuations.cs`, engine `RenderContext.Continuations`). Markers of other slides are refreshed when their
    units are drawn again.
  - "Select connected ▸ Same name" (`connect:samename`) selects the units with the same designation on the slide; the
    submenu reports the other slides ("Same name: also on slides 2, 4", entry `info:samename`), the log line says it too.
    Automation: `SetColorBy`, `InsertLegend`, `CommandWithInput(command, value)` (an input action without the prompt),
    `SameNameElsewhere()` ("W3=2"). UI scenario `medium-names`.

- **Parts of an element (charts, figures):** the first click on a chart's curve, point, area, axis or limit line selects
  that part directly (grid lines and ticks rank below curves). The selected part glows, the rest of the element faintly;
  the bar shows the part's name, its choices as dropdowns and "⋯". Points of a curve are dragged or deleted one by one, a
  whole curve is dragged (its data move along). "Sketch a curve" (pencil, right after "Data") draws a new series by
  hand; it stores only the key points, the "Detail" dropdown (low, medium = adaptive, high) sets how many, and the drawing
  speed is taken into account. "Curve shape" switches between smoothed, interpolated, fitted function, straight segments
  and as drawn without losing the drawing.
- **Closed choice buttons:** a closed dropdown shows the current option's pictogram or picture. Where that picture would
  repeat its neighbour's (fitted function, smoothing and detail of a sketched curve all show the current curve), it shows
  the choice's own pictogram (`ActionChoice.BarIcon`) or the current option's name (`LabelInBar`). Option pictures are
  drawn as thick as the pictograms beside them.
- **Values and calculator (Calc 2):** see [engineering-calculations.md](../design/engineering-calculations.md) section 11:
  value level (quick sketch / explore / engineer), "Values" in the bar, Edit ▸ Values ▸ in the pie, value card, values
  label, drag grips, conflict badge. More ▸ "Calculator with units …" opens a non-modal calculator (expressions and
  conversions, "Show in" units, steps, history). Calc 6: the card lists the element's plausibility warnings with rule
  and source and a "Mute" link (the ⚠ badge shows for them too); "Calculation sheet …" (card and More menu) gives CSV,
  Markdown or LaTeX with copy, save and "Insert as table"; Values ▸ "Show values in" sets preferred units (bar/MPa/kPa,
  min⁻¹/s⁻¹/rad/s, kWh/MJ/J, W/kW) per presentation.
- **More menu (ribbon):** "Check and exchange" (review items, send slides, save slides, import of matplotlib/pgfplots/TikZ
  code), then tools: symbol size ×1/×1.5/×2 for every standard symbol of the slide (new symbols take it), value level,
  calculator.
- **Number all parts without a selection** (2026-11-26, round 4): More ▸ "Check and share" ▸ "Number all parts ▸" right
  below "Compatibility check …" (renumber pictogram). The submenu is built when it opens from the engine's page commands
  (`PageActions`, `SlideNumbering.cs`): "10, 20, 30 …" and "1, 2, 3 …" for the current slide; greyed out with the note
  "Every part on this slide has a numeral" when there is nothing to do, only "No parts on this slide" without parts. The
  slide's units form one page; the numerals of the other slides count as used, so new numerals continue after them.
  Parts that get a numeral are redrawn in their units (the parts list follows), every new numeral becomes a unit of its
  own (it follows its part like one placed by hand), one undo step. Identical parts share a numeral.
- **Numerals across slides** (2026-11-26, round 5): `SlideNumbering.OtherSlides` summarises the numerals of every other
  slide (`OtherPage.Of`: numeral, part name, part kind) and passes them to the engine's page command, so a part identical
  to one numbered on another slide (same type, text and parameters, designation included) takes over its numeral and
  name; only the entries of the numerals given out on this slide go into its units. A numeral's own menu *Number all
  parts ▸* runs the same slide command (`act:patent.numerals.auto=…` is routed to `SlideNumbering.Run`). The
  compatibility check (`PatentCheck.Run`) passes every slide the numerals of the others (`PreflightOptions.Elsewhere`,
  "slide n"): a numeral naming a different part on another slide (`PF-REF-DUPLICATE`) and the same part with unrelated
  numerals on two slides (`PF-REF-LABEL`) are reported. The check now also takes the units' reference lists into the
  slide model (before, it checked the objects without their reference entries). Unit-tested; not yet run in PowerPoint.
- **Option pictograms** (round 4): travel modes of the route and the distance callout (`travel-walk`, `travel-bike`,
  `travel-car`, `travel-transit`, `travel-none`) and phases of switchgear and room devices (`phase-l1`, `phase-l2`,
  `phase-l3`, `phase-3`, `phase-circuit`) in `IconPainter.SharedPaths`; these choices now appear as dropdowns with
  pictograms.
- **Larger controls and first-use hint:** More ▸ "Larger controls (125 %)" makes the bar, the pie menu, the handles and
  their hit areas a quarter larger (setting per user in `settings.json`; the layout keeps the larger handles apart, UI
  scenario `control-size`). The first selection of an element with a blue "+" shows "Blue + adds what fits here" next to
  it for three seconds, once per user.
- **Values across elements (Calc 3):** the value card, drag previews and the conflict badge solve with the other units of
  the slide as context, so gear trains, belt and chain drives, circuits and drive chains that span several elements
  pass their speeds, torques, currents and voltages along; entered values stay in each element.
- **Actions that add or remove elements:** a document action of an element (for example "Add ray bundle" on a light
  source) may create objects or remove objects of other units; the created ones become one new unit, removed ones are
  taken out of their units, all in the action's undo step (UI scenario `ray-bundle`).

## Sidebar editor (custom task pane)

The ribbon toggle **Editor** opens a docked task pane (`Sidebar/TaskPaneControl`, ProgId `InventaSketch.AddIn.TaskPane`,
created through `ICustomTaskPaneConsumer`) with a WebView2 that loads the same editor as the web add-in
(`sidebar.html`: library, stage, inspector, pie menu, floating bar) from `AddIn\App` via a virtual host. WebView2 uses
its own user data folder (`%LOCALAPPDATA%\InventaSketch\WebView2`); the pane width is scaled by the display DPI.
The editor talks to the add-in through `window.chrome.webview` (`combridge.ts` ↔ `SidebarBridge`):
`units` messages carry compact model payloads that the add-in draws natively with the full C# engine (new units are
drawn, existing ISK_IDs replaced, removed units deleted — one undo step); the add-in pushes the selected unit back as
`selection`. Live sync is on by default, so edits in the sidebar update the slide immediately. A click on a library
item in the sidebar inserts it on the slide at once and selects it, exactly like the ribbon galleries;
dragging an item into the sidebar stage adds it to the editor instead.

Verified 2026-11-20 (keyboard and placement): `R` rotated a shaft (340 × 0 → 0 × 340 pt), `Ctrl+D` produced a copy with
a new id, a PowerPoint `Ctrl+C/V` copy was given new ids on selection, and a sidebar library click followed by a click
on the slide inserted a gear.

Verified 2026-11-20: pane opens (WebView2 157, engine ready in about 0.5 s, German UI); selecting a shaft on the slide
loads it into the sidebar with its views; rotating it in the sidebar (`rotate90`) rotated it on the slide
(340 × 0 → 0 × 340 pt).

## Install (per user, no administrator rights)

**For users:** `scripts\package-com.ps1` (also run by `scripts\build.ps1`) builds `dist\InventaSketch-AddIn` and
`dist\InventaSketch-AddIn-<version>.zip`: unzip, close PowerPoint, double-click `Install.cmd`; remove with
`Uninstall.cmd`. The package contains the Release binaries, the sidebar editor (`AddIn\App`) and the
registration scripts. Updates stage the binaries and sidebar before replacing the installed files. If registration
fails, the installer restores the previous files. Close PowerPoint before installing or uninstalling.

**Start time and protection against disabling.** Office measures the start time of add-ins and disables slow ones,
resetting their registration on the way. The module library (about 0.7 s of cold JIT) is therefore built on a worker
thread; PowerPoint gets the ribbon from `%LOCALAPPDATA%\InventaSketch\ribbon-<de|en>.xml`, a cache bound to the
installed build (module version id plus name, size and time of every InventaSketch assembly) that `install.ps1` warms
right after registering and the add-in refreshes once the library is ready. Like Slidemax (B80), `Resilience` writes the
`DoNotDisableAddinList` entry and `LoadBehavior = 3` after startup and at shutdown and clears a hard disable after a
crash (current user only; group policies are never touched).

**Installing from automation:** registry writes from a process inside an app container (for example a shell of the
Claude desktop app) are virtualised and invisible to a PowerPoint started from the Start menu. Run `Install.cmd` (or
`install.ps1`) through `explorer.exe` so it runs in the normal user context, and verify with a PowerPoint started the
same way.

**For developers:**

```powershell
.\scripts\install-com.ps1      # build Release, copy to %LOCALAPPDATA%\InventaSketch\AddIn, register (HKCU)
.\scripts\unregister-com.ps1   # remove the registration
```

Close PowerPoint before installing. The web add-in is hidden automatically while the COM add-in is installed
(`EquivalentAddins`, ADR-0004).

## UI scenarios (PowerPoint, run locally)

`tests/powerpoint-com` holds scripted checks of the installed add-in in real PowerPoint: each scenario starts its own
PowerPoint (through Explorer) with a blank slide, drives the add-in through its automation object (`Insert`, `Command`,
`ScreenRect`, `LibraryItems`) and the mouse (DPI aware), reads numbers back from the sketch models stored on the shapes,
takes screenshots and quits PowerPoint without saving. Shared helpers live in `IskPowerPoint.psm1`.

```powershell
.\scripts\package-com.ps1; .\dist\InventaSketch-AddIn\Install.cmd   # install the current build first
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -List                 # scenarios
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -Name explode-linkages
.\tests\powerpoint-com\Invoke-IskScenarios.ps1                      # all
```

- PowerPoint must be closed: the run refuses to start while it is open, so it never touches open presentations.
- Do not use mouse or keyboard during a run; the scenarios click and drag on screen.
- Screenshots and the add-in log go to `local-resources/powerpoint-tests/<timestamp>/<scenario>/` (git-ignored);
  review them for what numbers cannot show (bar layout, hops, previews).
- The exit code is the number of failed scenarios. Scenarios with screen positions (bar "+", end "+") depend on the
  current layout and are a release check, not part of `build.ps1`.

## Verified (2026-11-20, Windows 11, Microsoft 365 PowerPoint 16.0 build 20527, 64-bit)

- Add-in loads when PowerPoint starts normally (482 ms, 159 library items in 17 categories, German UI detected).
- Insertion through the automation object of spur gear (stick), planetary set, bevel gear, shaft, ball bearing, spring,
  hatched region (explicit hatch lines), curved arrow (native arrowhead) and lead line with numeral: all native
  groups/shapes with tags and payload; slide export checked visually.

Slice 2 (same environment, simulated mouse input with PowerPoint in the foreground):

- Drag: gear released 3 pt off the shaft axis snapped exactly onto it (centre y = 270.0 pt).
- Insert at pointer: gear placed 4 pt off the axis snapped onto it.
- Pie menu: right-click + top entry deleted the unit.
- Resize: dragging a gear's corner handle near the mesh position snapped to a uniform scale of 1.429 at which its
  pitch circle touches the neighbouring gear (`gear mesh snap=True` in the log, preview captured).
- Two-point arrow: start pressed 3 pt off a gear centre snapped exactly onto it (162.52 / 102.52 pt).
- Point editing: the arrow tip dragged 2–3 pt off the shaft end snapped exactly onto it (309.92 / 270.0 pt).
- Rotate: a shaft dragged by about 32° at the rotation handle snapped to exactly 30° (new bounds 294.6 × 170.1 pt =
  340 · cos 30° × 340 · sin 30°). Dark theme: implemented, not yet checked visually (Office runs in a light theme here).
- Lead-line numerals never overlap the line: 72 automated cases (straight/curved/wavy × bend × 12 directions) keep at
  least 0.8 mm between line and a realistic glyph box.
- Type and label menus: an arrow converted to a lead line with numeral "10"; "Line course" switched it to curved
  (slide export checked).
- Floating bar: appears above the selected gear (screen capture checked), the view button switched the gear to the stick
  symbol, moving the pointer 900 px away dismissed the bar.

Ten modules (same environment, installed from the package with `install.ps1`, 2026-11-20 evening):

- Add-in loads with 681 library items in 59 categories (about 0.9–1.1 s); the ribbon shows one group per module,
  collapsing into group menus with compact category galleries at narrower widths; labels with "&" display correctly.
- One item each of kinematics, electrical, machines, automotive, architecture and diagrams inserted natively
  (slide export checked). A car picked from the gallery was placed at the pointer; the bar shows distinct abstract
  icons for top, side, front and rear view.
- Fixed during this check: centred text in native text boxes was shifted half a box to the left (new text boxes
  auto-fit to their empty text before AutoSize was switched off) — UML/ER titles, dimension values and underlines
  are now placed correctly.

Pie menu, input prompt and dependents (same environment, 2026-11-20 evening):

- Pie menu: at most eight entries in the ring (essential entries first: delete, type/label for line types only, views,
  duplicate, rotate), everything else under "More ▸" without duplicates; labels wrap to the sector chord (two lines,
  smaller font or "…"), a pill below the ring shows the full label of a shortened entry; the active view is marked
  at the rim.
- Right-click within 6 logical px of a selected thin unit opens the pie menu; the mouse hook swallows the release of
  every press it swallowed (and stays installed until then), so PowerPoint's own context menu no longer appears.
- Input actions: "More ▸ → Thickness…" on a wall opened the prompt (layout from font metrics, correct at 200 % DPI);
  365 mm made the wall 10.3 pt thick and redrew the joined wall ("Redrew 1 dependent unit(s)"); one Ctrl+Z undid both.

UX round (2026-11-20, from the maintainer's feedback):

- Ribbon: Tools (Editor, Snap, Context bar, Black & white, Anchor, small About with logo), then **Annotate** (annotation,
  figures and basic shapes), then one group per domain module. Ribbon images are passed as 32-bit DIBs with
  alpha (ported from Slidemax), so thumbnails have no white box in a dark Office.
- **Black & white** is a reversible switch: it sets `DocumentSettings.Monochrome` on every unit of the slide and
  re-renders; the draw plan maps all colours (lines, fills, text, highlighters) to black/white and drops translucent
  fills. Clicking again restores the colours.
- **Line weights** (menu next to Black & white, 2026-11-25): the ISO 128 line group of the slide's InventaSketch
  elements – 0.25, 0.35, 0.5 (standard, the elements are designed in it), 0.7 or 1 mm for thick lines; every other line
  role scales with it (thin lines stay half as wide), an element's own line width still wins. Black & white and the line
  group are a **slide style** kept in the slide tag `ISK_STYLE` (`OnSlide/SlideStyle.cs`): every unit drawn on the slide
  takes it, so elements inserted later match the ones already there. Slides without the tag keep each unit's own
  settings.
- **Accent colour** (menu next to Line weights, 2026-11-25): one colour for the coloured parts of every InventaSketch
  element of the slide – blue, teal, green, orange, red, purple, slate or the original colours. Coloured parts take the
  accent's hue and saturation and keep their lightness (pale fills stay pale); black, white, greys and the muted
  blue-greys of housings stay (`Accents` in Core). Part of the slide style (`accent=` in `ISK_STYLE`); an element's own
  formatting still wins; black and white comes after it. Checked in PowerPoint (scenario `line-group`). The scenario
  also checks that the ribbon loaded (`RibbonLoaded`): PowerPoint drops an invalid ribbon XML silently – an empty `tag`
  attribute did exactly that once.
- **Text**: double-click on a selected unit, the "Text" bar button or "Text …" in the pie menu edit its main text
  (object text, reference numeral, name or label; the cells of a table on one line, "|" between columns, "\n" between rows).
- **Insert …** in the pie menu and the bar (the insert box) offers elements that fit the selection first
  (`ObjectType.Companions`, else the same category, always numeral/lead line/arrow), in the selection's kind of view.
  Picking one places it where it belongs (`Fitting.Place`), coupled and selected: a gear, bearing or wheel onto the
  selected shaft (hub on the axis, at a free place along it), a gear next to a gear in mesh (below, above, right or left,
  wherever it does not overlap), a shaft through the hub of a part, a bearing beside a gear onto the gear's shaft. Its
  choices (shaft connection fixed / sliding / loose …) are then in the bar. Items without such a rule start
  insert-at-pointer with snapping.
- **Anchor** (on by default): line ends snapped to another element store an attachment (with pin id) and follow when
  that element is moved, rotated or resized (one undo step); moving the line itself detaches its ends. Verified: an
  arrow snapped to a gear's edge followed the dragged gear.
- **Coupling** (with Anchor on; Alt edits freely; `Coupling.Propagate` in Core, applied across units by
  `SketchUnits.RedrawDependents`): gears whose pitch circles touch stay in mesh. Pulling a gear away from its partner
  (or pushing it closer) scales both by the same factor, so the ratio stays and the partner keeps its centre; a gear
  that grows (resize, teeth) pushes its partners with their shafts and the rest of the train along the centre line.
  Gears, bearings and hubs whose hub lies on a shaft axis follow the shaft (move, rotate, stretch); moving an unmeshed
  gear alone slides it. A gear in mesh keeps its mesh plane in side views: dragged along its axis it stays, dragged
  across it the shaft spacing and both diameters change (`Coupling.LockedSlideAxis`). Alt or an open lock lets it
  slide; moving both gears moves the mesh plane. A schematic planet carrier slides along its pins and changes its width
  while the planet stays in place (`Anchor.SlidingSupport`). A gear and a shaft with the same hub (axial view) move
  together. Resizing a meshed gear no longer snaps against its partner. Verified 2026-11-21: a gear pulled 9.35 mm away
  scaled both gears by 1.37 in mesh. Mesh plane and carrier verified 2026-12-24 (scenario `side-locks`).
- **What is connected (lock badges):** a selected unit shows a small lock badge beside every place where it touches
  another element and follows it (`Links.For`): meshing gears (on the centre line), parts on a shaft (at the hub),
  concentric parts, mating mounting faces such as a robot flange and its gripper (`LinkKind.Mounted`), docked line
  ends. Closed blue lock: coupled, moves or scales along. Open grey lock: touching but released, or a line end lying on
  a pin without being docked. Hovering shows what it is and what a click does ("Meshes with Spur gear: coupled – click
  releases"); a click toggles it (`Links.Toggle`, one undo step). A released pair is stored on both objects
  (`SketchObject.Released`) and forgotten once they no longer touch, so parts snapped together again are coupled again.
  The badges sit beside the contact point, so dragging a gear by its centre or a line by its end still works. Shown
  only while Anchor is on. Verified 2026-12-24: `module-lock-cycle` (one element of each of 19 modules: connect, move,
  resize, release, couple again) and `mount-lock-cycle` (robot with gripper, motor with shaft).
- **Interrupted drags:** if the release of the mouse button does not reach the add-in, the drag ends at the last pointer
  position instead of sticking to the pointer. While PowerPoint itself drags or resizes a shape, the add-in waits for
  the release before it reads the new position.
- **Drives, belts and chains:** a motor, e-machine or engine on a shaft takes the shaft (and the parts on it) along when
  it is moved (`ObjectType.DrivesShaft`); a gear still slides along its shaft. Belts and chains whose end hubs lie on two
  pulleys or sprockets (`ObjectType.SpansHubs`) follow a moved pulley: the strand stretches and turns, the other pulley
  stays; their lock badges read "Runs over Belt pulley".
- **One line language (extend, draw on, corners, branches, split, join):** every line-like element works the same way:
  wires, buses, cable routes, PCB tracks, pipes, roads, rails, rivers, routes, lane markings, trajectories, lane models,
  walls, polylines, and straight lines and arrows (drawn on, they become a polyline with the same heads). A free end
  shows a blue "+": drag it to draw the line on (release sets the point; each further click adds a corner; double-click,
  Enter, Esc or right-click ends; the last point docks like a line end); a click on it opens the insert box with what
  fits there (since 2026-11-25: extend and connect share the one "+"). A click on a corner selects it: the bar offers
  split here and remove (pictograms with tooltips); a closed outline (room, region, hatched polygon, closed wall) is
  opened at that corner instead. Dropping an end on a free end of a line of the same kind joins both lines. Walls get
  T joints as branches (the branch wall docks onto the wall's centre line and follows it). `Polylines.Extend`, `Split`,
  `Join`, `ObjectType.IsClosed`, `ObjectType.CornerType`. Verified in PowerPoint 2026-11-21: extend by dragging,
  drawing on with two clicks and Esc, split at a corner.
- **Shift: 15° steps.** While placing the second point of a line, extending, drawing on, branching or dragging a line
  point, Shift snaps the direction from the previous point to 15° steps (other snapping is off meanwhile).
- **Crossings of wires and pipes:** where a wire or pipe crosses another one of the same kind, the one on top (drawn
  later, higher in the slide's stacking order) draws a small hop (`ObjectType.HopsAtCrossings`, `Crossings`; switch per
  line: bar pictogram "hops"). A selected wire or pipe shows a junction icon beside each crossing (tooltip "Connect here");
  a click splits the line there and docks both parts onto the other line (`Crossings.Connect`): junction dots, and
  connection exports count it. Units render with the other units in slide z-order (`SketchUnits.WithContext(own, others,
  z)`). Verified in PowerPoint 2026-11-21: the upper wire hops, connect makes three wires with docked ends, undo restores.
  **Junction ⇄ bridge (2026-11-26):** the selected line also shows a bridge icon (a stroke hopping over another, tooltip
  "Make bridge here (not connected)") at every junction it takes part in – its own end docked onto another line, or other
  ends docked onto it; a click turns the junction back into a crossing with a hop (`Crossings.Disconnect`: two ends
  meeting from opposite sides are joined into one line, a single branch is carried 3 mm beyond the other line), one undo
  step, written back across the units (`CommitAcrossUnits`). A wire whose own end sits at a junction and a junction dot
  (`elec.junction`, removed then) also offer "Make bridge (not connected)" in the bar (type action `elec.bridge`). With
  two crossing wires or pipes selected the multi-selection bar offers "Connect (junction)" (`Crossings.ConnectBetween`),
  with lines meeting at a junction "Make bridge (not connected)". Not yet checked in PowerPoint.
- **Build handles for assemblies (gearboxes, drivetrains, e-drives):** a selected gear, ring gear, shaft, e-machine or
  engine shows a blue "+" at every free build port (`Building.Ports`): the sides of a gear (all four in axial view,
  above and below where the axis lies in the drawing, `ObjectType.MeshDirections`), inside a ring gear (planet), the
  free ends of an axis (next shaft section, coupling, bearing, e-machine, wheel …), a free hub (shaft; its "+" sits
  beyond the top right corner). A click on a "+" puts what fits there into the bar as thumbnails; a click on one docks
  it, coupled and selected (`Building.Place`). Dragging the "+" at a shaft end stretches the shaft while the parts on it
  keep their place (`Building.StretchEnd`, no coupling for that edit). The "+" keep clear of PowerPoint's resize and
  rotation handles. Verified in PowerPoint 2026-11-21: meshing gear docked at a port, bearing at a shaft end, shaft
  lengthened by dragging with the bearing in place.
- **Motion mode ("Move" in the ribbon and in the bar of parts that can move):** dragging moves things only the way
  they can move. A gear, carrier or pulley seen along its axis turns about its centre and the whole gear train turns with
  it, live while dragging (`GearTrain`: external and internal mesh with Willis' equation for planets, parts fixed on a
  shaft, compound gears, belts and chains, bevel pairs by their teeth (2026-11-25; bevel gears are drawn from the side only,
  so they keep their drawing, but the ratio passes through an angle drive and the mesh tooltip shows i; in a differential case the gears run loose and the case acts as a carrier), fixed carriers; open speeds are taken as 0, ring gears and carriers first, so a
  ring fixed to the housing comes out). Planets orbit with their carrier; centre distances and sizes never change. A
  predefined linkage turns its input crank about its fixed pivot. Shift: 15° steps; the angle is shown at the pivot;
  release applies it (one undo step, docked lead lines follow). Not saved: PowerPoint starts in edit mode. Turning a
  part in axial view with the rotation handle (edit mode) also drives its train (`Coupling.Propagate`). The lock tooltip
  of a mesh shows the ratio ("Meshes with Spur gear (i = 1.8)"). Verified in PowerPoint 2026-11-21: a sun turned by 90°
  moved carrier and planets by 24.9° (ring fixed), as computed.
- **Building linkages yourself:** a link end dropped on a joint of another link docks there and follows it
  (`Attachments.For` with the point id, `SketchDocument.ResolvePoints`); links also dock on fixed pivots, joint symbols
  and sliders. A selected link shows a blue "+" at every free joint: the next link (same length, bent by 60° so a chain
  between two pivots can move), a fixed pivot (the link docks onto its pivot point), a joint or a slider. The bar shows
  the chain's degree of freedom ("F = 1", Grübler, tooltip with links and joints). In motion mode, dragging a link
  pulls its nearest joint: the chain follows live with constant link lengths, fixed pivots stay, sliders stay on their
  guide (`Linkage.Drag`, position-based constraint solving from the current position, so the assembly mode is kept);
  release applies it in one undo step. A box anchor of a type now wins over the generic box centre with the same id
  when attachments are refreshed (a link on a fixed pivot stayed on the box centre before). Verified in PowerPoint
  2026-11-21: a four-bar built with the "+" (pivot, crank, coupler, rocker, pivot), F = 1, crank dragged: all link
  lengths kept (30.10 / 30.10 / 32.38 mm), pivots in place.
- **UI/UX round 2026-11-24 (see the UX rules in the roadmap):**
  - *Context-only bar:* mirror and rotate appear only when they change the drawing (`Symmetry` on the rendered
    geometry, arrowheads included); a circle, a gear in axial view or a symmetric bearing show none of them.
  - *Insert box:* one insert button for every element (also in the pie menu, and Ctrl+Space anywhere on the slide)
    opens a search box at the pointer: parts that fit the selection first ("fits", placed where they fit), then recent
    items; typing searches the whole library (`LibrarySearch`: both languages, umlauts = ae/oe/ue/ss, the selection's
    view preferred). A click on a build "+" opens the same box at the "+" with the parts that dock there first, and
    "make it …" after a quick add opens it with what the new element can become. The thumbnails that used to be
    appended to the bar are gone.
  - *Multi-selection bar:* with two or more InventaSketch elements selected, a bar offers one view for all, centres on
    a row or column, even spacing and renumbering of reference numerals in reading order (`Arrange`) – each only when it
    changes something. PowerPoint's own format stays available for the native side. Connected diagram elements
    (flowchart, UML, BPMN, ER) also get "Lay out as a diagram, top to bottom / left to right" (2026-11-25,
    `DiagramLayout`): a model edit of the selected units, then the connectors docked on them are redrawn
    (`RedrawDependents`); scenario `diagram-layout` (three scattered steps end in one column, arrows join them).
  - *Assemblies:* "Select assembly" selects every part coupled with the selection; Tab/Shift+Tab step through them.
    Switching the view of a selected gear train keeps it working (`AssemblyViews`): to the axial view parts on one shaft
    become concentric and meshes keep their centre distance, back to stick/side view the train unfolds with meshing
    gears in one plane and parts on one shaft stacked along it. Every part keeps its pitch circle in every view.
  - *Live coupling preview:* while dragging or resizing, neighbours the coupling will move or scale on release
    (meshing gears, belts, shafts following a motor) are drawn in blue.
  - *Snap labels:* while dragging, the snap target is named next to it ("pitch circle", "axis", "pin 2", "joint 1").
  - *Bevel pairs:* bevel gears with a common cone apex and crossing axes mesh; moving one moves its mate.
  - *Coupler curves:* a link of a self-built chain with F = 1 offers "draw the path": the crank turns once (or both
    ways up to its limits) and the path of the link's end is inserted as a motion path (`Linkage.Trace`). "Ghost
    positions" inserts four dashed grey copies of the chain spread over the crank's range as one element
    (`Linkage.Poses`). Verified in PowerPoint 2026-11-24 (scenario `linkage-extras`).
  - *Format painter:* with several elements selected, "like the first" gives the others of the same type the first
    one's view, parameters and style (`Arrange.MatchFormat`).
  - *Building services:* selected installations (`building-services` module) switch between plan, section and schematic
    with the multi-selection bar's view buttons; x and widths stay, the mounting height places the elements in the
    section, and the plan comes back exactly (`ObjectType.AssemblyViewSwitch`, `ServiceViews`).
  - *Parts list:* the "Parts list" element (`ann.partslist`, labels category) lists the parts of the slide – item,
    reference numeral (when a part has one), name, optional type, quantity – and is redrawn whenever a part is added,
    changed or removed (`PartsList`, `ObjectType.DependsOnAllParts`).
  - *Dimension between two parts:* with exactly two parts selected the multi-selection bar inserts an aligned dimension
    between their axes (hub, else pitch-circle centre, else centre), docked on both (`Arrange.MeasurePoint`).
  - *Exploding through another view:* an assembly whose own view has no parts recipe is exploded in a view that has one
    and switched back – a schematic planetary set becomes stick parts. A bevel differential explodes into the new
    differential case part (`mech.diffcase`: cage, cross pin, crown wheel), two side gears and two spider gears that
    mesh at the common cone apex (2026-11-25).
- **Exploding predefined linkages:** the four-bar and the slider-crank show "Explode into parts" in the bar too: they
  become fixed pivots, links and a slider at the current position, docked onto each other (part recipes with points,
  docks and an align anchor, `PartSpec.Points`, `PartSpec.Docks`, `PartSpec.AlignAnchor`), i.e. a self-built linkage
  with F = 1 that can be edited part by part and dragged in motion mode. Verified in PowerPoint 2026-11-21. The toggle
  (pivot, two links, slider on the vertical guide), the quick-return mechanism (two pivots, slotted lever, crank with its
  pin in the lever's slot, link, ram slider) and the scotch yoke (pivot, crank with its pin in the slot of the yoke plate,
  sliders at the slot end and the rod end) explode too. **Slots:** binary links and plates offer slots along their edges
  (rails `slot0` …); a link end docked there slides along the link in motion mode (pin in slot, counted as a higher pair
  in F). Verified in PowerPoint 2026-11-21: all three explode, and dragging the exploded quick-return crank in motion
  mode keeps the link lengths and the pin in the slot. The cam mechanism explodes (2026-11-25) into a fixed pivot, a cam disc part
  (`kin.cam.disc`) and the follower as a slider on its guide; turning the disc in motion mode moves the follower to its
  new contact (`Cams`), with the chain docked on it.
- **Building gear trains yourself:** a planet carrier (`mech.carrier`, axial and schematic, 2–8 pins, disc or arms,
  "fixed carrier" with a ground symbol) is a part of its own. Its build "+" offer a planet on every free pin (sized to
  mesh with the sun or ring already there) and, in the centre, a sun gear, a ring gear (sized to the planets) or a shaft;
  a sun gear's "+" in the centre offers a carrier with room for planets (pin radius 1.8 × the sun). Planets on the pins
  ride on the carrier (they move with it) and mesh with sun and ring. Planetary sets have 2–8 planets and stepped
  planets (schematic and axial view); in the axial views a set explodes into sun, planets, ring gear and carrier with
  the bar pictogram "Explode into parts" (`Assemblies.Explode`, `ObjectType.Parts`), coupled as before. A Ravigneaux
  set (`mech.gearset.ravigneaux`, 2026-11-25: small sun 14, large sun 20, short planets 10, long planets 16, ring 52,
  2–3 planet pairs, schematic and axial view) explodes into both suns, the planet pairs, the ring and a carrier with
  paired pins (`mech.carrier` with `paired`, inner pin circle and offset angle); turning it solves the pairs with Willis
  (ring held, small sun in: carrier −14/38 = reverse; large sun held: 14/34). Bevel gears have
  their cone apex as an anchor: their "+" offer a mating bevel gear above or below (axes at 90°) and one facing it on
  the same axis, so a differential is built from a side gear, the opposite side gear and spider gears. Gear ports only
  offer parts in the same kind of view (no side-view shaft for an axial gear). Bevel pairs are not coupled yet (moving
  one does not move the other).
- **Free docking of annotations on surfaces:** lead lines, reference arrows, numerals and dimensions
  (`ObjectType.DocksOnSurface`) dock an end that is dropped anywhere on another element, not only on a snap point
  (`Attachments.OnSurface`: the smallest box below the point); the end then follows that element. Verified in
  PowerPoint 2026-11-21: a lead line tip on a rectangle followed it.
- **Corners and branches of lines:** a selected wire, pipe, road, river, route, region or polyline
  (`ObjectType.InsertablePoints`) shows a "+" in the middle of each segment (on the drawn path of routed wires). Click
  it for a new corner, or drag it to bend the line in one go. Lines that take branches (named rails) also show a branch
  handle beside it: drag it to a pin or anywhere and a new line of the same kind starts on the line (`Polylines.Branch`);
  a click adds a short stub. Wires and pipes draw a junction dot at a branch end, roads join. Corners between the ends
  snap but never dock to other elements (only line ends do). A double-click on a corner
  removes it. Branches already docked on the line stay where they are (`Polylines.InsertCorner` docks them again).
- View switches keep proportions (library presets of both views; a shared dimension such as the gear diameter keeps its
  length). Centred parts (pitch circle or hub) resize about their centre by default (Ctrl: opposite edge). Schematic
  hub symbols keep their size when a stick symbol is scaled up.
- The sidebar editor drops units deleted on the slide (`present` message on every selection change).

Formatting groups (2026-11-20): the tab reads Structure | Tools | Annotate | Colour | Text | Layout | Elements, like
Slidemax. Structure, Colour and Text use Office's own controls (new slide, paste, format painter, font/fill/outline
colour, font, size, bold … bullets); Layout adds arrange, group, own same height/width/size, shape size, align and
distribute (relative to the selection, a single shape relative to the slide) and swap (ported from Slidemax). The
domain modules are one large menu each in "Elements", so the tab fits on laptop screens (narrow windows collapse Layout
and Elements into menus); floor plans and building services share one menu "Building & services" (2026-11-25), since
both are drawn on the same plan. Formatting done with these controls on InventaSketch units is kept: every drawn shape
remembers its rendered look (tag `ISK_FMT`), and reading a unit folds the differences (line colour and weight, fill,
text colour, font, size factor, bold/italic/underline) into the objects' style (`NativeFormat`). Verified: a gear
recoloured red with 2.5 pt lines stayed so after a rotation re-rendered it.

Extras menu (tools group, like Slidemax's tools menu, ported in a lean form): insert symbol, change decimal separator
(comma/point in numbers of the current slide or the whole presentation; InventaSketch units are skipped), proofing
language (German, English UK/US, more via Office's dialog; selection or all slides), send slides (selected slides as
.pptx/.pdf/both, Outlook mail with attachment, otherwise files on the clipboard), save slides (.pptx/.pdf, opened
afterwards), show and hide modules (stored in settings.json as `HiddenModules`; hidden modules disappear from the
ribbon). Verified: the menu appears, hidden modules are missing from "Elements".

Box selection of points: with a line, polyline, wire or wall selected, Alt + drag beside it draws a box; the points
inside are selected (filled handles) and move together when one of them is dragged (one undo step). Verified: two of
four polyline points moved up 40 pt together.

Ribbon (2026-11-25): the Tools, Structure and Colour groups show pictograms only (names as screentips); "Line weights"
has its own pictogram (three lines of growing width); "Modules" is a button of its own in the Tools group (which modules
the ribbon and the library show; it was hidden in the Extras menu); "About" moved to the end of the Extras menu.
Later the same day (maintainer): the Extras menu carries the InventaSketch logo and is the last control of the Tools
group; "Modules …", "Line weights" and "Accent colour" moved into it. All ribbon pictograms are rendered at the
screen's device pixels (sharp on high-DPI screens). Layout group: the bottom row of the first column holds the
selection pane, PowerPoint's shapes gallery and "Table" (icons only); "Same height", "Same width" and "Same size" sit
left of "Swap positions". About box: "Copyright © 2026 Max Wilfinger".
Later again (maintainer): the first group is called "Basics" and starts with PowerPoint's shapes gallery (icon); the
"Mechanics" menu joins machine elements (module "Machine elements", formerly "Mechanical") and mechanisms
(kinematics), with technical mechanics moved there from the basics and its categories ordered by use (gears, shafts,
bearings, couplings, belt and chain drives, screw drives, springs, fasteners, housings, drive arrows, mechanisms,
joints, links, motion, technical mechanics); the context bar switch moved into Extras; the Layout bottom row holds
PowerPoint's table dropdown, the selection pane and picture insert.

Review group (2026-11-25): the commands that work on the finished drawing sit together at the end of the tab –
*Compatibility* (the drawing-rules check of DPMA, EPO, PCT and USPTO; renamed from its earlier name) and *Compare*
(large), *Import …* and *Export data*; the group and the check have their own pictograms. Same names as in LibreOffice.

Clean slides (2026-11-25): Review ▸ "Clean slides …" asks for the scope (selected elements, current slide, all slides),
the chart mode (normalise, randomise, keep values) and options (rename categories, replace texts, remove metadata, seed);
the engine cleans every unit in one undo step and a report states what changed and the seed. Native PowerPoint charts,
tables, notes, comments and document properties are not touched (scenario `clean-slides`).

Dialogs over the selected element (fixed 2026-11-25): the on-slide hooks leave the mouse and keyboard alone while a
window other than PowerPoint's main window is in front (text prompt, "Change to …" box, message boxes, other programs),
so OK and Cancel of a dialog lying over the selected element work (scenario `dialog-over-unit`).

Importing drawings (Review ▸ Import …, 2026-11-25): an SVG or DXF file becomes one unit of native, editable shapes –
lines, polylines (arcs, curves and bulges flattened into editable points), rectangles (with their corner radius),
ellipses and texts (`VectorImport` in Core). With units (SVG width/height in mm/cm/in, DXF `$INSUNITS`) and when it fits,
the drawing keeps its real size; otherwise it is fitted into the slide. Colours, line types, fills, hatches, blocks and
dimensions are not read. Verified: scenario `vector-import` (80 x 50 mm SVG at real size with a 3 mm corner radius, a
DXF as a second unit). Found on the way and fixed: rounded rectangles of every module now get their radius (PowerPoint's
adjustment; before, PowerPoint's default of a sixth of the short side was used).

Fixes from the maintainer's test (2026-11-25):
- The insert box (Ctrl+Space, "+" with a choice) failed the second time it opened ("Invalid parameter" while drawing
  the list): it disposed the cached thumbnails it had borrowed. It no longer does.
- "+" on a scaled element: the new part takes the element's scale (`Building.SourceScale`: its size against the library
  item it matches) – the scale across the axis at an axis end, the mean of both directions elsewhere, also for quick add;
  a road continues lane for lane. Checked for every element of the library (engine test `BuildAllElementsTests`: 861
  placements and 169 quick adds on elements scaled by 1.5) and in PowerPoint (scenario `scaled-build`).

Data export (Review ▸ Export data, 2026-11-20): offers the domain exports that apply to the selected units or the
slide (bill of materials, connection graph as Mermaid/GraphML, netlist, reference sign list), saves the file and copies
the text to the clipboard. Verified: two equal spur gears and a shaft gave a bill of materials with quantity 2.

Variants (Review ▸ Compare, 2026-11-25): a duplicated slide keeps the elements' ids, so a
"before/after" or "baseline/invention" pair can be compared. The command marks on the current slide what differs from
the previous one (`Variants.Diff` in Core): added elements in green, changed ones (type, view, parameters, text,
position, size or points) in orange, removed ones as a dashed grey frame where they were, plus a legend at the top
right. The marks are plain PowerPoint shapes tagged `ISK_DIFF`; calling the command again removes them. One undo step.
Verified: scenario `variants` (one gear removed, one changed, one added → 3 marks and a legend, removed again).

## Known limits / next steps

- PowerPoint started via `New-Object -ComObject PowerPoint.Application` did not list the freshly registered add-in in
  this test; a normally started PowerPoint did. To be investigated for automated tests.
- Automation calls from other processes arrive on RPC threads; `BeginPlacement` marshals itself to the UI thread.
- Dark theme of bar and pie menu is checked only through rendering tests, not yet in a dark Office.
- Not yet verified on the slide: text prompt dialog, `X`/`Y`/`Shift+R`, pie menu via keyboard.
- Next: style controls (line, fill, arrowheads) on the bar, domain exports (BOM, netlists, topologies).
