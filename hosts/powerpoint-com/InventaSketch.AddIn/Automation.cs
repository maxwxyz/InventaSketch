using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace InventaSketch.AddIn
{
    /// <summary>
    /// Automation object for VBA, scripts and integration tests:
    /// <c>Application.COMAddIns("InventaSketch.AddIn.Connect").Object</c>.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class Automation
    {
        private readonly Connect _connect;

        internal Automation(Connect connect) => _connect = connect;

        /// <summary>Inserts a library item on the current slide; returns the new shape name or "" on failure.</summary>
        public string Insert(string itemId)
        {
            try
            {
                return _connect.InsertItem(itemId)?.Name ?? "";
            }
            catch (Exception ex)
            {
                Log.Error("Automation.Insert " + itemId, ex);
                return "";
            }
        }

        /// <summary>Starts insert-at-pointer for a library item (as the ribbon does); false if no slide is visible.</summary>
        public bool Place(string itemId)
        {
            try
            {
                return _connect.BeginPlacement(itemId);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.Place " + itemId, ex);
                return false;
            }
        }

        /// <summary>Shows or hides the sidebar editor; returns whether it is visible.</summary>
        public bool Editor(bool visible)
        {
            try
            {
                return _connect.ShowEditor(visible);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.Editor", ex);
                return false;
            }
        }

        /// <summary>Runs a script in the sidebar editor (tests); false if the sidebar is not open.</summary>
        public bool SidebarScript(string script)
        {
            try
            {
                return _connect.RunSidebarScript(script);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.SidebarScript", ex);
                return false;
            }
        }

        /// <summary>Visible editor in the active window, its published slide context and last native acknowledgement (JSON).</summary>
        public string SidebarState()
        {
            try { return _connect.SidebarState(); }
            catch (Exception ex) { Log.Error("Automation.SidebarState", ex); return ""; }
        }

        /// <summary>Activates the InventaSketch ribbon tab.</summary>
        public bool ShowTab()
        {
            try
            {
                return _connect.ActivateTab();
            }
            catch (Exception ex)
            {
                Log.Error("Automation.ShowTab", ex);
                return false;
            }
        }

        /// <summary>
        /// Runs a floating-bar or pie-menu command on the selected unit ("dup", "rot90", "flipH", "view:&lt;id&gt;",
        /// "act:&lt;action id&gt;", "anim" …); false if no InventaSketch unit is selected. Runs asynchronously on the UI thread.
        /// </summary>
        public bool Command(string commandId)
        {
            try
            {
                return _connect.RunUnitCommand(commandId);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.Command " + commandId, ex);
                return false;
            }
        }

        /// <summary>Screen rectangle "x,y,w,h" (device pixels) of a shape on the current slide, for UI tests; "" if not visible.</summary>
        public string ScreenRect(string shapeName)
        {
            try
            {
                return _connect.ScreenRectOf(shapeName);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.ScreenRect " + shapeName, ex);
                return "";
            }
        }

        /// <summary>Sets the ISO 128 line group of the current slide (as the ribbon menu "Line weights"); false on failure.</summary>
        public bool SetLineGroup(double group)
        {
            try
            {
                return _connect.ApplyLineGroup(group);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.SetLineGroup", ex);
                return false;
            }
        }

        /// <summary>Sets the accent colour of the current slide (preset id, #rrggbb, "" = original colours); false on failure.</summary>
        public bool SetAccent(string value)
        {
            try
            {
                return _connect.ApplyAccent(value);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.SetAccent", ex);
                return false;
            }
        }

        /// <summary>Sets the colour mode of connection lines on the current slide ("medium", "" = own colours), as the ribbon menu "Colour by medium".</summary>
        public bool SetColorBy(string value)
        {
            try
            {
                return _connect.ApplyColorBy(value);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.SetColorBy", ex);
                return false;
            }
        }

        /// <summary>Inserts the legend of the medium colours used on the current slide ("Colour by medium ▸ Insert legend"); the shape name or "".</summary>
        public string InsertLegend()
        {
            try
            {
                return _connect.InsertMediumLegend()?.Name ?? "";
            }
            catch (Exception ex)
            {
                Log.Error("Automation.InsertLegend", ex);
                return "";
            }
        }

        /// <summary>
        /// Runs a command that asks for a value (an input action such as "act:line.ref" – "Designation …") with
        /// <paramref name="input"/> instead of the prompt; false if no unit is selected.
        /// </summary>
        public bool CommandWithInput(string commandId, string input)
        {
            try
            {
                return _connect.RunUnitCommand(commandId, input);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.CommandWithInput " + commandId, ex);
                return false;
            }
        }

        /// <summary>
        /// The designations on other slides of the selected unit's designations: "W3=2,4;H1=5" (what "Select connected ▸ Same
        /// name" reports and continuation markers show).
        /// </summary>
        public string SameNameElsewhere() => _connect.SameNameElsewhere();

        /// <summary>True once PowerPoint has loaded the InventaSketch ribbon tab (false: the ribbon XML was rejected).</summary>
        public bool RibbonLoaded() => _connect.RibbonLoaded;

        /// <summary>Button ids of the floating bar as last shown, comma-separated (UI tests; no log needed).</summary>
        public string BarIds() => _connect.LastBarIds();

        /// <summary>
        /// Build ports of the InventaSketch unit shapeName (UI tests): one line per free port "id|kind|item ids offered"
        /// (comma separated, best first); "" if none.
        /// </summary>
        public string BuildPorts(string shapeName)
        {
            try
            {
                return _connect.BuildPortsOf(shapeName);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.BuildPorts " + shapeName, ex);
                return "";
            }
        }

        /// <summary>Clean slides without the dialog (UI tests): scope "selection"|"slide"|"presentation", mode "normalised"|"randomised"|"none"; returns the report.</summary>
        public string CleanSlides(string scope, string mode, int seed)
        {
            try
            {
                return _connect.CleanSlidesAuto(scope, mode, seed);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.CleanSlides", ex);
                return "error: " + ex.Message;
            }
        }

        /// <summary>Chart from a picture file onto the current slide (UI tests); returns the note shown to the user.</summary>
        public string ChartFromPicture(string path)
        {
            try
            {
                return _connect.ChartFromPictureFile(path) ?? "";
            }
            catch (Exception ex)
            {
                Log.Error("Automation.ChartFromPicture " + path, ex);
                return "error: " + ex.Message;
            }
        }

        /// <summary>Part key of the InventaSketch unit shapeName at the slide point (xPt, yPt) in points (charts v2), "" if none.</summary>
        public string PartAt(string shapeName, double xPt, double yPt)
        {
            try
            {
                return _connect.PartAtOf(shapeName, xPt, yPt);
            }
            catch (Exception ex)
            {
                Log.Error("Automation.PartAt " + shapeName, ex);
                return "";
            }
        }

        /// <summary>Visible InventaSketch handles of the selected element as last drawn: "id@x,y,r;…" (device pixels).</summary>
        public string Handles() => _connect.LastHandles();

        /// <summary>Sets the slide's symbol size (1, 1.5 or 2) like the More menu does.</summary>
        public bool SetSymbolSize(double factor)
        {
            try { _connect.SetSymbolSize(factor); return true; }
            catch (Exception ex) { Log.Error("Automation.SetSymbolSize", ex); return false; }
        }

        /// <summary>Sets the size of the on-slide controls (1 or 1.25) like More ▸ "Larger controls"; the selection is armed again.</summary>
        public bool SetControlSize(double factor)
        {
            try { _connect.SetControlSize(factor); return true; }
            catch (Exception ex) { Log.Error("Automation.SetControlSize", ex); return false; }
        }

        /// <summary>The selection halo as last drawn: "selected=…; connected=…".</summary>
        public string Halo() => _connect.LastHalo();

        /// <summary>Handles shown at least half right now (progressive disclosure): "id;id;…".</summary>
        public string ShownHandles() => _connect.LastShownHandles();

        /// <summary>Every command of the selected element (bar and pie, all submenus), comma-separated.</summary>
        public string CommandIds() => _connect.LastCommandIds();

        /// <summary>Pie menu entries as last shown: "id	label[	(off)]" per line.</summary>
        public string PieItems() => _connect.LastPieItems();

        /// <summary>Rows of the open bar dropdown as last shown: "id, tab, label[, tab, (current)][, tab, (picture)]" per line.</summary>
        public string DropItems() => _connect.LastDropItems();

        /// <summary>Drag handles (grips) of a shape's element: "key:x,y;…" in slide points.</summary>
        public string DragHandlesOf(string shapeName)
        {
            try { return _connect.DragHandlesOf(shapeName); }
            catch (Exception ex) { Log.Error("Automation.DragHandlesOf " + shapeName, ex); return ""; }
        }

        /// <summary>Imports plotting or drawing code (matplotlib, pgfplots, TikZ) onto the current slide; returns the report.</summary>
        public string ImportCode(string text)
        {
            try { return _connect.ImportCode(text); }
            catch (Exception ex) { Log.Error("Automation.ImportCode", ex); return "error: " + ex.Message; }
        }

        /// <summary>The ribbon's "All caps" toggle on the current selection: sets it and returns the pressed state read back.</summary>
        public bool SetAllCaps(bool on)
        {
            try
            {
                _connect.OnAllCapsToggle(null!, on);
                return _connect.GetAllCapsPressed(null!);
            }
            catch (Exception ex) { Log.Error("Automation.SetAllCaps", ex); return false; }
        }

        /// <summary>Key of the selected chart part ("" = the whole element or no part selection).</summary>
        public string SelectedPart()
        {
            try { return _connect.SelectedPartKey(); }
            catch (Exception ex) { Log.Error("Automation.SelectedPart", ex); return ""; }
        }

        /// <summary>Screen rectangle "x,y,w,h" (device pixels) of the floating bar as last shown; "" if none yet.</summary>
        public string BarRect() => _connect.LastBarRect();

        /// <summary>The plausibility warnings of an element as its value card lists them ("id|text" per line).</summary>
        public string Checks(string shapeName)
        {
            try { return _connect.ChecksOf(shapeName); }
            catch (Exception ex) { Log.Error("Automation.Checks", ex); return ""; }
        }

        /// <summary>Mutes (true) or unmutes a plausibility check in the presentation.</summary>
        public bool MuteCheck(string checkId, bool mute)
        {
            try { return _connect.MuteCheckOf(checkId, mute); }
            catch (Exception ex) { Log.Error("Automation.MuteCheck", ex); return false; }
        }

        /// <summary>Sets the check limits in display units; two empty bounds restore the defaults.</summary>
        public bool SetCheckThreshold(string key, string lower, string upper)
        {
            try { return _connect.SetCheckThresholdOf(key, lower, upper); }
            catch (Exception ex) { Log.Error("Automation.SetCheckThreshold", ex); return false; }
        }

        /// <summary>The selected unit's equations and references as shown in the sources pane.</summary>
        public string ValueSources(string shapeName)
        {
            try { return _connect.ValueSourcesOf(shapeName); }
            catch (Exception ex) { Log.Error("Automation.ValueSources", ex); return ""; }
        }

        /// <summary>Sets the preferred unit of a quantity kind ("pressure", "power" …) in the presentation; empty clears it.</summary>
        public bool SetUnitPreference(string kind, string unit)
        {
            try { return _connect.SetUnitPreferenceOf(kind, unit); }
            catch (Exception ex) { Log.Error("Automation.SetUnitPreference", ex); return false; }
        }

        /// <summary>The calculation sheet of the selection or slide (mode csv, markdown, latex, table); <paramref name="insert"/> also inserts it as a table.</summary>
        public string CalcSheet(string mode, bool insert)
        {
            try { return _connect.CalcSheetText(mode, insert); }
            catch (Exception ex) { Log.Error("Automation.CalcSheet", ex); return ""; }
        }

        /// <summary>Imports a data file's text (CSV/TSV, GeoJSON, GPX) as "Import data …" does; "" on success, else the message.</summary>
        public string ImportData(string fileName, string text)
        {
            try
            {
                return _connect.ImportData(fileName, text) ?? "";
            }
            catch (Exception ex)
            {
                Log.Error("Automation.ImportData", ex);
                return ex.Message;
            }
        }

        /// <summary>Compatibility check of the presentation: one line per finding "slide|severity|rule|shape name" (UI tests).</summary>
        public string PatentCheck(string profileId)
        {
            try
            {
                return string.Join("\n", _connect.RunPatentCheck(profileId).Select(i => i.Slide + "|" + i.Finding.Severity + "|" + i.Finding.RuleId + "|" + (i.ShapeName ?? "")));
            }
            catch (Exception ex)
            {
                Log.Error("Automation.PatentCheck", ex);
                return "error: " + ex.Message;
            }
        }

        /// <summary>Opens (true) or closes (false) the compatibility check window; true if it is open.</summary>
        public bool ShowPatentCheck(bool visible)
        {
            try { return _connect.ShowPatentCheck(visible); }
            catch (Exception ex) { Log.Error("Automation.ShowPatentCheck", ex); return false; }
        }

        /// <summary>Compares the current slide with the previous one (or removes the marks); "" on success, else the message.</summary>
        public string CompareWithPrevious()
        {
            try { return _connect.CompareWithPrevious() ?? ""; }
            catch (Exception ex) { Log.Error("Automation.CompareWithPrevious", ex); return ex.Message; }
        }

        /// <summary>All library item ids, separated by newlines.</summary>
        public string LibraryItems() => string.Join("\n", _connect.LibraryItemIds());

        /// <summary>The library for UI reviews: "id\tcategory\ttype\tmodule\tname" per line.</summary>
        public string LibraryCatalog() => string.Join("\n", _connect.LibraryCatalog());

        // ---- Element values (Calc 2) ----
        public bool SetValueLevel(string level)
        {
            try { return OnSlide.ValueLevelSetting.Parse(level) is { } l && _connect.SetValueLevel(l); }
            catch (Exception ex) { Log.Error("Automation.SetValueLevel", ex); return false; }
        }

        public string ValueLevel()
        {
            try { return OnSlide.ValueLevelSetting.TagOf(_connect.CurrentValueLevel()); }
            catch (Exception ex) { Log.Error("Automation.ValueLevel", ex); return ""; }
        }

        /// <summary>"key|provenance|field[|conflict][|formula]" per row, then "status|…", "conflict|…", "label|on/off".</summary>
        public string Values(string shapeName)
        {
            try { return _connect.ValuesOf(shapeName); }
            catch (Exception ex) { Log.Error("Automation.Values " + shapeName, ex); return ""; }
        }

        public string SetValue(string shapeName, string key, string text)
        {
            try { return _connect.SetValueOf(shapeName, key, text); }
            catch (Exception ex) { Log.Error("Automation.SetValue " + shapeName, ex); return "error: " + ex.Message; }
        }

        public bool ClearValue(string shapeName, string key)
        {
            try { return _connect.ClearValueOf(shapeName, key); }
            catch (Exception ex) { Log.Error("Automation.ClearValue " + shapeName, ex); return false; }
        }

        public bool ShowValues(string shapeName, bool on)
        {
            try { return _connect.ShowValuesOf(shapeName, on); }
            catch (Exception ex) { Log.Error("Automation.ShowValues " + shapeName, ex); return false; }
        }

        public string DragValue(string shapeName, string key, double si, bool preview)
        {
            try { return _connect.DragValueOf(shapeName, key, si, preview); }
            catch (Exception ex) { Log.Error("Automation.DragValue " + shapeName, ex); return ""; }
        }

        public string ValueBadge() => _connect.ValueBadgeState();

        public bool ValueCard(bool close) => _connect.ValueCardOpen(close);

        public string Version() => typeof(Automation).Assembly.GetName().Version.ToString();
    }
}
