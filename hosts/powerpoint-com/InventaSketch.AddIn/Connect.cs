using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows.Forms;
using InventaSketch.AddIn.Interop;
using InventaSketch.Core;
using InventaSketch.Engine;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn
{
    /// <summary>
    /// Entry point of the PowerPoint COM add-in. PowerPoint creates this class through its ProgId and calls
    /// IDTExtensibility2 and IRibbonExtensibility. Ribbon callbacks are invoked via IDispatch and must be public.
    /// Every callback catches all exceptions: exceptions must never reach PowerPoint.
    /// </summary>
    [ComVisible(true)]
    [Guid("1D58D258-A932-4753-9EAA-309C5736FE34")]
    [ProgId("InventaSketch.AddIn.Connect")]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class Connect : IDTExtensibility2, Office.IRibbonExtensibility, Office.ICustomTaskPaneConsumer
    {
        private PowerPoint.Application? _app;
        private Office.IRibbonUI? _ribbon;
        private PatentCheckForm? _patentForm;
        /// <summary>
        /// Module library, built on a worker thread from <see cref="OnConnection"/> (about 0.7 s of cold JIT): Office measures
        /// the start time of add-ins and disables slow ones. Readers wait for it; at startup only a stale ribbon cache does.
        /// </summary>
        private System.Threading.Tasks.Task<Catalog>? _catalog;
        private readonly object _lifecycle = new();
        private Registry? _registry => _catalog?.Result.Registry;
        private List<LibraryCategory> _categories => _catalog?.Result.Categories ?? new List<LibraryCategory>();
        private Lang _lang = Lang.En;

        internal sealed record Catalog(Registry Registry, List<LibraryCategory> Categories);

        internal static Catalog BuildCatalog()
        {
            var registry = ModuleCatalog.CreateDefault();
            var used = new HashSet<string>(registry.Library.Select(i => i.Category));
            return new Catalog(registry, registry.Categories.Where(c => used.Contains(c.Id)).OrderBy(c => c.Order).ToList());
        }
        private readonly Dictionary<string, Bitmap> _images = new();
        private OnSlide.OnSlideController? _onSlide;
        private Office.ICTPFactory? _ctpFactory;
        private readonly Dictionary<int, Sidebar.SidebarBridge> _panes = new();
        private Office.COMAddIn? _comAddIn;
        [ThreadStatic] private static bool _checkingAssembly;

        static Connect()
        {
            // POWERPNT.EXE.config has no binding redirects for our private dependencies. Other add-ins share this event.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveFromAddInDirectory;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static Assembly? ResolveFromAddInDirectory(object? sender, ResolveEventArgs args)
        {
            if (_checkingAssembly) return null;
            _checkingAssembly = true;
            try
            {
                // Framework JIT and reflection binds can omit RequestingAssembly, including the JSON reference
                // first touched by Enum formatting during Office startup. The nearest managed caller still owns it.
                var requester = args.RequestingAssembly ?? CallingAssemblyOfBind();
                if (requester is null || requester.IsDynamic) return null;
                var entry = typeof(Connect).Assembly;
                var directory = AssemblyDirectory(entry);
                if (directory is null || !InAddInChain(requester, entry, directory)) return null;
                var requested = new AssemblyName(args.Name);
                if (!requester.GetReferencedAssemblies().Any(r => SameAssembly(r, requested))) return null;
                var file = Path.Combine(directory, requested.Name + ".dll");
                if (!File.Exists(file) || !SameAssembly(AssemblyName.GetAssemblyName(file), requested)) return null;
                var loaded = Assembly.LoadFrom(file);
                return string.Equals(AssemblyDirectory(loaded), directory, StringComparison.OrdinalIgnoreCase) ? loaded : null;
            }
            catch
            {
                return null;
            }
            finally { _checkingAssembly = false; }
        }

        private static Assembly? CallingAssemblyOfBind()
        {
            var belowHandler = false;
            foreach (var frame in new System.Diagnostics.StackTrace().GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>())
            {
                var method = frame.GetMethod();
                if (method is null) continue;
                if (!belowHandler)
                {
                    belowHandler = method.DeclaringType == typeof(Connect) && method.Name == nameof(ResolveFromAddInDirectory);
                    continue;
                }
                var assembly = method.Module.Assembly;
                if (assembly != typeof(object).Assembly) return assembly;
            }
            return null;
        }

        private static string? AssemblyDirectory(Assembly assembly)
        {
            // In a shadow-copy domain, siblings have separate cache directories but share their deployment directory.
            var path = AppDomain.CurrentDomain.ShadowCopyFiles && Uri.TryCreate(assembly.EscapedCodeBase, UriKind.Absolute, out var uri) && uri.IsFile
                ? uri.LocalPath : assembly.Location;
            return string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
        }

        // A version redirect is intentional. Name, culture and signing identity must still match the declared reference.
        private static bool SameAssembly(AssemblyName a, AssemblyName b) =>
            string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.CultureName ?? "", b.CultureName ?? "", StringComparison.OrdinalIgnoreCase) &&
            // Use the Framework System.Core implementation. Span's SequenceEqual would itself require System.Memory/Unsafe.
            Enumerable.SequenceEqual(a.GetPublicKeyToken() ?? Array.Empty<byte>(), b.GetPublicKeyToken() ?? Array.Empty<byte>());

        private static bool InAddInChain(Assembly requester, Assembly entry, string directory)
        {
            if (requester == entry) return true;
            if (!string.Equals(AssemblyDirectory(requester), directory, StringComparison.OrdinalIgnoreCase)) return false;
            // Dependencies can load normally before requesting a redirect of their own. Follow the reference graph of
            // already loaded assemblies; walking it must never start another bind inside AssemblyResolve.
            var byName = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic)
                .ToLookup(a => a.GetName().Name, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<Assembly> { entry };
            var queue = new Queue<Assembly>();
            queue.Enqueue(entry);
            while (queue.Count > 0)
                foreach (var reference in queue.Dequeue().GetReferencedAssemblies())
                    foreach (var candidate in byName[reference.Name])
                    {
                        if (seen.Contains(candidate) || !SameAssembly(reference, candidate.GetName()) ||
                            !string.Equals(AssemblyDirectory(candidate), directory, StringComparison.OrdinalIgnoreCase)) continue;
                        if (candidate == requester) return true;
                        seen.Add(candidate);
                        queue.Enqueue(candidate);
                    }
            return false;
        }

        // ------------------------------------------------------------------ IDTExtensibility2

        public void OnConnection(object application, int connectMode, object addInInst, ref Array custom)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _app = (PowerPoint.Application)application;
                _lang = DetectLanguage(_app);
                var language = _lang;
                _catalog = System.Threading.Tasks.Task.Run(BuildCatalog);
                // After startup: refresh the ribbon cache and keep Office from disabling the add-in (Slidemax B80).
                _catalog.ContinueWith(t =>
                {
                    if (t.Status != System.Threading.Tasks.TaskStatus.RanToCompletion) { Log.Error("Library", t.Exception); return; }
                    RibbonCache.Store(language, () => new Connect { _lang = language, _catalog = t }.RibbonXml());
                    lock (_lifecycle)
                        if (_catalog == t) Resilience.Apply("startup");
                    Log.Info($"Library ready: {t.Result.Registry.Library.Count} items in {t.Result.Categories.Count} categories, {watch.ElapsedMilliseconds} ms after connect");
                });
                _comAddIn = addInInst as Office.COMAddIn;
                if (_comAddIn is not null) _comAddIn.Object = new Automation(this);
                _onSlide = new OnSlide.OnSlideController(_app, () => _registry!, () => _lang);
                _onSlide.UnitArmed += UnitArmed;
                _onSlide.PlanScaleRequested += SetPlanScale;
                _onSlide.MotionToggled += MotionToggled;
                _app.SlideSelectionChanged += SlideSelectionChanged;
                _app.WindowSelectionChange += WindowSelectionChanged;
                _app.WindowActivate += WindowActivated;
                _app.WindowDeactivate += WindowDeactivated;
                _app.PresentationBeforeSave += BeforeSave;
                _app.AfterPresentationOpen += AdoptUnits;
                _app.PresentationClose += PresentationClosed;
                if (connectMode == 0) OnStartupComplete(ref custom); // ext_cm_AfterStartup: documents may already be open.
                Log.Info($"Connected: InventaSketch {typeof(Connect).Assembly.GetName().Version}, PowerPoint {_app.Version}, "
                    + $"{(Environment.Is64BitProcess ? 64 : 32)} bit, CLR {Environment.Version}, language {_lang}, "
                    + $"mode {connectMode}, {watch.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                Log.Error("OnConnection", ex);
                OnDisconnection(1, ref custom); // Office is still running after a failed connection.
            }
        }

        public void OnDisconnection(int removeMode, ref Array custom)
        {
            var app = _app;
            lock (_lifecycle) _catalog = null;
            if (app is not null)
            {
                // Office can disconnect an event source during shutdown. Still release the remaining subscriptions.
                Cleanup(() => app.SlideSelectionChanged -= SlideSelectionChanged);
                Cleanup(() => app.WindowSelectionChange -= WindowSelectionChanged);
                Cleanup(() => app.WindowActivate -= WindowActivated);
                Cleanup(() => app.WindowDeactivate -= WindowDeactivated);
                Cleanup(() => app.PresentationBeforeSave -= BeforeSave);
                Cleanup(() => app.AfterPresentationOpen -= AdoptUnits);
                Cleanup(() => app.PresentationClose -= PresentationClosed);
            }
            if (_onSlide is { } controller)
            {
                controller.UnitArmed -= UnitArmed;
                controller.PlanScaleRequested -= SetPlanScale;
                controller.MotionToggled -= MotionToggled;
                Cleanup(controller.Dispose);
                _onSlide = null;
            }
            foreach (var key in _panes.Keys.ToArray()) RemovePane(key);
            Cleanup(() => _patentForm?.Close());
            _patentForm = null;
            // At ext_dm_HostShutdown (0), PowerPoint has already closed the automation slot and rejects its setter.
            if (removeMode != 0 && _comAddIn is { } comAddIn) Cleanup(() => comAddIn.Object = null);
            _comAddIn = null;
            _ctpFactory = null;
            _ribbon = null;
            foreach (var b in _images.Values) b.Dispose();
            _images.Clear();
            _app = null;
        }

        private static void Cleanup(Action action)
        {
            try { action(); } catch (Exception ex) { Log.Error("Disconnect from PowerPoint", ex); }
        }

        private void BeforeSave(PowerPoint.Presentation pres, ref bool cancel) => MirrorModels(pres);
        private void MotionToggled() => _ribbon?.InvalidateControl("IskMotion");

        private void UnitArmed(OnSlide.SketchUnit unit)
        {
            try { ActivePane()?.UnitSelected(unit); }
            catch (Exception ex) { Log.Error("Sidebar unit selection", ex); }
        }

        private void SlideSelectionChanged(PowerPoint.SlideRange range)
        {
            try
            {
                InvalidateSlideStyle();
                if (ActivePane() is { } bridge && bridge.Pane.Visible) bridge.PushCurrentSelection();
            }
            catch (Exception ex) { Log.Error("Slide change", ex); }
        }

        private void WindowSelectionChanged(PowerPoint.Selection selection)
        {
            try
            {
                if (ActivePane() is { } bridge && bridge.Pane.Visible && bridge.Window.View.Slide is PowerPoint.Slide slide)
                    bridge.SlideUnits(slide);
                _ribbon?.InvalidateControl("IskAllCaps");
            }
            catch (Exception ex) { Log.Error("Window selection", ex); }
        }

        private void WindowActivated(PowerPoint.Presentation pres, PowerPoint.DocumentWindow window)
        {
            try
            {
                if (_panes.Count != 0 && _app is not null)
                {
                    var open = new HashSet<int>();
                    foreach (PowerPoint.DocumentWindow existing in _app.Windows) open.Add(existing.HWND);
                    foreach (var key in _panes.Keys.Where(key => !open.Contains(key)).ToArray()) RemovePane(key);
                }
                if (PaneFor(window) is { } bridge && bridge.Pane.Visible) bridge.PushCurrentSelection();
                _ribbon?.InvalidateControl("IskEditor");
                InvalidateSlideStyle();
            }
            catch (Exception ex) { Log.Error("Activate document window", ex); }
        }

        private void WindowDeactivated(PowerPoint.Presentation pres, PowerPoint.DocumentWindow window)
        {
            try { PaneFor(window)?.InvalidateContext(); }
            catch (Exception ex) { Log.Error("Deactivate document window", ex); }
        }

        private void PresentationClosed(PowerPoint.Presentation pres)
        {
            try
            {
                OnSlide.ThresholdHistory.Close(pres);
                foreach (var key in _panes.Where(p => p.Value.Presentation.Equals(pres)).Select(p => p.Key).ToArray())
                    RemovePane(key);
            }
            catch (Exception ex) { Log.Error("Close document panes", ex); }
        }

        public void OnAddInsUpdate(ref Array custom) { }

        public void OnStartupComplete(ref Array custom)
        {
            try
            {
                if (_app is null) return;
                foreach (PowerPoint.Presentation pres in _app.Presentations) AdoptUnits(pres);
            }
            catch (Exception ex) { Log.Error("Adopt units at startup", ex); }
        }

        private static void MirrorModels(PowerPoint.Presentation pres)
        {
            try
            {
                OnSlide.ThresholdHistory.BeforeSave(pres);
                var n = OnSlide.DocumentMirror.Write(pres);
                if (n > 0) Log.Info($"Mirrored {n} unit models into document properties");
            }
            catch (Exception ex) { Log.Error("Mirror unit models", ex); }
        }

        private static void AdoptUnits(PowerPoint.Presentation pres)
        {
            try
            {
                var n = OnSlide.DocumentMirror.Adopt(pres);
                if (n > 0) Log.Info($"Adopted {n} units drawn by LibreOffice");
            }
            catch (Exception ex) { Log.Error("Adopt units", ex); }
        }

        public void OnBeginShutdown(ref Array custom) => Resilience.Apply("shutdown");

        /// <summary>
        /// Writes the ribbon cache for both languages (called by install.ps1 right after registering, so even the first
        /// start after an install does not wait for the library). Returns the number of files written.
        /// </summary>
        public static int WarmRibbonCache()
        {
            var connect = new Connect { _catalog = System.Threading.Tasks.Task.FromResult(BuildCatalog()) };
            var n = 0;
            foreach (var lang in new[] { Lang.De, Lang.En })
            {
                connect._lang = lang;
                if (RibbonCache.Store(lang, () => connect.RibbonXml(), force: true)) n++;
            }
            return n;
        }

        private static Lang DetectLanguage(PowerPoint.Application app)
        {
            try
            {
                var lcid = app.LanguageSettings.get_LanguageID(Office.MsoAppLanguageID.msoLanguageIDUI);
                return (lcid & 0x3FF) == 0x07 ? Lang.De : Lang.En;
            }
            catch
            {
                return Language.FromCurrentCulture();
            }
        }

        // ------------------------------------------------------------------ Ribbon (generated from the module library)

        public string GetCustomUI(string ribbonId)
        {
            try
            {
                // Startup: the cached ribbon of this build and language, so PowerPoint does not wait for the library.
                return RibbonCache.Load(_lang) ?? RibbonXml();
            }
            catch (Exception ex)
            {
                Log.Error("GetCustomUI", ex);
                return "<customUI xmlns=\"http://schemas.microsoft.com/office/2009/07/customui\"/>";
            }
        }

        private static string X(string s) => SecurityElement.Escape(s) ?? "";
        /// <summary>Ribbon label: "&" marks an access key in Office labels, so a literal ampersand is doubled.</summary>
        private static string L(string s) => X(s.Replace("&", "&&"));

        /// <summary>
        /// One group per module, one gallery per library category (thumbnail grid, tooltip = name), then the tools group.
        /// New modules and categories appear without changing this code.
        /// </summary>
        /// <summary>
        /// Ribbon groups in order: one "Annotate" group right after the tools (annotation, figures and basic
        /// shapes: the things every sketch needs), then one group per domain module. New modules appear automatically.
        /// </summary>
        /// <summary>Modules shown in another module's ribbon menu (partner → host), e.g. building services with floor plans.</summary>
        internal static readonly IReadOnlyDictionary<string, string> SharedMenu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["building-services"] = "architecture",
            // Machine elements and linkages (gears, shafts, bearings … and joints, links, mechanisms): one menu.
            ["kinematics"] = "mechanical",
            // Fluid power (ISO 1219) with process and thermal engineering (ISO 10628): one menu, two sections; the symbols
            // stay separate because the standards draw pumps, valves and lines differently (maintainer 2026-11-25).
            ["fluid"] = "process",
            // Electrical installation and distribution boards with electrical engineering and electronics: one menu
            // (maintainer 2026-11-26: "should switchgear not be part of electrical?").
            ["switchgear"] = "electrical",
        };

        /// <summary>Categories shown in another module's menu (category → module whose menu shows it).</summary>
        internal static readonly IReadOnlyDictionary<string, string> CategoryMenu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Forces, moments, supports, beams, springs: technical mechanics belongs to the mechanics menu, not to the basics.
            ["ann.mechanics"] = "mechanical",
        };

        /// <summary>
        /// Category order inside a shared menu, most used first (maintainer 2026-11-25: "the order inside is not optimised
        /// yet"); categories not listed follow in their module order.
        /// </summary>
        internal static readonly string[] MenuCategoryOrder =
        {
            "mech.gears", "mech.shafts", "mech.bearings", "mech.couplings", "mech.drives", "mech.screwdrives", "mech.springs",
            "mech.fasteners", "mech.housings", "mech.arrows",
            "kin.mechanisms", "kin.joints", "kin.links", "kin.motion",
            "ann.mechanics",
        };

        /// <summary>The module whose menu shows category <paramref name="c"/>.</summary>
        private static string MenuModuleOf(LibraryCategory c) => CategoryMenu.TryGetValue(c.Id, out var m) ? m : c.ModuleId;

        /// <summary>Label of a host module's menu when it shares it with partners.</summary>
        internal static readonly IReadOnlyDictionary<string, I18nText> SharedMenuLabels = new Dictionary<string, I18nText>(StringComparer.Ordinal)
        {
            ["architecture"] = new I18nText("Building & services", "Gebäude & TGA"),
            ["mechanical"] = new I18nText("Mechanics", "Mechanik"),
            ["process"] = new I18nText("Process & fluid", "Verfahrens- & Fluidtechnik"),
            ["electrical"] = new I18nText("Electrical & installation", "Elektro & Installation"),
        };

        private List<(string Label, List<IModule> Modules)> RibbonGroups()
        {
            var modules = (_registry?.Modules ?? Array.Empty<IModule>()).Where(mod => _categories.Any(c => c.ModuleId == mod.Id)).ToList();
            var annotate = new[] { "annotation", "patent", "basic" };
            var order = new[] { "mechanical", "kinematics", "electrical", "switchgear", "machines", "automotive", "architecture", "diagrams" };
            var groups = new List<(string, List<IModule>)>();
            var first = modules.Where(mod => Array.IndexOf(annotate, mod.Id) >= 0).OrderBy(mod => Array.IndexOf(annotate, mod.Id)).ToList();
            // The first group holds the basics: PowerPoint's shapes, lines and arrows, labels, dimensions, hatching, figure marks.
            if (first.Count > 0) groups.Add((T("Basics", "Grundlagen"), first));
            foreach (var mod in modules.Where(mod => Array.IndexOf(annotate, mod.Id) < 0 && !SharedMenu.ContainsKey(mod.Id))
                         .OrderBy(mod => Array.IndexOf(order, mod.Id) is var i && i >= 0 ? i : order.Length))
            {
                // Modules drawn on the same drawing share one menu (floor plans and building services: one plan).
                var partners = modules.Where(x => SharedMenu.TryGetValue(x.Id, out var host) && host == mod.Id).ToList();
                var label = partners.Count > 0 && SharedMenuLabels.TryGetValue(mod.Id, out var shared) ? shared.Get(_lang) : mod.Name.Get(_lang);
                groups.Add((label, new List<IModule> { mod }.Concat(partners).ToList()));
            }
            // A partner whose host module is not loaded gets its own menu.
            foreach (var mod in modules.Where(mod => SharedMenu.TryGetValue(mod.Id, out var host) && !modules.Any(x => x.Id == host)))
                groups.Add((mod.Name.Get(_lang), new List<IModule> { mod }));
            return groups;
        }
        private string RibbonXml()
        {
            var sb = new StringBuilder();
            sb.Append("<customUI xmlns=\"http://schemas.microsoft.com/office/2009/07/customui\" onLoad=\"OnRibbonLoad\"><ribbon><tabs>");
            sb.Append("<tab id=\"IskTab\" label=\"InventaSketch\">");
            AppendStructureGroup(sb);
            sb.Append("<group id=\"IskTools\" getImage=\"GetLogoImage\" label=\"").Append(L(T("Tools", "Werkzeuge"))).Append("\">");
            sb.Append("<button id=\"IskSearch\" showLabel=\"false\" label=\"").Append(L(T("Search & insert", "Suchen & einfügen"))).Append("\" size=\"large\" imageMso=\"FindDialog\" onAction=\"OnSearchInsert\" screentip=\"")
              .Append(X(T("Search & insert (Ctrl+Space)", "Suchen & einfügen (Strg+Leertaste)"))).Append("\" supertip=\"").Append(X(T("Type a name or keyword; with a selection the parts that fit it come first.", "Namen oder Stichwort tippen; mit Auswahl kommen zuerst die passenden Teile."))).Append("\" />");
            sb.Append("<toggleButton id=\"IskEditor\" showLabel=\"false\" label=\"").Append(L(T("Editor", "Editor"))).Append("\" size=\"large\" imageMso=\"ControlsGallery\" getPressed=\"GetEditorPressed\" onAction=\"OnEditorToggle\" screentip=\"")
              .Append(X(T("Sidebar editor", "Seitenleisten-Editor"))).Append("\" supertip=\"").Append(X(T("Library, stage and properties in a side panel; changes appear on the slide immediately.", "Bibliothek, Bühne und Eigenschaften in der Seitenleiste; Änderungen erscheinen sofort auf der Folie."))).Append("\" />");
            sb.Append("<toggleButton id=\"IskSnap\" showLabel=\"false\" label=\"").Append(L(T("Snap", "Einrasten"))).Append("\" imageMso=\"SnapToGrid\" getPressed=\"GetTogglePressed\" onAction=\"OnToggle\" supertip=\"")
              .Append(X(T("Magnetic snapping: gear mesh, axes, points and alignment. Hold Alt to move freely.", "Magnetisches Einrasten: Zahneingriff, Achsen, Punkte und Fluchtlinien. Alt gedrückt halten für freies Bewegen."))).Append("\" />");
            sb.Append("<toggleButton id=\"IskAnchor\" showLabel=\"false\" label=\"").Append(L(T("Anchor", "Verankern"))).Append("\" getImage=\"GetAnchorImage\" getPressed=\"GetTogglePressed\" onAction=\"OnToggle\" supertip=\"")
              .Append(X(T("Line ends snapped to another element stay attached and follow when it is moved, rotated or resized. Moving the line itself detaches its ends.", "Eingerastete Linienenden bleiben am Element verankert und folgen, wenn es verschoben, gedreht oder skaliert wird. Wird die Linie selbst verschoben, lösen sich ihre Enden."))).Append("\" />");
            sb.Append("<toggleButton id=\"IskMotion\" showLabel=\"false\" label=\"").Append(L(T("Move", "Bewegen"))).Append("\" getImage=\"GetMotionImage\" getPressed=\"GetTogglePressed\" onAction=\"OnToggle\" supertip=\"")
              .Append(X(T("Motion mode: dragging turns gear trains and linkages the way they can move (gears turn with their ratios, planets orbit, centre distances stay). Off: dragging edits.", "Bewegungsmodus: Ziehen dreht Getriebe und Koppelgetriebe so, wie sie sich bewegen können (Räder drehen mit ihrer Übersetzung, Planeten laufen um, Achsabstände bleiben). Aus: Ziehen bearbeitet."))).Append("\" />");
            // A toggle (maintainer 2026-11-25): pressed while the current slide is black and white; new elements take it.
            sb.Append("<toggleButton id=\"IskMonochrome\" showLabel=\"false\" label=\"").Append(L(T("Black & white", "Schwarz-Weiß"))).Append("\" imageMso=\"PictureRecolorBlackAndWhite\" getPressed=\"GetMonochromePressed\" onAction=\"OnMonochromeToggle\" supertip=\"")
              .Append(X(T("Shows the InventaSketch elements of this slide in black and white: fills, text and highlighters included; elements inserted later take it too. Click again to restore the colours.", "Zeigt die InventaSketch-Elemente dieser Folie schwarz-weiß, einschließlich Füllungen, Text und Markierungen; später eingefügte Elemente übernehmen es. Erneut klicken stellt die Farben wieder her."))).Append("\" />");
            AppendToolsMenu(sb);
            sb.Append("</group>");
            if (_registry is not null)
            {
                var m = 0;
                var elementsOpen = false;
                void Gallery(LibraryCategory c, int i, bool inMenu, bool compact)
                {
                    // Inside a menu, galleries take no size/showLabel attributes (the menu shows their labels).
                    sb.Append("<gallery id=\"IskCat_").Append(i).Append("\" label=\"").Append(L(GalleryShortLabel(c))).Append('"').Append(" getVisible=\"GetModuleVisible\"");
                    if (!inMenu) sb.Append(" size=\"normal\" showLabel=\"").Append(compact ? "false" : "true").Append('"');
                    sb.Append(" getImage=\"GetCategoryImage\" columns=\"6\" itemWidth=\"40\" itemHeight=\"40\" showItemLabel=\"false\"")
                      .Append(" screentip=\"").Append(X(GalleryLabel(c))).Append("\" supertip=\"")
                      .Append(X(T("Pick an element: it is inserted in the middle of the visible slide and selected; drag it where it belongs (it snaps to other elements).",
                          "Element wählen: Es wird in der Mitte der sichtbaren Folie eingefügt und ausgewählt; dann an seinen Platz ziehen (rastet an anderen Elementen ein)."))).Append('"')
                      .Append(" getItemCount=\"GetItemCount\" getItemImage=\"GetGalleryItemImage\" getItemScreentip=\"GetItemScreentip\"")
                      .Append(" getItemID=\"GetGalleryItemId\" onAction=\"OnGalleryAction\" />");
                }
                foreach (var (label, mods) in RibbonGroups())
                {
                    var ids = mods.Select(mod => mod.Id).ToList();
                    // Categories merged into another one's gallery get no gallery of their own.
                    var cats = _categories.Select((c, i) => (c, i)).Where(x => ids.Contains(MenuModuleOf(x.c)) && !MergedInto.ContainsKey(x.c.Id))
                        .OrderBy(x => Array.IndexOf(MenuCategoryOrder, x.c.Id) is var k && k >= 0 ? k : MenuCategoryOrder.Length)
                        .ThenBy(x => ids.IndexOf(MenuModuleOf(x.c))).ToList();
                    if (cats.Count == 0) continue;
                    if (m == 0)
                    {
                        // "Annotate" stays open as a group; many categories show icons only (name in the tooltip).
                        sb.Append("<group id=\"IskMod_").Append(m++).Append("\" getImage=\"GetGroupImage\" label=\"").Append(L(label)).Append("\">");
                        // PowerPoint's own shapes first, as an icon (maintainer 2026-11-25).
                        sb.Append("<control idMso=\"ShapesInsertGallery\" showLabel=\"false\" />");
                        // PowerPoint's table dropdown right under the shapes (maintainer 2026-11-25).
                        // An own menu (same width as the other dropdowns, maintainer 2026-11-25) around PowerPoint's table commands.
                        sb.Append("<menu id=\"IskTableMenu\" showLabel=\"false\" label=\"").Append(L(T("Table", "Tabelle"))).Append("\" imageMso=\"TableInsert\" screentip=\"").Append(X(T("Insert a table", "Tabelle einf\u00fcgen"))).Append("\">")
                          .Append("<control idMso=\"TableInsertGallery\" />")
                          .Append("<control idMso=\"TableInsert\" />")
                          .Append("<control idMso=\"TableDrawTable\" />")
                          .Append("<control idMso=\"TableExcelSpreadsheetInsert\" />")
                          .Append("</menu>");
                        // Icons only, like the shapes and table dropdowns (maintainer 2026-11-25); the short name is the
                        // label for screen readers and the full category list the screentip.
                        foreach (var (c, i) in cats) Gallery(c, i, inMenu: false, compact: true);
                        sb.Append("</group>");
                        // Formatting groups (like Slidemax) right after "Annotate", before the domain modules.
                        AppendFormattingGroups(sb);
                        continue;
                    }
                    // Domain modules: one large menu each in the "Elements" group, so the tab fits on laptop screens.
                    if (!elementsOpen)
                    {
                        sb.Append("<group id=\"IskElements\" getImage=\"GetPaintedImage\" label=\"").Append(L(T("Elements", "Elemente"))).Append("\">");
                        elementsOpen = true;
                    }
                    sb.Append("<menu id=\"IskMod_").Append(m++).Append("\" label=\"").Append(L(label)).Append("\" size=\"large\" itemSize=\"normal\" getImage=\"GetGroupImage\" getVisible=\"GetModuleVisible\">");
                    // A shared menu shows each module's part under its own title (e.g. "Fluid power" and "Process & thermal").
                    string? lastModule = null;
                    var shared = mods.Count > 1;
                    foreach (var (c, i) in cats)
                    {
                        var owner = c.ModuleId;
                        if (shared && owner != lastModule && mods.FirstOrDefault(x => x.Id == owner) is { } section)
                            sb.Append("<menuSeparator id=\"IskSec_").Append(i).Append("\" title=\"").Append(L(section.Name.Get(_lang))).Append("\" />");
                        lastModule = owner;
                        Gallery(c, i, inMenu: true, compact: false);
                    }
                    sb.Append("</menu>");
                }
                if (elementsOpen) sb.Append("</group>");
                if (m == 0) AppendFormattingGroups(sb);
            }
            else AppendFormattingGroups(sb);
            sb.Append("</tab></tabs></ribbon></customUI>");
            return sb.ToString();
        }

        /// <summary>
        /// The "Extras" menu of the tools group (like Slidemax's tools menu): insert symbol, decimal separator, proofing
        /// language, send and save slides, show/hide modules.
        /// </summary>
        /// <summary>"Line weights": the ISO 128 line groups for the InventaSketch elements of the slide.</summary>
        private void AppendLineGroupMenu(StringBuilder sb)
        {
            sb.Append("<menu id=\"IskLineGroup\" label=\"").Append(L(T("Line weights", "Linienstärken"))).Append("\" getImage=\"GetLineGroupImage\" supertip=\"")
              .Append(X(T("ISO 128 line group for every InventaSketch element of this slide (thick lines; thin lines are half as wide). New elements on the slide take it too.",
                          "ISO-128-Liniengruppe für alle InventaSketch-Elemente dieser Folie (breite Linien; schmale Linien sind halb so breit). Neue Elemente auf der Folie übernehmen sie."))).Append("\">");
            foreach (var g in Style.LineGroups)
            {
                var mm = g.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
                var name = Math.Abs(g - Style.DesignLineGroup) < 1e-9 ? T(" (standard)", " (Standard)") : g < Style.DesignLineGroup ? T(" (fine)", " (fein)") : T(" (bold)", " (kräftig)");
                sb.Append("<toggleButton id=\"IskLineGroup").Append(mm.Replace('.', '_')).Append("\" tag=\"").Append(mm).Append("\" label=\"")
                  .Append(L((_lang == Lang.De ? mm.Replace('.', ',') : mm) + " mm" + name)).Append("\" getPressed=\"GetLineGroupPressed\" onAction=\"OnLineGroup\" />");
            }
            sb.Append("</menu>");
        }

        /// <summary>"Symbol size": ×1 / ×1.5 / ×2 for every standard symbol of the slide (UX review 2026-11-25, F2).</summary>
        private void AppendSymbolSizeMenu(StringBuilder sb)
        {
            sb.Append("<menu id=\"IskSymbolSize\" label=\"").Append(L(T("Symbol size", "Symbolgröße"))).Append("\" imageMso=\"ShapeSizeDialog\" supertip=\"")
              .Append(X(T("Size of the standard symbols on this slide (fluid, electrical, joints, plan symbols …): larger symbols stay clear of PowerPoint's selection handles. New symbols take it too; parameters do not change.",
                          "Größe der Normsymbole auf dieser Folie (Fluid, Elektro, Gelenke, Plansymbole …): größere Symbole bleiben frei von PowerPoints Auswahlgriffen. Neue Symbole übernehmen sie; Parameter ändern sich nicht."))).Append("\">");
            foreach (var k in OnSlide.SymbolSize.Factors)
            {
                var txt = "×" + (_lang == Lang.De ? k.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') : k.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
                var name = Math.Abs(k - 1) < 1e-9 ? T(" (standard)", " (Norm)") : "";
                sb.Append("<toggleButton id=\"IskSymbols").Append(k.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_')).Append("\" tag=\"")
                  .Append(k.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append("\" label=\"").Append(L(txt + name)).Append("\" getPressed=\"GetSymbolSizePressed\" onAction=\"OnSymbolSize\" />");
            }
            sb.Append("</menu>");
        }

        public bool GetSymbolSizePressed(Office.IRibbonControl control)
        {
            try
            {
                if (_app is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return false;
                return double.TryParse(control.Tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k)
                    && Math.Abs(OnSlide.SlideStyle.Current(slide).Symbols - k) < 1e-6;
            }
            catch (Exception ex) { Log.Error("GetSymbolSizePressed", ex); return false; }
        }

        public void OnSymbolSize(Office.IRibbonControl control, bool pressed)
        {
            if (double.TryParse(control.Tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k)) SetSymbolSize(k);
        }

        /// <summary>Scales every symbol of the current slide to the factor <paramref name="k"/> (one undo step) and stores it.</summary>
        internal void SetSymbolSize(double k)
        {
            try
            {
                if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return;
                var style = OnSlide.SlideStyle.Current(slide);
                var ratio = k / style.Symbols;
                _app.StartNewUndoEntry();
                OnSlide.SlideStyle.Write(slide, style with { Symbols = k });
                var changed = 0;
                if (Math.Abs(ratio - 1) > 1e-9)
                    foreach (var u in OnSlide.SketchUnits.All(slide))
                    {
                        var ids = OnSlide.SymbolSize.SymbolIds(_registry, u.Doc);
                        if (ids.Count == 0) continue;
                        var doc = Edits.Update(u.Doc, ids, o => OnSlide.SymbolSize.Scale(o, ratio));
                        OnSlide.SketchUnits.Replace(slide, u, doc, _registry, _lang);
                        changed++;
                    }
                Log.Info($"Symbol size ×{k} for {changed} unit(s)");
                foreach (var f in OnSlide.SymbolSize.Factors)
                    _ribbon?.InvalidateControl("IskSymbols" + f.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_'));
            }
            catch (Exception ex) { Log.Error("SetSymbolSize", ex); }
        }

        /// <summary>
        /// "Values": the value level of the presentation (Calc 2, engineering-calculations.md section 1.1) – Quick sketch
        /// (default, nothing new on the slide), Explore, Engineer; the current one is pressed.
        /// </summary>
        private void AppendValueLevelMenu(StringBuilder sb)
        {
            sb.Append("<menu id=\"IskValueLevel\" label=\"").Append(L(T("Values", "Werte"))).Append("\" imageMso=\"CalculatorInsert\" supertip=\"")
              .Append(X(T("How element values show in this presentation: Quick sketch shows nothing new; Explore and Engineer add the Values button, the value card with formulas and conflict marks.",
                          "Wie Elementwerte in dieser Präsentation erscheinen: Schnellskizze zeigt nichts Neues; Erkunden und Ingenieur ergänzen die Werte-Schaltfläche, die Werte-Karte mit Formeln und Hinweise auf Widersprüche."))).Append("\">");
            foreach (var level in OnSlide.ValueLevelSetting.Levels)
            {
                var tag = OnSlide.ValueLevelSetting.TagOf(level);
                sb.Append("<toggleButton id=\"IskValues_").Append(tag).Append("\" tag=\"").Append(tag).Append("\" label=\"").Append(L(OnSlide.ValueLevelSetting.Label(level, _lang)))
                  .Append("\" supertip=\"").Append(X(OnSlide.ValueLevelSetting.Hint(level, _lang))).Append("\" getPressed=\"GetValueLevelPressed\" onAction=\"OnValueLevel\" />");
            }
            // Preferred display units of the presentation (Calc 6): one group per quantity, the first unit is the default.
            sb.Append("<menuSeparator id=\"IskUnitsSep\" title=\"").Append(L(T("Show values in", "Werte anzeigen in"))).Append("\" />");
            var k = 0;
            foreach (var (kind, units) in OnSlide.ValueDocSettings.Offered)
            {
                var name = Quantities.Get(kind)?.Name.Get(_lang) ?? kind;
                foreach (var unit in units)
                    sb.Append("<toggleButton id=\"IskUnit_").Append(k++).Append("\" tag=\"").Append(X(kind + "=" + unit)).Append("\" label=\"").Append(L(name + ": " + unit))
                      .Append("\" getPressed=\"GetUnitPrefPressed\" onAction=\"OnUnitPref\" />");
            }
            sb.Append("</menu>");
        }

        /// <summary>The preferred unit toggles: pressed when the tag's unit is the presentation's choice (the first unit when none is set).</summary>
        public bool GetUnitPrefPressed(Office.IRibbonControl control)
        {
            try
            {
                var kv = (control.Tag ?? "").Split(new[] { '=' }, 2);
                if (kv.Length != 2 || _app is null) return false;
                PowerPoint.Presentation? p = null;
                try { p = _app.ActivePresentation; } catch { /* none open */ }
                var current = OnSlide.ValueDocSettings.UnitOf(p, kv[0]) ?? OnSlide.ValueDocSettings.Offered.First(o => o.Kind == kv[0]).Units[0];
                return current == kv[1];
            }
            catch (Exception ex) { Log.Error("GetUnitPrefPressed", ex); return false; }
        }

        public void OnUnitPref(Office.IRibbonControl control, bool pressed)
        {
            try
            {
                var kv = (control.Tag ?? "").Split(new[] { '=' }, 2);
                if (kv.Length != 2 || _app is null) return;
                PowerPoint.Presentation p;
                try { p = _app.ActivePresentation; } catch { return; }
                var isDefault = OnSlide.ValueDocSettings.Offered.First(o => o.Kind == kv[0]).Units[0] == kv[1];
                OnSlide.ValueDocSettings.SetUnit(p, kv[0], isDefault ? null : kv[1]);
                Log.Info("Unit preference: " + kv[0] + " = " + kv[1]);
                _ribbon?.Invalidate();
                _onSlide?.OnUi(() => { _onSlide.LevelChanged(); return true; });
            }
            catch (Exception ex) { Log.Error("OnUnitPref", ex); }
        }

        public bool GetValueLevelPressed(Office.IRibbonControl control)
        {
            try
            {
                return OnSlide.ValueLevelSetting.Parse(control.Tag) is { } level && CurrentValueLevel() == level;
            }
            catch (Exception ex) { Log.Error("GetValueLevelPressed", ex); return false; }
        }

        public void OnValueLevel(Office.IRibbonControl control, bool pressed)
        {
            // A pressed level clicked again stays (a level is always chosen).
            if (OnSlide.ValueLevelSetting.Parse(control.Tag) is { } level) SetValueLevel(level);
            else _ribbon?.InvalidateControl(control.Id);
        }

        /// <summary>The value level of the active presentation (Quick sketch when none is open).</summary>
        internal ValueLevel CurrentValueLevel()
        {
            if (_app is null) return ValueLevel.QuickSketch;
            PowerPoint.Presentation? presentation = null;
            try { presentation = _app.ActivePresentation; } catch { /* none open */ }
            return OnSlide.ValueLevelSetting.Read(presentation, CurrentSlide(_app));
        }

        /// <summary>Sets the value level of the active presentation (a presentation tag), refreshes the menu and the bar.</summary>
        internal bool SetValueLevel(ValueLevel level)
        {
            try
            {
                if (_app is null) return false;
                PowerPoint.Presentation presentation;
                try { presentation = _app.ActivePresentation; } catch { return false; }
                OnSlide.ValueLevelSetting.Write(presentation, level);
                Log.Info("Value level: " + level);
                foreach (var l in OnSlide.ValueLevelSetting.Levels) _ribbon?.InvalidateControl("IskValues_" + OnSlide.ValueLevelSetting.TagOf(l));
                _onSlide?.OnUi(() => { _onSlide.LevelChanged(); return true; });
                return true;
            }
            catch (Exception ex) { Log.Error("SetValueLevel", ex); return false; }
        }

        /// <summary>"Accent colour": one colour for the coloured parts of every InventaSketch element of the slide.</summary>
        private void AppendAccentMenu(StringBuilder sb)
        {
            sb.Append("<menu id=\"IskAccent\" label=\"").Append(L(T("Accent colour", "Akzentfarbe"))).Append("\" imageMso=\"ShapeFillColorPicker\" supertip=\"")
              .Append(X(T("One colour for the coloured parts of every InventaSketch element of this slide (hue and saturation; pale stays pale, black and grey stay). New elements on the slide take it too.",
                          "Eine Farbe für die farbigen Teile aller InventaSketch-Elemente dieser Folie (Farbton und Sättigung; Helles bleibt hell, Schwarz und Grau bleiben). Neue Elemente auf der Folie übernehmen sie."))).Append("\">");
            sb.Append("<toggleButton id=\"IskAccentNone\" tag=\"none\" label=\"").Append(L(T("Original colours", "Originalfarben"))).Append("\" getPressed=\"GetAccentPressed\" onAction=\"OnAccent\" />");
            foreach (var (id, _, name) in Accents.Presets)
                sb.Append("<toggleButton id=\"IskAccent_").Append(id).Append("\" tag=\"").Append(id).Append("\" label=\"").Append(L(name.Get(_lang))).Append("\" getPressed=\"GetAccentPressed\" onAction=\"OnAccent\" />");
            sb.Append("</menu>");
        }

        /// <summary>
        /// "Colour by medium": a dropdown of the slide's display mode for connection lines (off / by medium, <see cref="LineMedia"/>)
        /// and a legend of the colours used on the slide.
        /// </summary>
        private void AppendColorByMenu(StringBuilder sb)
        {
            sb.Append("<menu id=\"IskColorBy\" label=\"").Append(L(T("Colour by medium", "Farbe nach Medium"))).Append("\" imageMso=\"ShapeOutlineColorPicker\" supertip=\"")
              .Append(X(T("Colours the cables, wires, pipes and ducts of this slide by medium and role: L1 brown, L2 black, L3 grey, N blue, PE green-yellow (IEC 60445); DC + red, − blue; bus and signal lines; heating flow red, return blue; hot and cold water; hydraulic pressure, return, pilot and drain lines; process lines by fluid (DIN 2403). The elements keep their own colours: switch it off to restore them.",
                          "Färbt Kabel, Leitungen, Rohre und Kanäle dieser Folie nach Medium und Funktion: L1 braun, L2 schwarz, L3 grau, N blau, PE grün-gelb (IEC 60445); Gleichstrom + rot, − blau; Bus- und Signalleitungen; Heizung Vorlauf rot, Rücklauf blau; Warm- und Kaltwasser; Hydraulik Druck-, Rücklauf-, Steuer- und Leckölleitungen; Prozessleitungen nach Stoff (DIN 2403). Die Elemente behalten ihre eigenen Farben: Ausschalten stellt sie wieder her."))).Append("\">");
            sb.Append("<toggleButton id=\"IskColorByOff\" tag=\"off\" label=\"").Append(L(T("Off (own colours)", "Aus (eigene Farben)"))).Append("\" getPressed=\"GetColorByPressed\" onAction=\"OnColorBy\" />");
            sb.Append("<toggleButton id=\"IskColorByMedium\" tag=\"medium\" label=\"").Append(L(T("By medium", "Nach Medium"))).Append("\" getPressed=\"GetColorByPressed\" onAction=\"OnColorBy\" />");
            sb.Append("<menuSeparator id=\"IskColorBySep\" />");
            sb.Append("<button id=\"IskColorLegend\" label=\"").Append(L(T("Insert legend", "Legende einfügen"))).Append("\" onAction=\"OnToolsMenu\" supertip=\"")
              .Append(X(T("Inserts a legend of the medium colours used on this slide (one line and name per colour, with its source).",
                          "Fügt eine Legende der auf dieser Folie verwendeten Medienfarben ein (je Farbe eine Linie und ihr Name, mit Quelle)."))).Append("\" />");
            sb.Append("</menu>");
        }

        public bool GetColorByPressed(Office.IRibbonControl control)
        {
            try
            {
                var current = _app is not null && CurrentSlide(_app) is PowerPoint.Slide slide ? OnSlide.SlideStyle.Current(slide).ColorBy : null;
                return control.Tag == "medium" ? current == LineMedia.ByMedium : current is null;
            }
            catch { return false; }
        }

        public void OnColorBy(Office.IRibbonControl control, bool pressed)
        {
            // A dropdown: the chosen mode stays chosen when clicked again.
            try { ApplyColorBy(control.Tag == "medium" ? LineMedia.ByMedium : ""); }
            catch (Exception ex) { Log.Error("OnColorBy", ex); }
        }

        /// <summary>
        /// The colour mode of connection lines for the current slide ("medium" or "" for their own colours): stored as the slide
        /// style and every unit redrawn with it (one undo step); new elements on the slide take it too.
        /// </summary>
        internal bool ApplyColorBy(string value)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return false;
            var v = (value ?? "").Trim().ToLowerInvariant();
            if (v.Length > 0 && v != "off" && v != LineMedia.ByMedium) return false;
            var mode = v == LineMedia.ByMedium ? LineMedia.ByMedium : null;
            var units = OnSlide.SketchUnits.All(slide);
            _app.StartNewUndoEntry();
            OnSlide.SlideStyle.Write(slide, OnSlide.SlideStyle.Current(slide) with { ColorBy = mode });
            var redrawn = 0;
            foreach (var u in units)
            {
                if (u.Doc.Settings.ColorBy == mode) continue;
                OnSlide.SketchUnits.Replace(slide, u, u.Doc with { Settings = u.Doc.Settings with { ColorBy = mode } }, _registry, _lang);
                redrawn++;
            }
            _ribbon?.InvalidateControl("IskColorByOff");
            _ribbon?.InvalidateControl("IskColorByMedium");
            Log.Info($"Colour by medium {(mode is null ? "off" : "on")} for {units.Count} unit(s), {redrawn} redrawn");
            return true;
        }

        /// <summary>
        /// Inserts a legend of the medium colours used by the connection lines of the current slide (<see cref="LineMedia.Legend"/>)
        /// as one unit at the top right; the shape name, or null when no line on the slide has a medium colour.
        /// </summary>
        internal PowerPoint.Shape? InsertMediumLegend()
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return null;
            var units = OnSlide.SketchUnits.All(slide);
            var all = OnSlide.SketchUnits.Combined(units);
            var used = LineMedia.Used(_registry, all, _lang);
            if (used.Count == 0)
            {
                MessageBox.Show(T("No cable, wire or pipe on this slide has a medium colour yet.", "Auf dieser Folie hat noch kein Kabel, keine Leitung und kein Rohr eine Medienfarbe."),
                    "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            var pageMm = new Size2(slide.Master.Width / Geo.PtPerMm, slide.Master.Height / Geo.PtPerMm);
            var objects = LineMedia.Legend(_registry, used, new Vec2(pageMm.W - 75, 12), _lang);
            if (objects.Count == 0) return null;
            var doc = SketchDocument.Create(pageMm);
            doc = Edits.Add(doc, doc.Pages[0].Id, objects.ToArray());
            // One unit: the legend moves as a whole.
            doc = Edits.Group(doc, objects.Select(o => o.Id).ToList());
            _app.StartNewUndoEntry();
            var shape = OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang);
            Log.Info($"Medium legend: {used.Count} colour(s): " + string.Join(", ", used.Select(c => c.Id)));
            return shape;
        }

        private void AppendToolsMenu(StringBuilder sb)
        {
            void Item(string id, string label, string? imageMso)
                => sb.Append("<button id=\"").Append(id).Append("\" label=\"").Append(L(label)).Append('"')
                     .Append(imageMso is null ? "" : " imageMso=\"" + imageMso + "\"").Append(" onAction=\"OnToolsMenu\" />");
            // The InventaSketch logo marks the menu (maintainer 2026-11-25); "More" (was "Extras"): line weights, accent colour,
            // modules, the context bar, the check and exchange commands (the former Review group) and the tools.
            sb.Append("<menu id=\"IskToolsMenu\" showLabel=\"false\" label=\"").Append(L(T("More", "Mehr"))).Append("\" screentip=\"").Append(X(T("More", "Mehr")))
              .Append("\" supertip=\"").Append(X(T("Line weights, accent colour, modules, check and exchange (compatibility, number all parts, compare, import, export, clean slides), tools and info.",
                  "Linienstärken, Akzentfarbe, Module, Prüfen und Austausch (Kompatibilität, alle Teile nummerieren, Vergleichen, Import, Export, Folien bereinigen), Werkzeuge und Info.")))
              .Append("\" getImage=\"GetLogoSmallImage\" itemSize=\"normal\">");
            AppendLineGroupMenu(sb);
            AppendAccentMenu(sb);
            AppendColorByMenu(sb);
            AppendSymbolSizeMenu(sb);
            AppendValueLevelMenu(sb);
            sb.Append("<button id=\"IskMenuModules\" label=\"").Append(L(T("Modules \u2026", "Module \u2026"))).Append("\" imageMso=\"ApplicationOptionsDialog\" onAction=\"OnToolsMenu\" supertip=\"")
              .Append(X(T("Choose which modules the ribbon and the library show (for example only mechanics and annotation).",
                          "Ausw\u00e4hlen, welche Module Men\u00fcband und Bibliothek zeigen (zum Beispiel nur Mechanik und Beschriftung)."))).Append("\" />");
            // The floating context bar as a switch in Extras (maintainer 2026-11-25: out of the ribbon group).
            sb.Append("<toggleButton id=\"IskBar\" label=\"").Append(L(T("Context bar", "Kontextleiste"))).Append("\" imageMso=\"QuickStylesGallery\" getPressed=\"GetTogglePressed\" onAction=\"OnToggle\" supertip=\"")
              .Append(X(T("Floating bar with views and commands next to the selected element.", "Schwebende Leiste mit Ansichten und Befehlen neben dem ausgewählten Element."))).Append("\" />");
            // Larger on-slide controls for low vision (interaction concept section 9 item 10).
            sb.Append("<toggleButton id=\"IskLargeControls\" label=\"").Append(L(T("Larger controls (125 %)", "Größere Bedienelemente (125 %)"))).Append("\" imageMso=\"ZoomIn\" getPressed=\"GetTogglePressed\" onAction=\"OnToggle\" supertip=\"")
              .Append(X(T("Context bar, pie menu, handles and their hit areas on the slide a quarter larger.", "Kontextleiste, Kreismenü, Griffe und ihre Trefferflächen auf der Folie ein Viertel größer."))).Append("\" />");
            // The check and exchange commands (maintainer 2026-11-25: the Review group moved into this menu).
            sb.Append("<menuSeparator id=\"IskMenuSepReview\" title=\"").Append(L(T("Check and share", "Prüfen und Weitergeben"))).Append("\" />");
            AppendReviewItems(sb);
            // Sharing the slides belongs here too (maintainer 2026-11-25: send and extract slides higher up in the menu).
            Item("IskMenuSend", T("Send slides …", "Folien senden …"), "FileSendAsAttachment");
            Item("IskMenuSave", T("Save selected slides as a file …", "Ausgewählte Folien als Datei speichern …"), "FileSaveAs");
            sb.Append("<menuSeparator id=\"IskMenuSep0\" title=\"").Append(L(T("Tools", "Werkzeuge"))).Append("\" />");
            // Calculator with units and unit conversion (maintainer 2026-11-25).
            sb.Append("<button id=\"IskMenuCalculator\" label=\"").Append(L(T("Calculator with units \u2026", "Rechner mit Einheiten \u2026"))).Append("\" imageMso=\"CalculatorInsert\" onAction=\"OnToolsMenu\" supertip=\"")
              .Append(X(T("Calculate and convert with units: 230 V * 16 A, 1500 rpm in rad/s, 12 mm + 0.5 in, (4k7 \u03a9 || 10 k\u03a9).",
                          "Mit Einheiten rechnen und umrechnen: 230 V * 16 A, 1500 min\u207b\u00b9 in rad/s, 12 mm + 0,5 in, (4k7 \u03a9 || 10 k\u03a9)."))).Append("\" />");
            // The calculation sheet of the selection or the slide (Calc 6): CSV, Markdown, LaTeX or a table on the slide.
            Item("IskMenuCalcSheet", T("Calculation sheet \u2026", "Rechenblatt \u2026"), "TableInsert");
            Item("IskMenuSymbol", T("Insert symbol \u2026", "Symbol einf\u00fcgen \u2026"), "SymbolInsert");
            Item("IskMenuDecimals", T("Change decimal separator \u2026", "Dezimaltrennzeichen \u00e4ndern \u2026"), null);
            sb.Append("<menu id=\"IskMenuLanguage\" label=\"").Append(L(T("Proofing language", "Korrektursprache"))).Append("\" imageMso=\"SetLanguage\">");
            Item("IskLangDe", T("German", "Deutsch"), null);
            Item("IskLangGb", T("English (UK)", "Englisch (UK)"), null);
            Item("IskLangUs", T("English (US)", "Englisch (USA)"), null);
            Item("IskLangMore", T("More languages \u2026", "Weitere Sprachen \u2026"), null);
            sb.Append("</menu>");
            sb.Append("<menuSeparator id=\"IskMenuSep2\" />");
            Item("IskMenuPlanScale", T("Plan scale of the slide \u2026", "Planma\u00dfstab der Folie \u2026"), null);
            // "About" at the end of the menu (2026-11-25; it was a button of the tools group).
            sb.Append("<menuSeparator id=\"IskMenuSep3\" />");
            sb.Append("<button id=\"IskAbout\" label=\"").Append(L(T("About InventaSketch", "Info zu InventaSketch"))).Append("\" getImage=\"GetLogoImage\" onAction=\"OnAbout\" />");
            sb.Append("</menu>");
        }

        /// <summary>
        /// The check and exchange commands of the "More" menu (the former Review group): compatibility check, comparison with
        /// the previous slide (variants), import, chart from picture, clean slides and data export.
        /// </summary>
        private void AppendReviewItems(StringBuilder sb)
        {
            void Button(string id, string label, string imageMso, bool large, string tip)
                => sb.Append("<button id=\"").Append(id).Append("\" label=\"").Append(L(label)).Append("\" imageMso=\"").Append(imageMso).Append('"')
                     .Append(" onAction=\"OnToolsMenu\" supertip=\"").Append(X(tip)).Append("\" />");
            sb.Append("<button id=\"IskMenuPatent\" label=\"").Append(L(T("Compatibility check \u2026", "Kompatibilit\u00e4t pr\u00fcfen \u2026"))).Append("\" getImage=\"GetPaintedImage\" onAction=\"OnToolsMenu\" supertip=\"")
              .Append(X(T("Checks the drawings of every slide against the formal drawing rules of DPMA, EPO, PCT or USPTO, with sources; double-click a finding to go to it. A drafting aid, not legal advice.",
                          "Pr\u00fcft die Zeichnungen aller Folien gegen die formalen Zeichnungsvorschriften von DPMA, EPA, PCT oder USPTO, mit Fundstellen; Doppelklick auf einen Befund springt dorthin. Eine Zeichenhilfe, keine Rechtsberatung."))).Append("\" />");
            // "Number all parts ▸" of the slide without a selected numeral (engine page command, round 4): what the check reports
            // as "part without a reference numeral", fixed for the whole slide.
            sb.Append("<dynamicMenu id=\"IskMenuNumberParts\" label=\"").Append(L(T("Number all parts", "Alle Teile nummerieren"))).Append("\" getImage=\"GetPaintedImage\" getContent=\"GetNumberPartsMenu\" invalidateContentOnDrop=\"true\" supertip=\"")
              .Append(X(T("Gives every part of this slide that has no reference numeral one, with a lead line, in reading order (rows top to bottom, left to right): 10, 20, 30 … or 1, 2, 3 …, after the numerals of the other slides. One undo step.",
                          "Gibt jedem Teil dieser Folie ohne Bezugszeichen eines, mit Bezugslinie, in Leserichtung (Zeilen von oben nach unten, von links nach rechts): 10, 20, 30 … oder 1, 2, 3 …, nach den Bezugszeichen der anderen Folien. Ein Rückgängig-Schritt."))).Append("\" />");
            Button("IskMenuCompare", T("Compare", "Vergleichen"), "ReviewCompareTwoVersions", true,
                T("Marks what differs from the previous slide (variants: duplicate the slide, change the copy): added green, changed orange, removed dashed grey. Click again to remove the marks.",
                  "Markiert, was sich von der vorherigen Folie unterscheidet (Varianten: Folie duplizieren, Kopie \u00e4ndern): neu gr\u00fcn, ge\u00e4ndert orange, entfernt grau gestrichelt. Erneut klicken entfernt die Markierungen."));
            Button("IskMenuImport", T("Import \u2026", "Importieren \u2026"), "ImportTextFile", false,
                T("CSV/TSV into the selected chart (or a new one), GeoJSON/GPX as map routes and markers, SVG/DXF drawings as editable shapes.",
                  "CSV/TSV in das ausgew\u00e4hlte Diagramm (oder ein neues), GeoJSON/GPX als Kartenrouten und Marker, SVG-/DXF-Zeichnungen als bearbeitbare Formen."));
            Button("IskChartFromPicture", T("Chart from picture \u2026", "Diagramm aus Bild \u2026"), "PictureInsertFromFile", false,
                T("Turns a picture of a chart (from the clipboard, else a file: PNG, JPG, BMP, GIF) into an editable chart: bars and columns, or traced curves; values from the axis labels when they can be read.",
                  "Macht aus dem Bild eines Diagramms (aus der Zwischenablage, sonst einer Datei: PNG, JPG, BMP, GIF) ein bearbeitbares Diagramm: Balken und S\u00e4ulen oder nachgezeichnete Kurven; Werte aus der Achsbeschriftung, wenn sie lesbar ist."));
            sb.Append("<button id=\"IskCleanSlides\" label=\"").Append(L(T("Clean slides …", "Folien bereinigen …"))).Append("\" getImage=\"GetPaintedImage\" onAction=\"OnToolsMenu\" supertip=\"")
              .Append(X(T("Before slides are shared: charts normalised (same proportions, values unrecognisable) or randomised (plausible values, same look); optionally categories renamed, texts replaced, metadata removed. For the selection, the slide or all slides; one undo step.",
                          "Bevor Folien weitergegeben werden: Diagramme normiert (gleiche Verhältnisse, Werte unkenntlich) oder zufällig verändert (plausible Werte, gleiches Aussehen); wahlweise Kategorien umbenannt, Texte ersetzt, Metadaten entfernt. Für Auswahl, Folie oder alle Folien; ein Rückgängig-Schritt."))).Append("\" />");
            sb.Append("<dynamicMenu id=\"IskMenuExport\" label=\"").Append(L(T("Export data", "Daten exportieren"))).Append("\" imageMso=\"ExportTextFile\" getContent=\"GetExportMenu\" invalidateContentOnDrop=\"true\" supertip=\"")
              .Append(X(T("Bill of materials, connection graph, netlist or reference sign list of the selection or the slide.",
                          "St\u00fcckliste, Verbindungsgraph, Netzliste oder Bezugszeichenliste der Auswahl oder der Folie."))).Append("\" />");
        }

        public void OnToolsMenu(Office.IRibbonControl control)
        {
            if (_app is null) return;
            var german = _lang == Lang.De;
            try
            {
                switch (control.Id)
                {
                    case "IskMenuSymbol": Tools.InsertSymbol(_app); break;
                    case "IskMenuCalculator": CalculatorDialog.ShowCalculator(_lang); break;
                    case "IskMenuCalcSheet": _onSlide?.ShowCalcSheet(); break;
                    case "IskMenuDecimals":
                        if (Tools.AskDecimals(german) is { } d)
                        {
                            _app.StartNewUndoEntry();
                            var n = Tools.SwitchDecimals(_app, d.Separator, d.WholePresentation);
                            MessageBox.Show(T($"{n} text(s) changed.", $"{n} Text(e) geändert."), "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        break;
                    case "IskLangDe": _app.StartNewUndoEntry(); Tools.SetLanguage(_app, Tools.German); break;
                    case "IskLangGb": _app.StartNewUndoEntry(); Tools.SetLanguage(_app, Tools.EnglishUk); break;
                    case "IskLangUs": _app.StartNewUndoEntry(); Tools.SetLanguage(_app, Tools.EnglishUs); break;
                    case "IskLangMore": Tools.LanguageDialog(_app); break;
                    case "IskMenuSend": Tools.SendSlides(_app, german); break;
                    case "IskMenuSave": Tools.SaveSlides(_app, german); break;
                    case "IskMenuPlanScale": SetPlanScale(); break;
                    case "IskColorLegend": InsertMediumLegend(); break;
                    case "IskMenuImport": ImportDataFile(); break;
                    case "IskChartFromPicture": ChartFromPictureCommand(); break;
                    case "IskCleanSlides": CleanSlidesCommand(); break;
                    case "IskMenuCompare":
                        if (CompareWithPrevious() is { } note) MessageBox.Show(note, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        break;
                    case "IskMenuPatent":
                        if (_registry is not null) { _patentForm?.Close(); _patentForm = new PatentCheckForm(_app, _registry, _lang); _patentForm.Show(); }
                        break;
                    case "IskMenuModules":
                        var modules = (_registry?.Modules ?? Array.Empty<IModule>()).Where(mod => _categories.Any(c => c.ModuleId == mod.Id))
                            .Select(mod => (mod.Id, mod.Name.Get(_lang))).ToList();
                        if (Tools.AskModules(modules, new HashSet<string>(AddInSettings.HiddenModules), german) is { } hidden)
                        {
                            AddInSettings.HiddenModules = hidden;
                            _ribbon?.Invalidate();
                            foreach (var bridge in _panes.Values) bridge.PushHiddenModules();
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("OnToolsMenu " + control.Id, ex);
            }
        }

        /// <summary>
        /// Asks for the plan scale (1:n) of the current slide and sets it on every InventaSketch unit there
        /// (<see cref="DocumentSettings.PlanScale"/>; objects with an own scale keep it). One undo step.
        /// </summary>
        private void SetPlanScale()
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return;
            var units = OnSlide.SketchUnits.All(slide);
            if (units.Count == 0) return;
            var current = units.Select(u => u.Doc.Settings.PlanScale).FirstOrDefault(v => v is not null) ?? 100;
            var entered = OnSlide.TextPrompt.Ask(T("Plan scale 1:", "Planma\u00dfstab 1:"), current.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture), IntPtr.Zero);
            if (entered is null) return;
            if (!double.TryParse(entered.Replace(",", "."), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) || value <= 0)
            {
                OnSlide.TextPrompt.Warn(T("Please enter a positive number, e.g. 50 or 100.", "Bitte eine positive Zahl eingeben, z. B. 50 oder 100."), IntPtr.Zero);
                return;
            }
            _app.StartNewUndoEntry();
            foreach (var u in units)
            {
                var doc = u.Doc with { Settings = u.Doc.Settings with { PlanScale = value } };
                OnSlide.SketchUnits.Replace(slide, u, doc, _registry, _lang);
            }
            Log.Info($"Plan scale 1:{value} for {units.Count} unit(s)");
        }

        /// <summary>
        /// Units the export works on (maintainer 2026-11-25: always slide, selection or multiple selection): the selected
        /// InventaSketch units – also when text inside one is being edited, when a shape inside a group is selected, and
        /// units inside PowerPoint groups – else every unit of the current slide (also inside groups).
        /// </summary>
        private List<OnSlide.SketchUnit> ExportUnits() => ExportScope().Units;

        private (List<OnSlide.SketchUnit> Units, bool Selection) ExportScope()
        {
            var units = new List<OnSlide.SketchUnit>();
            if (_app is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return (units, false);
            var seen = new HashSet<int>();
            void Collect(PowerPoint.Shape s)
            {
                if (OnSlide.SketchUnits.IsUnit(s))
                {
                    if (seen.Add(s.Id) && OnSlide.SketchUnits.Read(s) is { } u) units.Add(u);
                    return;
                }
                if (s.Type == Office.MsoShapeType.msoGroup)
                    foreach (PowerPoint.Shape c in s.GroupItems) Collect(c);
            }
            try
            {
                var sel = _app.ActiveWindow.Selection;
                if (sel.Type is PowerPoint.PpSelectionType.ppSelectionShapes or PowerPoint.PpSelectionType.ppSelectionText)
                {
                    foreach (PowerPoint.Shape s in sel.ShapeRange)
                    {
                        // A shape picked inside a unit (child selection) stands for its unit.
                        var shape = s;
                        try { if (s.Child == Office.MsoTriState.msoTrue) shape = s.ParentGroup; } catch { /* not a child */ }
                        Collect(shape);
                    }
                    if (sel.HasChildShapeRange)
                        foreach (PowerPoint.Shape c in sel.ChildShapeRange)
                            try { Collect(c.ParentGroup); } catch { /* no parent */ }
                }
            }
            catch (Exception ex) { Log.Error("Export selection", ex); }
            if (units.Count > 0) return (units, true);
            foreach (PowerPoint.Shape s in slide.Shapes) Collect(s);
            return (units, false);
        }

        /// <summary>
        /// "Number all parts ▸": the engine's page commands of the current slide (built when the menu opens): "10, 20, 30 …" and
        /// "1, 2, 3 …", greyed out with a note when every part already has a numeral; a note alone on a slide without parts.
        /// </summary>
        public string GetNumberPartsMenu(Office.IRibbonControl control)
        {
            var sb = new StringBuilder("<menu xmlns=\"http://schemas.microsoft.com/office/2009/07/customui\">");
            try
            {
                var ambiguous = false;
                var commands = _registry is not null && _app is not null && CurrentSlide(_app) is PowerPoint.Slide slide
                    ? SlideNumbering.Commands(_registry, slide, out ambiguous) : Array.Empty<InventaSketch.Modules.Patent.PageCommand>();
                if (ambiguous)
                    sb.Append("<button id=\"IskNumberPartsCopies\" label=\"").Append(L(SlideNumbering.CopyNotice.Get(_lang))).Append("\" enabled=\"false\" />");
                else if (commands.Count == 0)
                    sb.Append("<button id=\"IskNumberPartsNone\" label=\"").Append(L(T("No parts on this slide", "Auf dieser Folie gibt es keine Teile"))).Append("\" enabled=\"false\" />");
                else if (!commands.Any(c => c.IsEnabled))
                    sb.Append("<button id=\"IskNumberPartsDone\" label=\"").Append(L(T("Every part on this slide has a numeral", "Jedes Teil dieser Folie hat ein Bezugszeichen"))).Append("\" enabled=\"false\" />");
                var i = 0;
                foreach (var c in commands)
                    sb.Append("<button id=\"IskNumberParts_").Append(i++).Append("\" tag=\"").Append(X(c.Id)).Append("\" label=\"").Append(L(c.Label.Get(_lang)))
                      .Append("\" enabled=\"").Append(c.IsEnabled ? "true" : "false").Append("\" onAction=\"OnNumberParts\" />");
            }
            catch (Exception ex) { Log.Error("GetNumberPartsMenu", ex); }
            return sb.Append("</menu>").ToString();
        }

        /// <summary>Runs "Number all parts" with the chosen scheme on the current slide (one undo step).</summary>
        public void OnNumberParts(Office.IRibbonControl control)
        {
            try
            {
                if (_registry is null || _app is null || CurrentSlide(_app) is not PowerPoint.Slide slide || string.IsNullOrEmpty(control.Tag)) return;
                SlideNumbering.Run(_app, _registry, _lang, slide, control.Tag);
            }
            catch (Exception ex)
            {
                Log.Error("Number all parts", ex);
                MessageBox.Show(ex.Message, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>"Export data ▸": the domain exports that apply to the selection or the slide (built when the menu opens).</summary>
        public string GetExportMenu(Office.IRibbonControl control)
        {
            var sb = new StringBuilder("<menu xmlns=\"http://schemas.microsoft.com/office/2009/07/customui\">");
            try
            {
                var (units, selection) = ExportScope();
                // What the export covers, stated first: the selection (one or several elements) or the whole slide.
                var scope = selection
                    ? (units.Count == 1 ? T("Selection: 1 element", "Auswahl: 1 Element") : T($"Selection: {units.Count} elements", $"Auswahl: {units.Count} Elemente"))
                    : T($"Slide: {units.Count} element(s)", $"Folie: {units.Count} Element(e)");
                sb.Append("<button id=\"IskExportScope\" label=\"").Append(L(scope)).Append("\" enabled=\"false\" />");
                sb.Append("<menuSeparator id=\"IskExportSep\" />");
                if (DuplicateExportIds(units.Select(u => u.Id)))
                    return sb.Append("<button id=\"IskExportCopies\" label=\"").Append(L(ExportCopiesNote())).Append("\" enabled=\"false\" /></menu>").ToString();
                var doc = OnSlide.SketchUnits.Combined(units);
                var objects = doc.ObjectsOn(doc.Pages[0]).ToList();
                var exporters = _registry is null ? new List<IExporter>() : Exports.For(_registry, doc, objects).ToList();
                if (exporters.Count == 0)
                    sb.Append("<button id=\"IskExportNone\" label=\"").Append(L(T("Nothing to export on this slide", "Auf dieser Folie gibt es nichts zu exportieren"))).Append("\" enabled=\"false\" />");
                var i = 0;
                foreach (var e in exporters)
                    sb.Append("<button id=\"IskExport_").Append(i++).Append("\" tag=\"").Append(X(e.Id)).Append("\" label=\"").Append(L(e.Name.Get(_lang)))
                      .Append("\" supertip=\"").Append(X(e.Preserves.Get(_lang))).Append("\" onAction=\"OnExport\" />");
            }
            catch (Exception ex) { Log.Error("GetExportMenu", ex); }
            return sb.Append("</menu>").ToString();
        }

        internal static bool DuplicateExportIds(IEnumerable<string> ids)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return ids.Any(id => !seen.Add(id));
        }

        private string ExportCopiesNote() => T("Copies share a model ID. Select one copy to export.",
            "Kopien teilen eine Modell-ID. Zum Exportieren eine Kopie auswählen.");

        /// <summary>Runs a domain export: saves the file (UTF-8; CSV with BOM for Excel) and copies the text to the clipboard.</summary>
        public void OnExport(Office.IRibbonControl control)
        {
            try
            {
                if (_registry is null || _app is null) return;
                var exporter = Exports.All(_registry).FirstOrDefault(e => e.Id == control.Tag);
                if (exporter is null) return;
                var (units, selection) = ExportScope();
                if (DuplicateExportIds(units.Select(u => u.Id)))
                {
                    MessageBox.Show(ExportCopiesNote(), "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var doc = OnSlide.SketchUnits.Combined(units);
                var text = exporter.Export(_registry, doc, doc.ObjectsOn(doc.Pages[0]).ToList(), _lang);
                var slideNo = CurrentSlide(_app) is PowerPoint.Slide cs ? cs.SlideIndex : 0;
                var scopeName = selection ? T("selection", "Auswahl") : T("slide ", "Folie ") + slideNo;
                Clipboard.SetText(text.Length == 0 ? " " : text);
                var presentation = _app.ActivePresentation;
                using var dialog = new SaveFileDialog
                {
                    Filter = $"{exporter.Name.Get(_lang)}|*.{exporter.Extension}|{T("All files", "Alle Dateien")}|*.*",
                    FileName = System.IO.Path.GetFileNameWithoutExtension(presentation.Name) + " - " + scopeName + " - " + exporter.Name.Get(_lang).Split('(')[0].Trim() + "." + exporter.Extension,
                    InitialDirectory = string.IsNullOrEmpty(presentation.Path) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : presentation.Path,
                    OverwritePrompt = true,
                };
                if (dialog.ShowDialog() != DialogResult.OK) return;
                var encoding = new UTF8Encoding(exporter.Extension == "csv");
                System.IO.File.WriteAllText(dialog.FileName, text, encoding);
                Log.Info($"Exported {exporter.Id} to {dialog.FileName} ({text.Length} chars, also on the clipboard)");
            }
            catch (Exception ex)
            {
                Log.Error("OnExport " + control.Tag, ex);
            }
        }

        /// <summary>Hidden modules ("Show and hide modules") disappear from the ribbon: their menus and galleries.</summary>
        public bool GetModuleVisible(Office.IRibbonControl control)
        {
            try
            {
                var hidden = AddInSettings.HiddenModules;
                if (hidden.Count == 0) return true;
                var idx = control.Id.LastIndexOf('_');
                if (idx < 0 || !int.TryParse(control.Id.Substring(idx + 1), out var n)) return true;
                if (control.Id.StartsWith("IskCat_", StringComparison.Ordinal))
                    return n >= _categories.Count || !hidden.Contains(_categories[n].ModuleId);
                var groups = RibbonGroups();
                return n >= groups.Count || !groups[n].Modules.All(mod => hidden.Contains(mod.Id));
            }
            catch (Exception ex)
            {
                Log.Error("GetModuleVisible", ex);
                return true;
            }
        }

        /// <summary>Structure group like Slidemax: new slide, paste, format painter (Office's own controls).</summary>
        private void AppendStructureGroup(StringBuilder sb)
        {
            sb.Append("<group id=\"IskStructure\" label=\"").Append(L(T("Structure", "Struktur"))).Append("\" imageMso=\"SlideNewGallery\">");
            sb.Append("<box id=\"IskBoxStructure\" boxStyle=\"vertical\">");
            // Pictograms only (names in the screentips), like the Text and Layout groups.
            sb.Append("<control idMso=\"SlideNewGallery\" showLabel=\"false\" /><control idMso=\"PasteMenu\" showLabel=\"false\" /><control idMso=\"FormatPainter\" showLabel=\"false\" />");
            sb.Append("</box></group>");
        }

        /// <summary>
        /// Colour, text and layout groups like Slidemax: Office's own controls (they format native shapes; on InventaSketch
        /// units the changes are folded into the model, see NativeFormat) plus own buttons for align, distribute, same size
        /// and swap that work relative to the selection (one shape: relative to the slide).
        /// </summary>
        private void AppendFormattingGroups(StringBuilder sb)
        {
            sb.Append("<group id=\"IskColor\" label=\"").Append(L(T("Colour", "Farbe"))).Append("\" imageMso=\"ShapeFillColorPicker\">");
            // Pictograms only (names in the screentips), like the Text and Layout groups: the group stays one column wide.
            sb.Append("<box id=\"IskBoxColor\" boxStyle=\"vertical\"><control idMso=\"FontColorPicker\" showLabel=\"false\" /><control idMso=\"ShapeFillColorPicker\" showLabel=\"false\" /><control idMso=\"ShapeOutlineColorPicker\" showLabel=\"false\" /></box>");
            sb.Append("</group>");

            sb.Append("<group id=\"IskText\" label=\"").Append(L(T("Text", "Text"))).Append("\" getImage=\"GetPaintedImage\">");
            sb.Append("<box id=\"IskBoxFont\"><control idMso=\"Font\" showLabel=\"false\" /><control idMso=\"FontSize\" showLabel=\"false\" />")
              .Append("<control idMso=\"FontSizeIncrease\" showLabel=\"false\" /><control idMso=\"FontSizeDecrease\" showLabel=\"false\" />");
            LayoutButton(sb, "IskInsertSymbol", T("Insert symbol", "Symbol einf\u00fcgen"), "SymbolInsert");
            sb.Append("</box>");
            sb.Append("<box id=\"IskBoxFontStyle\"><control idMso=\"Bold\" showLabel=\"false\" /><control idMso=\"Italic\" showLabel=\"false\" />")
              .Append("<control idMso=\"Underline\" showLabel=\"false\" /><control idMso=\"Strikethrough\" showLabel=\"false\" />")
              .Append("<control idMso=\"Subscript\" showLabel=\"false\" /><control idMso=\"Superscript\" showLabel=\"false\" />")
              // All capitals as a toggle right of superscript (maintainer 2026-11-25); InventaSketch elements keep their text.
              .Append("<toggleButton id=\"IskAllCaps\" showLabel=\"false\" label=\"").Append(L(T("All caps", "Großbuchstaben"))).Append("\" getImage=\"GetPaintedImage\" getPressed=\"GetAllCapsPressed\" onAction=\"OnAllCapsToggle\" screentip=\"")
              .Append(X(T("All caps", "Großbuchstaben"))).Append("\" supertip=\"").Append(X(T("Shows the selected text or the texts of the selected elements in capitals; click again for the original case.", "Zeigt den ausgewählten Text oder die Texte der ausgewählten Elemente in Großbuchstaben; erneut klicken stellt die Schreibweise wieder her."))).Append("\" />")
              .Append("<control idMso=\"TextAlignGallery\" showLabel=\"false\" /></box>");
            sb.Append("<box id=\"IskBoxParagraph\"><control idMso=\"AlignLeft\" showLabel=\"false\" /><control idMso=\"AlignCenter\" showLabel=\"false\" />")
              .Append("<control idMso=\"AlignRight\" showLabel=\"false\" /><control idMso=\"IndentDecrease\" showLabel=\"false\" />")
              .Append("<control idMso=\"IndentIncrease\" showLabel=\"false\" /><control idMso=\"BulletsGallery\" showLabel=\"false\" />")
              .Append("<control idMso=\"NumberingGallery\" showLabel=\"false\" /></box>");
            sb.Append("</group>");

            sb.Append("<group id=\"IskLayout\" label=\"").Append(L(T("Layout", "Layout"))).Append("\" imageMso=\"ObjectsAlignLeft\">");
            sb.Append("<box id=\"IskBoxArrange\"><control idMso=\"ObjectBringToFrontMenu\" showLabel=\"false\" /><control idMso=\"ObjectSendToBackMenu\" showLabel=\"false\" /></box>");
            sb.Append("<box id=\"IskBoxGroup\"><control idMso=\"ObjectsGroup\" showLabel=\"false\" /><control idMso=\"ObjectsUngroup\" showLabel=\"false\" /><control idMso=\"ObjectsRegroup\" showLabel=\"false\" /></box>");
            // Bottom row: selection pane, picture insert and crop (PowerPoint's own controls, icons only; the table dropdown
            // moved under the shapes in the basics group, maintainer 2026-11-25).
            sb.Append("<box id=\"IskBoxSelect\"><control idMso=\"SelectionPane\" showLabel=\"false\" />");
            sb.Append("<control idMso=\"PictureInsertFromFile\" showLabel=\"false\" />");
            sb.Append("<control idMso=\"PictureCrop\" showLabel=\"false\" />");
            sb.Append("</box>");
            // Height above width (one column), so the group stays narrow.
            sb.Append("<control idMso=\"ShapeHeight\" showLabel=\"false\" /><control idMso=\"ShapeWidth\" showLabel=\"false\" />");
            sb.Append("<separator id=\"IskSepAlign\" />");
            sb.Append("<box id=\"IskBoxAlignH\">");
            LayoutButton(sb, "IskAlignLeft", T("Align left", "Linksb\u00fcndig ausrichten"), "ObjectsAlignLeft");
            LayoutButton(sb, "IskAlignCenter", T("Align centre", "Horizontal zentrieren"), "ObjectsAlignCenterHorizontal");
            LayoutButton(sb, "IskAlignRight", T("Align right", "Rechtsb\u00fcndig ausrichten"), "ObjectsAlignRight");
            LayoutButton(sb, "IskDistributeH", T("Distribute horizontally", "Horizontal verteilen"), "AlignDistributeHorizontally");
            sb.Append("</box><box id=\"IskBoxAlignV\">");
            LayoutButton(sb, "IskAlignTop", T("Align top", "Oben ausrichten"), "ObjectsAlignTop");
            LayoutButton(sb, "IskAlignMiddle", T("Align middle", "Vertikal zentrieren"), "ObjectsAlignMiddleVertical");
            LayoutButton(sb, "IskAlignBottom", T("Align bottom", "Unten ausrichten"), "ObjectsAlignBottom");
            LayoutButton(sb, "IskDistributeV", T("Distribute vertically", "Vertikal verteilen"), "AlignDistributeVertically");
            sb.Append("</box><box id=\"IskBoxSwap\">");
            LayoutButton(sb, "IskSameHeight", T("Same height", "Gleiche H\u00f6he"), null);
            LayoutButton(sb, "IskSameWidth", T("Same width", "Gleiche Breite"), null);
            LayoutButton(sb, "IskSameSize", T("Same size", "Gleiche Gr\u00f6\u00dfe"), null);
            LayoutButton(sb, "IskSwap", T("Swap positions", "Positionen tauschen"), null);
            sb.Append("</box></group>");
        }

        private void LayoutButton(StringBuilder sb, string id, string label, string? imageMso)
        {
            sb.Append("<button id=\"").Append(id).Append("\" showLabel=\"false\" label=\"").Append(L(label)).Append("\" screentip=\"").Append(X(label)).Append("\" ")
              .Append(imageMso is null ? "getImage=\"GetLayoutImage\"" : "imageMso=\"" + imageMso + "\"").Append(" onAction=\"OnLayout\" />");
        }

        public void OnRibbonLoad(Office.IRibbonUI ribbon) => _ribbon = ribbon;

        /// <summary>
        /// Layout buttons (ported from Slidemax's layout group): align and distribute relative to the selection (a single
        /// shape: relative to the slide), same height/width/size as the first selected shape, swap the positions of two
        /// shapes. One undo step each; moved InventaSketch units keep their model (bounds are folded in on the next read).
        /// </summary>
        public void OnLayout(Office.IRibbonControl control)
        {
            try
            {
                if (control.Id == "IskInsertSymbol") { _app?.CommandBars.ExecuteMso("SymbolInsert"); return; }
                var sel = _app?.ActiveWindow?.Selection;
                if (sel is null || sel.Type is not (PowerPoint.PpSelectionType.ppSelectionShapes or PowerPoint.PpSelectionType.ppSelectionText)) return;
                var range = sel.HasChildShapeRange ? sel.ChildShapeRange : sel.ShapeRange;
                var count = range.Count;
                if (count == 0) return;
                var toSlide = count == 1 ? Office.MsoTriState.msoTrue : Office.MsoTriState.msoFalse;
                _app!.StartNewUndoEntry();
                switch (control.Id)
                {
                    case "IskAlignLeft": range.Align(Office.MsoAlignCmd.msoAlignLefts, toSlide); break;
                    case "IskAlignCenter": range.Align(Office.MsoAlignCmd.msoAlignCenters, toSlide); break;
                    case "IskAlignRight": range.Align(Office.MsoAlignCmd.msoAlignRights, toSlide); break;
                    case "IskAlignTop": range.Align(Office.MsoAlignCmd.msoAlignTops, toSlide); break;
                    case "IskAlignMiddle": range.Align(Office.MsoAlignCmd.msoAlignMiddles, toSlide); break;
                    case "IskAlignBottom": range.Align(Office.MsoAlignCmd.msoAlignBottoms, toSlide); break;
                    case "IskDistributeH": range.Distribute(Office.MsoDistributeCmd.msoDistributeHorizontally, count < 3 ? Office.MsoTriState.msoTrue : Office.MsoTriState.msoFalse); break;
                    case "IskDistributeV": range.Distribute(Office.MsoDistributeCmd.msoDistributeVertically, count < 3 ? Office.MsoTriState.msoTrue : Office.MsoTriState.msoFalse); break;
                    case "IskSameHeight": SameSize(range, width: false, height: true); break;
                    case "IskSameWidth": SameSize(range, width: true, height: false); break;
                    case "IskSameSize": SameSize(range, width: true, height: true); break;
                    case "IskSwap":
                        if (count != 2) break;
                        PowerPoint.Shape a = range[1], b = range[2];
                        float ax = a.Left + a.Width / 2, ay = a.Top + a.Height / 2, bx = b.Left + b.Width / 2, by = b.Top + b.Height / 2;
                        a.Left = bx - a.Width / 2; a.Top = by - a.Height / 2;
                        b.Left = ax - b.Width / 2; b.Top = ay - b.Height / 2;
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("OnLayout " + control.Id, ex);
            }
        }

        /// <summary>Gives every shape of the range the width and/or height of the first one (about each shape's centre).</summary>
        private static void SameSize(PowerPoint.ShapeRange range, bool width, bool height)
        {
            if (range.Count < 2) return;
            var first = range[1];
            for (var i = 2; i <= range.Count; i++)
            {
                var s = range[i];
                var lockRatio = s.LockAspectRatio;
                s.LockAspectRatio = Office.MsoTriState.msoFalse;
                float cx = s.Left + s.Width / 2, cy = s.Top + s.Height / 2;
                if (width) s.Width = first.Width;
                if (height) s.Height = first.Height;
                s.Left = cx - s.Width / 2;
                s.Top = cy - s.Height / 2;
                s.LockAspectRatio = lockRatio;
            }
        }

        /// <summary>Own layout pictograms (same height/width/size, swap) in the Office theme ink.</summary>
        public object? GetLayoutImage(Office.IRibbonControl control)
        {
            try
            {
                var size = (int)Math.Round(16 * DeviceScale());
                using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var k = size / 16f;
                    g.ScaleTransform(k, k);
                    var ink = OfficeTheme.IsDark() ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40);
                    using var pen = new Pen(ink, 1.3f);
                    using var accent = new Pen(Color.FromArgb(31, 95, 191), 1.3f);
                    switch (control.Id)
                    {
                        case "IskSameHeight":
                            g.DrawRectangle(pen, 2, 3, 5, 10); g.DrawRectangle(pen, 9, 6, 5, 7); g.DrawLine(accent, 9, 3, 14, 3); break;
                        case "IskSameWidth":
                            g.DrawRectangle(pen, 3, 2, 10, 5); g.DrawRectangle(pen, 3, 9, 7, 5); g.DrawLine(accent, 13, 9, 13, 14); break;
                        case "IskSameSize":
                            g.DrawRectangle(pen, 1.5f, 2, 6, 6); g.DrawRectangle(pen, 8.5f, 8, 6, 6); g.DrawLine(accent, 8.5f, 2, 14.5f, 2); g.DrawLine(accent, 14.5f, 2, 14.5f, 6); break;
                        case "IskSwap":
                            g.DrawRectangle(pen, 1.5f, 5, 4, 6); g.DrawRectangle(pen, 10.5f, 5, 4, 6);
                            g.DrawLine(accent, 6.5f, 6, 9.5f, 6); g.DrawLine(accent, 8.5f, 5, 9.5f, 6);
                            g.DrawLine(accent, 9.5f, 10, 6.5f, 10); g.DrawLine(accent, 7.5f, 11, 6.5f, 10); break;
                    }
                }
                return PictureConverter.ToPicture(bmp);
            }
            catch (Exception ex) { Log.Error("GetLayoutImage", ex); return null; }
        }

        private string T(string en, string de) => _lang == Lang.De ? de : en;

        /// <summary>
        /// Ribbon galleries that show several categories, so the "Annotate" group needs one column less: hatching with the
        /// basic shapes, figure marks and numerals & sheets with lines and arrows (secondary category → primary category).
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> MergedInto = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ann.hatching"] = "basic",
            // Dimensions are lines too (maintainer 2026-11-25): one gallery "Lines & arrows · Dimensions".
            ["ann.dimensions"] = "ann.lines",
            ["ann.patent"] = "ann.lines",
            ["patent.drawing"] = "ann.lines",
        };

        /// <summary>
        /// Gallery icons that are not the first item (maintainer 2026-11-25): the decision for flowcharts, the bearing block
        /// for joints and supports. The shapes-and-hatching gallery gets a painted hatched square (thin hatch lines vanish
        /// in a 16 px thumbnail).
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> CategoryIconItem = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ann.flow"] = "ann.flow.decision",
            ["kin.joints"] = "kin.ground.detailed",
        };

        /// <summary>The hatched-square pictogram of the shapes-and-hatching gallery.</summary>
        /// <summary>
        /// Pictograms of the basics galleries, painted at the ribbon's 16 px (× screen scale) in the Office line style:
        /// solid ink, strokes on whole pixels (maintainer 2026-11-25: scaled-down 32 px thumbnails looked thin, inactive and
        /// out of place; the junction dot was too big). Null for other galleries (they keep their item thumbnail).
        /// </summary>
        private Bitmap? BasicsIcon(string categoryId)
        {
            if (categoryId is not ("ann.lines" or "ann.labels" or "ann.flow" or "basic")) return null;
            var size = (int)Math.Round(16 * DeviceScale());
            var k = size / 16f;
            var ink = OfficeTheme.IsDark() ? Color.FromArgb(225, 225, 225) : Color.FromArgb(50, 50, 50);
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            var stroke = (float)Math.Max(1, Math.Round(k * 1.25));
            // A coordinate of the 16 grid on a pixel centre, so 1 px strokes stay crisp.
            float P(float v) => (float)Math.Floor(v * k) + (stroke % 2 == 1 ? 0.5f : 0f);
            using var pen = new Pen(ink, stroke) { LineJoin = System.Drawing.Drawing2D.LineJoin.Miter };
            using var brush = new SolidBrush(ink);
            switch (categoryId)
            {
                case "ann.lines":
                    {
                        // An arrow up to the right.
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        using var shaft = new Pen(ink, stroke * 1.2f) { StartCap = System.Drawing.Drawing2D.LineCap.Square };
                        g.DrawLine(shaft, 2.5f * k, 13.5f * k, 10.5f * k, 5.5f * k);
                        g.FillPolygon(brush, new[] { new PointF(14f * k, 2f * k), new PointF(6.8f * k, 3.6f * k), new PointF(12.4f * k, 9.2f * k) });
                        break;
                    }
                case "ann.labels":
                    {
                        // A capital A (no underline).
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        using var font = new Font("Segoe UI Semibold", 12.5f * k, FontStyle.Regular, GraphicsUnit.Pixel);
                        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString("A", font, brush, new RectangleF(0, 0, size, size), fmt);
                        break;
                    }
                case "ann.flow":
                    {
                        // A decision diamond.
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.DrawPolygon(pen, new[] { new PointF(8f * k, 1.5f * k), new PointF(14.5f * k, 8f * k), new PointF(8f * k, 14.5f * k), new PointF(1.5f * k, 8f * k) });
                        break;
                    }
                default:
                    {
                        // A hatched square (shapes and hatching).
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                        var a = P(2); var b = P(14) - (stroke % 2 == 1 ? 1 : 0);
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        using var hatch = new Pen(ink, Math.Max(1f, k));
                        var clip = g.Clip;
                        g.SetClip(RectangleF.FromLTRB(a, a, b, b));
                        for (var t = -8; t <= 16; t += 4) g.DrawLine(hatch, (t + 2) * k, 14 * k, (t + 14) * k, 2 * k);
                        g.Clip = clip;
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                        g.DrawRectangle(pen, a, a, b - a, b - a);
                        break;
                    }
            }
            return bmp;
        }

        /// <summary>The category and the categories merged into it, in order.</summary>
        private List<LibraryCategory> GalleryCategories(LibraryCategory primary)
            => new[] { primary }.Concat(_categories.Where(c => MergedInto.TryGetValue(c.Id, out var p) && p == primary.Id)).ToList();

        private string GalleryLabel(LibraryCategory primary) => string.Join(" · ", GalleryCategories(primary).Select(c => c.Name.Get(_lang)));

        /// <summary>
        /// Short ribbon names of galleries that hold several categories (the full list is the screentip): long joined names
        /// made PowerPoint collapse the following groups into empty buttons.
        /// </summary>
        private static readonly IReadOnlyDictionary<string, I18nText> ShortGalleryNames = new Dictionary<string, I18nText>(StringComparer.Ordinal)
        {
            ["ann.lines"] = new("Lines & dimensions", "Linien & Maße"),
            ["basic"] = new("Shapes & hatching", "Formen & Schraffur"),
            ["ann.labels"] = new("Labels & text", "Beschriftung"),
        };

        private string GalleryShortLabel(LibraryCategory primary)
            => ShortGalleryNames.TryGetValue(primary.Id, out var n) ? n.Get(_lang) : GalleryLabel(primary);

        private LibraryCategory? CategoryOf(Office.IRibbonControl control)
        {
            var idx = control.Id.LastIndexOf('_');
            return idx >= 0 && int.TryParse(control.Id.Substring(idx + 1), out var n) && n < _categories.Count ? _categories[n] : null;
        }

        private List<LibraryItem> ItemsOf(Office.IRibbonControl control)
        {
            var cat = CategoryOf(control);
            if (cat is null || _registry is null) return new List<LibraryItem>();
            var ids = GalleryCategories(cat).Select(c => c.Id).ToList();
            return _registry.Library.Where(i => ids.Contains(i.Category)).OrderBy(i => ids.IndexOf(i.Category)).ToList();
        }

        public object? GetCategoryImage(Office.IRibbonControl control)
        {
            try
            {
                var cat = CategoryOf(control);
                if (cat is not null && BasicsIcon(cat.Id) is { } painted) return PictureConverter.ToPicture(painted);
                var item = cat is not null && CategoryIconItem.TryGetValue(cat.Id, out var iconId) && _registry?.Item(iconId) is { } chosen
                    ? chosen : ItemsOf(control).FirstOrDefault();
                return item is null ? null : PictureConverter.ToPicture(Thumbnail(item, 32));
            }
            catch (Exception ex)
            {
                Log.Error("GetCategoryImage", ex);
                return null;
            }
        }

        /// <summary>Icon of a module group when the ribbon collapses it: its first library item.</summary>
        /// <summary>Ribbon image of the about button and the collapsed tools group: the InventaSketch logo.</summary>
        public object? GetLogoImage(Office.IRibbonControl control)
        {
            // Rendered at the screen's device pixels, so it stays sharp on high-DPI screens (was a fixed 32 px bitmap).
            try { return PictureConverter.ToPicture(Branding.Image((int)Math.Round(32 * DeviceScale()))); }
            catch (Exception ex) { Log.Error("GetLogoImage", ex); return null; }
        }

        /// <summary>The logo for small controls (the Extras menu).</summary>
        public object? GetLogoSmallImage(Office.IRibbonControl control)
        {
            try { return PictureConverter.ToPicture(Branding.Image((int)Math.Round(16 * DeviceScale()))); }
            catch (Exception ex) { Log.Error("GetLogoSmallImage", ex); return null; }
        }

        /// <summary>Pictograms drawn in the Office theme ink: the Review group and the compatibility check.</summary>
        public object? GetPaintedImage(Office.IRibbonControl control)
        {
            try
            {
                var large = control.Id is "IskElements" or "IskText";
                var size = (int)Math.Round((large ? 32 : 16) * DeviceScale());
                var ink = OfficeTheme.IsDark() ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40);
                using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    switch (control.Id)
                    {
                        case "IskElements":
                            {
                                // Collapsed "Elements" group: a circle (accent blue), a square and a triangle, in the line style of the tab.
                                var k = size / 32f;
                                g.ScaleTransform(k, k);
                                using var pen = new Pen(ink, 2f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                                using var accent = new SolidBrush(Color.FromArgb(43, 121, 207));
                                g.DrawRectangle(pen, 4, 15, 13, 13);
                                g.DrawPolygon(pen, new[] { new PointF(22, 15), new PointF(29, 28), new PointF(15, 28) });
                                g.FillEllipse(accent, 13, 3, 12, 12);
                                g.DrawEllipse(pen, 13, 3, 12, 12);
                                break;
                            }
                        case "IskText":
                            {
                                // Collapsed "Text" group: a capital A (maintainer 2026-11-25: only the A, no underline).
                                using var font = new Font("Segoe UI Semibold", size * 0.62f, FontStyle.Regular, GraphicsUnit.Pixel);
                                using var brush = new SolidBrush(ink);
                                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                                g.DrawString("A", font, brush, new RectangleF(0, 0, size, size), fmt);
                                break;
                            }
                        case "IskAllCaps":
                            {
                                // "AB": two capitals.
                                using var font = new Font("Segoe UI", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel);
                                using var brush = new SolidBrush(ink);
                                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                                g.DrawString("AB", font, brush, new RectangleF(-size * 0.1f, 0, size * 1.2f, size), fmt);
                                break;
                            }
                        case "IskMenuNumberParts":
                            // The renumber pictogram of the on-slide bar (numerals in reading order).
                            OnSlide.IconPainter.Draw(g, IconIds.Renumber, new RectangleF(0, 0, size, size), ink);
                            break;
                        case "IskCleanSlides":
                            {
                                // A sheet with an eraser (clean slides).
                                var k = size / 32f;
                                g.ScaleTransform(k, k);
                                using var pen = new Pen(ink, 2f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                                g.DrawLines(pen, new[] { new PointF(5, 3), new PointF(18, 3), new PointF(24, 9), new PointF(24, 20), new PointF(5, 20), new PointF(5, 3) });
                                using var eraser = new SolidBrush(Color.FromArgb(214, 72, 72));
                                var pts = new[] { new PointF(14, 24), new PointF(23, 15), new PointF(30, 22), new PointF(21, 31) };
                                g.FillPolygon(eraser, pts);
                                g.DrawPolygon(pen, pts);
                                g.DrawLine(pen, 17.5f, 27.5f, 26.5f, 18.5f);
                                break;
                            }
                        default:
                            {
                                // A sheet with a check mark (review / compatibility).
                                var k = size / 32f;
                                g.ScaleTransform(k, k);
                                using var pen = new Pen(ink, 2f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                                g.DrawLines(pen, new[] { new PointF(7, 3), new PointF(20, 3), new PointF(26, 9), new PointF(26, 29), new PointF(7, 29), new PointF(7, 3) });
                                g.DrawLines(pen, new[] { new PointF(20, 3), new PointF(20, 9), new PointF(26, 9) });
                                using var check = new Pen(Color.FromArgb(46, 125, 50), 3f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
                                g.DrawLines(check, new[] { new PointF(11, 18), new PointF(15, 23), new PointF(23, 13) });
                                break;
                            }
                    }
                }
                return PictureConverter.ToPicture(bmp);
            }
            catch (Exception ex)
            {
                Log.Error("GetPaintedImage " + control.Id, ex);
                return null;
            }
        }


        /// <summary>Ribbon image of the anchor toggle: the abstract "connect" pictogram in the Office theme ink.</summary>
        public object? GetAnchorImage(Office.IRibbonControl control)
        {
            try
            {
                var size = (int)Math.Round(16 * DeviceScale());
                using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                    OnSlide.IconPainter.Draw(g, IconIds.Connect, new RectangleF(0, 0, size, size), OfficeTheme.IsDark() ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40));
                return PictureConverter.ToPicture(bmp);
            }
            catch (Exception ex) { Log.Error("GetAnchorImage", ex); return null; }
        }

        /// <summary>Ribbon image of the motion toggle (gear with a turning arrow) in the Office theme ink.</summary>
        /// <summary>"Line weights": three lines of growing width (thin, medium, thick), drawn for the theme.</summary>
        public object? GetLineGroupImage(Office.IRibbonControl control)
        {
            try
            {
                var k = DeviceScale();
                var size = (int)Math.Round(16 * k);
                using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var ink = OfficeTheme.IsDark() ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40);
                    foreach (var (y, w) in new[] { (3.5f, 1f), (8f, 2f), (13f, 3.2f) })
                        using (var pen = new Pen(ink, (float)(w * k)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                            g.DrawLine(pen, (float)(2 * k), (float)(y * k), (float)(14 * k), (float)(y * k));
                }
                return PictureConverter.ToPicture(bmp);
            }
            catch (Exception ex) { Log.Error("GetLineGroupImage", ex); return null; }
        }

        public object? GetMotionImage(Office.IRibbonControl control)
        {
            try
            {
                var size = (int)Math.Round(16 * DeviceScale());
                using var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                    OnSlide.IconPainter.Draw(g, IconIds.Motion, new RectangleF(0, 0, size, size), OfficeTheme.IsDark() ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40));
                return PictureConverter.ToPicture(bmp);
            }
            catch (Exception ex) { Log.Error("GetMotionImage", ex); return null; }
        }

        public object? GetGroupImage(Office.IRibbonControl control)
        {
            try
            {
                var idx = control.Id.LastIndexOf('_');
                if (_registry is null || idx < 0 || !int.TryParse(control.Id.Substring(idx + 1), out var n)) return null;
                var groups = RibbonGroups();
                if (n >= groups.Count) return null;
                var cat = _categories.FirstOrDefault(c => c.ModuleId == groups[n].Modules[0].Id);
                var item = cat is null ? null : _registry.Library.FirstOrDefault(i => i.Category == cat.Id);
                return item is null ? null : PictureConverter.ToPicture(Thumbnail(item, 32));
            }
            catch (Exception ex)
            {
                Log.Error("GetGroupImage", ex);
                return null;
            }
        }

        public int GetItemCount(Office.IRibbonControl control) => ItemsOf(control).Count;

        public string GetGalleryItemId(Office.IRibbonControl control, int index)
        {
            var items = ItemsOf(control);
            return index >= 0 && index < items.Count ? items[index].Id : "";
        }

        public string GetItemScreentip(Office.IRibbonControl control, int index)
        {
            var items = ItemsOf(control);
            return index >= 0 && index < items.Count ? items[index].Name.Get(_lang) : "";
        }

        public object? GetGalleryItemImage(Office.IRibbonControl control, int index)
        {
            try
            {
                var items = ItemsOf(control);
                return index >= 0 && index < items.Count ? PictureConverter.ToPicture(Thumbnail(items[index], 40)) : null;
            }
            catch (Exception ex)
            {
                Log.Error("GetGalleryItemImage", ex);
                return null;
            }
        }

        public void OnGalleryAction(Office.IRibbonControl control, string selectedId, int selectedIndex)
        {
            try
            {
                var item = _registry?.Item(selectedId);
                if (item is null) return;
                // Inserted at once and selected (maintainer 2026-11-26: nothing hangs on the pointer, the gallery closes).
                if (_onSlide?.InsertNow(item) == true) return;
                InsertItem(item.Id);
            }
            catch (Exception ex)
            {
                Log.Error("OnGalleryAction " + selectedId, ex);
                MessageBox.Show(T("The element could not be inserted. Details are in the log: ", "Das Element konnte nicht eingefügt werden. Details im Protokoll: ") + Log.File,
                    "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>Size of the on-slide controls (1 = normal, 1.25 = larger); the selection is armed again at the new size.</summary>
        internal void SetControlSize(double factor)
        {
            AddInSettings.UiScale = factor;
            Log.Info("Control size " + AddInSettings.UiScale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            _ribbon?.InvalidateControl("IskLargeControls");
            _onSlide?.Rearm();
        }

        public bool GetTogglePressed(Office.IRibbonControl control) => control.Id switch
        {
            "IskSnap" => AddInSettings.Snap,
            "IskBar" => AddInSettings.Bar,
            "IskAnchor" => AddInSettings.Anchor,
            "IskMotion" => AddInSettings.Motion,
            "IskLargeControls" => AddInSettings.UiScale > 1.01,
            _ => false,
        };

        public void OnToggle(Office.IRibbonControl control, bool pressed)
        {
            if (control.Id == "IskSnap") AddInSettings.Snap = pressed;
            else if (control.Id == "IskBar") AddInSettings.Bar = pressed;
            else if (control.Id == "IskAnchor") AddInSettings.Anchor = pressed;
            else if (control.Id == "IskMotion") AddInSettings.Motion = pressed;
            else if (control.Id == "IskLargeControls") SetControlSize(pressed ? 1.25 : 1.0);
        }

        /// <summary>Thumbnail of a library item (cached per item, size and theme); ink follows the Office theme.</summary>
        private Bitmap Thumbnail(LibraryItem item, int logicalSize)
        {
            var dark = OfficeTheme.IsDark();
            var size = (int)Math.Round(logicalSize * DeviceScale());
            var key = item.Id + "|" + size + "|" + (dark ? "d" : "l");
            if (_images.TryGetValue(key, out var cached)) return cached;
            var registry = _registry!;
            var doc = SketchDocument.Create();
            var obj = registry.Create(item, new Vec2(100, 100));
            doc = Edits.Add(doc, doc.Pages[0].Id, obj);
            var prims = registry.Render(obj, new RenderContext(doc, _lang));
            var ink = dark ? Color.FromArgb(230, 230, 230) : Color.FromArgb(40, 40, 40);
            var bmp = ThumbnailRenderer.Render(prims, size, ink, Color.Transparent);
            _images[key] = bmp;
            return bmp;
        }

        /// <summary>Inserts a library item as native shapes in the middle of the current slide (one undo step).</summary>
        internal PowerPoint.Shape? InsertItem(string itemId)
        {
            if (_app is null || _registry is null) return null;
            var item = _registry.Item(itemId) ?? throw new KeyNotFoundException("Unknown library item " + itemId);
            var slide = CurrentSlide(_app);
            if (slide is null)
            {
                MessageBox.Show(T("Please select a slide first.", "Bitte zuerst eine Folie auswählen."), "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            var setup = slide.Parent is PowerPoint.Presentation p ? p.PageSetup : _app.ActivePresentation.PageSetup;
            var pageMm = new Size2(setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
            var doc = SketchDocument.Create(pageMm);
            // Symbols take the slide's symbol size (UX review F2).
            var obj = OnSlide.SymbolSize.ForSlide(_registry, _registry.Create(item, new Vec2(pageMm.W / 2, pageMm.H / 2)), OnSlide.SlideStyle.Current(slide).Symbols);
            doc = Edits.Add(doc, doc.Pages[0].Id, obj);
            _app.StartNewUndoEntry();
            var last = OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang);
            last?.Select(Office.MsoTriState.msoTrue);
            Log.Info($"Inserted {item.Id} ({obj.Type}) as {(last?.Type == Office.MsoShapeType.msoGroup ? "group" : "shape")}");
            return last;
        }

        /// <summary>Inserts a library item at once in the visible part of the slide and selects it (gallery, sidebar).</summary>
        internal bool InsertNow(string itemId)
        {
            var item = _registry?.Item(itemId);
            if (item is null) return false;
            if (_onSlide?.InsertNow(item) == true) return true;
            return InsertItem(itemId) is not null;
        }

        /// <summary>Insert-at-pointer (outline follows the pointer until a click); kept for automation and UI tests.</summary>
        internal bool BeginPlacement(string itemId)
        {
            var item = _registry?.Item(itemId);
            return item is not null && _onSlide?.BeginPlacement(item) == true;
        }

        internal System.Collections.Generic.IEnumerable<string> LibraryItemIds() => _registry?.Library.Select(i => i.Id) ?? Enumerable.Empty<string>();

        /// <summary>Library rows for UI reviews: id, category, type, module and name, tab-separated.</summary>
        internal System.Collections.Generic.IEnumerable<string> LibraryCatalog()
            => _registry?.Library.Select(i => string.Join("\t", i.Id, i.Category, i.TypeId,
                   _categories.FirstOrDefault(c => c.Id == i.Category)?.ModuleId ?? "", i.Name.Get(_lang))) ?? Enumerable.Empty<string>();

        private static PowerPoint.Slide? CurrentSlide(PowerPoint.Application app)
        {
            try
            {
                if (app.Windows.Count == 0) return null;
                return app.ActiveWindow.View.Slide as PowerPoint.Slide;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Recolours the InventaSketch shapes of the current slide to black/white (line-drawing style).</summary>
        /// <summary>
        /// Switches the InventaSketch elements of the slide to black and white (line-drawing style) or back: every unit's model
        /// gets <see cref="DocumentSettings.Monochrome"/> and is re-rendered, so all colours (fills, text, highlighters)
        /// are mapped by the engine, stay black and white after later edits and come back when switched off.
        /// </summary>
        /// <summary>"Search &amp; insert": the insert box at the pointer (as Ctrl+Space on the slide).</summary>
        public void OnSearchInsert(Office.IRibbonControl control)
        {
            try
            {
                _onSlide?.OpenInsertBox();
            }
            catch (Exception ex)
            {
                Log.Error("Search & insert", ex);
            }
        }

        /// <summary>
        /// Black and white, line weights and accent colour belong to the slide: their pressed states are read again when
        /// another slide becomes current. Snap, bar, anchor and motion are user settings and stay as they are.
        /// </summary>
        private void InvalidateSlideStyle()
        {
            if (_ribbon is null) return;
            _ribbon.InvalidateControl("IskMonochrome");
            foreach (var g in Style.LineGroups)
                _ribbon.InvalidateControl("IskLineGroup" + g.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_'));
            _ribbon.InvalidateControl("IskAccentNone");
            foreach (var (id, _, _) in Accents.Presets) _ribbon.InvalidateControl("IskAccent_" + id);
            _ribbon.InvalidateControl("IskColorByOff");
            _ribbon.InvalidateControl("IskColorByMedium");
            foreach (var f in OnSlide.SymbolSize.Factors)
                _ribbon.InvalidateControl("IskSymbols" + f.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_'));
        }

        /// <summary>Pressed state of the black-and-white toggle: the current slide's style.</summary>
        public bool GetMonochromePressed(Office.IRibbonControl control)
        {
            try { return _app is not null && CurrentSlide(_app) is PowerPoint.Slide slide && OnSlide.SlideStyle.Current(slide).Mono; }
            catch { return false; }
        }

        public void OnMonochromeToggle(Office.IRibbonControl control, bool pressed) => SetMonochrome(pressed);

        /// <summary>Black and white for the current slide (slide style, so later elements take it) and its units; one undo step.</summary>
        /// <summary>Pressed while the selected text, or every selected element/shape, is in all capitals.</summary>
        public bool GetAllCapsPressed(Office.IRibbonControl control)
        {
            try
            {
                if (_app?.ActiveWindow?.Selection is not PowerPoint.Selection sel) return false;
                if (sel.Type == PowerPoint.PpSelectionType.ppSelectionText) return sel.TextRange2.Font.Allcaps == Office.MsoTriState.msoTrue;
                if (sel.Type != PowerPoint.PpSelectionType.ppSelectionShapes) return false;
                var any = false;
                foreach (PowerPoint.Shape shape in sel.ShapeRange)
                {
                    if (OnSlide.SketchUnits.Read(shape) is { } unit)
                    {
                        if (!unit.Doc.Objects.Values.All(o => o.Style?.Caps == true)) return false;
                    }
                    else if (shape.HasTextFrame == Office.MsoTriState.msoTrue)
                    {
                        if (shape.TextFrame2.TextRange.Font.Allcaps != Office.MsoTriState.msoTrue) return false;
                    }
                    else continue;
                    any = true;
                }
                return any;
            }
            catch (Exception ex)
            {
                Log.Error("GetAllCapsPressed", ex);
                return false;
            }
        }

        /// <summary>
        /// All caps on or off: native text through PowerPoint's own attribute; InventaSketch elements through their style
        /// (<see cref="Style.Caps"/>), so the model text keeps its case and every host shows capitals. One undo step.
        /// </summary>
        public void OnAllCapsToggle(Office.IRibbonControl control, bool pressed)
        {
            try
            {
                if (_app?.ActiveWindow?.Selection is not PowerPoint.Selection sel || _registry is null) return;
                var state = pressed ? Office.MsoTriState.msoTrue : Office.MsoTriState.msoFalse;
                _app.StartNewUndoEntry();
                if (sel.Type == PowerPoint.PpSelectionType.ppSelectionText) sel.TextRange2.Font.Allcaps = state;
                else if (sel.Type == PowerPoint.PpSelectionType.ppSelectionShapes && CurrentSlide(_app) is PowerPoint.Slide slide)
                {
                    var shapes = new List<PowerPoint.Shape>();
                    var reselect = new List<PowerPoint.Shape>();
                    foreach (PowerPoint.Shape shape in sel.ShapeRange) shapes.Add(shape);
                    foreach (var shape in shapes)
                    {
                        if (OnSlide.SketchUnits.Read(shape) is { } unit)
                        {
                            var ids = unit.Doc.Objects.Keys.ToList();
                            var doc = Edits.Update(unit.Doc, ids, o => o with { Style = (o.Style ?? new Style()) with { Caps = pressed ? true : null } });
                            if (OnSlide.SketchUnits.Replace(slide, unit, doc, _registry, _lang) is { } redrawn) reselect.Add(redrawn);
                        }
                        else if (shape.HasTextFrame == Office.MsoTriState.msoTrue) { shape.TextFrame2.TextRange.Font.Allcaps = state; reselect.Add(shape); }
                    }
                    // Redrawn units are new shapes: select them again so the toggle (and the bar) show the state.
                    for (var k = 0; k < reselect.Count; k++) reselect[k].Select(k == 0 ? Office.MsoTriState.msoTrue : Office.MsoTriState.msoFalse);
                }
                Log.Info("All caps " + (pressed ? "on" : "off"));
                _ribbon?.InvalidateControl("IskAllCaps");
            }
            catch (Exception ex)
            {
                Log.Error("OnAllCapsToggle", ex);
            }
        }

        private void SetMonochrome(bool on)
        {
            try
            {
                if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return;
                var units = OnSlide.SketchUnits.All(slide);
                _app.StartNewUndoEntry();
                // Slide-wide: new elements on the slide take it too.
                OnSlide.SlideStyle.Write(slide, OnSlide.SlideStyle.Current(slide) with { Mono = on });
                foreach (var u in units)
                {
                    if (u.Doc.Settings.Monochrome == on) continue;
                    var doc = u.Doc with { Settings = u.Doc.Settings with { Monochrome = on } };
                    OnSlide.SketchUnits.Replace(slide, u, doc, _registry, _lang);
                }
                Log.Info($"Black and white {(on ? "on" : "off")} for {units.Count} unit(s)");
                _ribbon?.InvalidateControl("IskMonochrome");
            }
            catch (Exception ex)
            {
                Log.Error("SetMonochrome", ex);
            }
        }
        /// <summary>Line group of the current slide (its style, else the first unit's, else the standard 0.5).</summary>
        private double CurrentLineGroup()
        {
            if (_app is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return Style.DesignLineGroup;
            return OnSlide.SlideStyle.Current(slide).Group ?? Style.DesignLineGroup;
        }

        public bool GetLineGroupPressed(Office.IRibbonControl control)
        {
            try
            {
                return double.TryParse(control.Tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var g)
                       && Math.Abs(g - CurrentLineGroup()) < 1e-9;
            }
            catch { return false; }
        }

        /// <summary>
        /// Sets the ISO 128 line group of the slide: stored as the slide style and every unit re-rendered with it (one undo
        /// step); new elements on the slide take it too.
        /// </summary>
        public void OnLineGroup(Office.IRibbonControl control, bool pressed)
        {
            try
            {
                if (double.TryParse(control.Tag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var g)) ApplyLineGroup(g);
            }
            catch (Exception ex)
            {
                Log.Error("OnLineGroup", ex);
            }
        }

        /// <summary>The ISO 128 line group <paramref name="g"/> for the current slide (slide style + every unit redrawn).</summary>
        public bool GetAccentPressed(Office.IRibbonControl control)
        {
            try
            {
                // "none" = the original colours (customUI attributes must not be empty).
                var original = control.Tag is null or "" or "none";
                if (_app is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return original;
                var current = OnSlide.SlideStyle.Current(slide).Accent;
                var preset = Accents.Presets.FirstOrDefault(p => p.Id == control.Tag);
                return original ? current is null : preset.Id is not null && preset.Color == current;
            }
            catch { return false; }
        }

        public void OnAccent(Office.IRibbonControl control, bool pressed)
        {
            try { ApplyAccent(control.Tag is null or "none" ? "" : control.Tag); }
            catch (Exception ex) { Log.Error("OnAccent", ex); }
        }

        /// <summary>
        /// The accent colour for the current slide (preset id, #rrggbb or "" for the original colours): stored as the slide
        /// style and every unit redrawn with it (one undo step); new elements on the slide take it too.
        /// </summary>
        internal bool ApplyAccent(string value)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return false;
            var v = (value ?? "").Trim();
            var preset = Accents.Presets.FirstOrDefault(p => string.Equals(p.Id, v, StringComparison.OrdinalIgnoreCase));
            var accent = v.Length == 0 ? null : preset.Id is not null ? preset.Color : Accents.Normalize(v);
            if (v.Length > 0 && accent is null) return false;
            var units = OnSlide.SketchUnits.All(slide);
            _app.StartNewUndoEntry();
            OnSlide.SlideStyle.Write(slide, OnSlide.SlideStyle.Current(slide) with { Accent = accent });
            foreach (var u in units)
            {
                if (u.Doc.Settings.Accent == accent) continue;
                OnSlide.SketchUnits.Replace(slide, u, u.Doc with { Settings = u.Doc.Settings with { Accent = accent } }, _registry, _lang);
            }
            _ribbon?.Invalidate();
            Log.Info($"Accent {accent ?? "original"} for {units.Count} unit(s)");
            return true;
        }

        /// <summary>True once PowerPoint has loaded the ribbon (an invalid ribbon XML is dropped silently; UI tests check this).</summary>
        internal bool RibbonLoaded => _ribbon is not null;

        /// <summary>"Import …": asks for a CSV/TSV, GeoJSON/GPX or SVG/DXF file and imports it (<see cref="ImportData"/>).</summary>
        private void ImportDataFile()
        {
            // Plotting or drawing code on the clipboard (matplotlib, pgfplots, TikZ): offer to import it without a file.
            try
            {
                var clip = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                if (clip is not null && CodeImportFormat.Detect(clip) is { } kind
                    && MessageBox.Show(T("The clipboard holds " + kind + " code. Import it?", "Die Zwischenablage enthält " + kind + "-Code. Importieren?"),
                        "InventaSketch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    MessageBox.Show(ImportCode(clip), "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            catch (Exception ex) { Log.Error("Clipboard code", ex); }
            using var dialog = new OpenFileDialog
            {
                Title = T("Import", "Importieren"),
                Filter = T("All importable files", "Alle importierbaren Dateien") + " (*.csv;*.tsv;*.txt;*.geojson;*.json;*.gpx;*.svg;*.dxf;*.py;*.tex;*.tikz;*.pgf;*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.csv;*.tsv;*.txt;*.geojson;*.json;*.gpx;*.svg;*.dxf;*.py;*.tex;*.tikz;*.pgf;*.png;*.jpg;*.jpeg;*.bmp;*.gif|"
                    + T("Plotting and drawing code (matplotlib, pgfplots, TikZ)", "Diagramm- und Zeichencode (matplotlib, pgfplots, TikZ)") + " (*.py;*.tex;*.tikz;*.pgf)|*.py;*.tex;*.tikz;*.pgf|"
                    + T("Chart pictures", "Diagrammbilder") + " (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|"
                    + T("Drawings", "Zeichnungen") + " (*.svg;*.dxf)|*.svg;*.dxf|"
                    + T("Data files", "Datendateien") + " (*.csv;*.tsv;*.txt;*.geojson;*.json;*.gpx)|*.csv;*.tsv;*.txt;*.geojson;*.json;*.gpx|"
                    + T("All files", "Alle Dateien") + " (*.*)|*.*",
            };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            if (IsPictureFile(dialog.FileName))
            {
                var note = ChartFromPictureFile(dialog.FileName);
                if (note is not null) MessageBox.Show(note, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var message = ImportData(dialog.FileName, System.IO.File.ReadAllText(dialog.FileName));
            if (message is not null) MessageBox.Show(message, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Imports a data file onto the current slide (one undo step): GeoJSON/GPX as map routes and markers fitted into the
        /// slide (one unit), a table (CSV/TSV) as the data of the selected chart or of a new chart. Returns a message for the
        /// user if nothing could be imported, else null.
        /// </summary>
        internal string? ImportData(string fileName, string text)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return T("Please select a slide first.", "Bitte zuerst eine Folie auswählen.");
            var setup = _app.ActivePresentation.PageSetup;
            var pageMm = new Size2(setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
            var ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
            if (ext is ".py" or ".tex" or ".tikz" or ".pgf" || ext is ".txt" && CodeImportFormat.Detect(text) is not null)
                return ImportCode(text);
            if (VectorImport.IsVectorFile(fileName, text))
            {
                // A vector drawing as editable basic shapes, grouped into one unit (real size if it has units and fits).
                VectorImport.Drawing? drawing;
                try { drawing = VectorImport.Parse(text); }
                catch (Exception ex) { Log.Error("Vector import", ex); return T("The drawing could not be read: ", "Die Zeichnung konnte nicht gelesen werden: ") + ex.Message; }
                var objects = drawing is null ? new List<SketchObject>() : VectorImport.Elements(_registry, drawing, pageMm).ToList();
                if (objects.Count == 0) return T("The drawing has no lines, shapes or texts that can be imported.", "Die Zeichnung enthält keine importierbaren Linien, Formen oder Texte.");
                var gid = Ids.New("g");
                var doc = SketchDocument.Create(pageMm);
                doc = Edits.Add(doc, doc.Pages[0].Id, objects.Select(o => o with { GroupId = gid }).ToArray());
                _app.StartNewUndoEntry();
                OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang)?.Select(Office.MsoTriState.msoTrue);
                Log.Info($"Imported {objects.Count} shape(s) from {System.IO.Path.GetFileName(fileName)}");
                return null;
            }
            if (Imports.IsGeoFile(fileName, text))
            {
                var geo = Imports.ParseGeo(text);
                var objects = geo is null ? new List<SketchObject>() : Imports.GeoElements(_registry, geo, pageMm).ToList();
                if (objects.Count == 0) return T("The file has no lines or points to import.", "Die Datei enthält keine Linien oder Punkte zum Importieren.");
                var doc = SketchDocument.Create(pageMm);
                doc = Edits.Add(doc, doc.Pages[0].Id, objects.ToArray());
                _app.StartNewUndoEntry();
                OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang)?.Select(Office.MsoTriState.msoTrue);
                Log.Info($"Imported {objects.Count} map element(s) from {System.IO.Path.GetFileName(fileName)}");
                return null;
            }
            var data = Imports.CsvToChartData(text);
            if (data.Length == 0) return T("The file has no rows.", "Die Datei enthält keine Zeilen.");
            bool HasData(SketchObject o) => _registry.Type(o.Type)?.Parameters.Any(p => p.Key == "data") == true;
            _app.StartNewUndoEntry();
            // The selected chart takes the data; otherwise a new chart in the middle of the slide.
            OnSlide.SketchUnit? selected = null;
            try
            {
                var sel = _app.ActiveWindow.Selection;
                if (sel.Type is PowerPoint.PpSelectionType.ppSelectionShapes)
                    foreach (PowerPoint.Shape sh in sel.ShapeRange)
                        if (OnSlide.SketchUnits.Read(sh) is { } u && u.Objects.Any(HasData)) { selected = u; break; }
            }
            catch (Exception ex) { Log.Error("Import selection", ex); }
            if (selected is not null)
            {
                var ids = selected.Objects.Where(HasData).Select(o => o.Id).Take(1).ToList();
                OnSlide.SketchUnits.Replace(slide, selected, Edits.Update(selected.Doc, ids, o => o.WithParam("data", data)), _registry, _lang);
            }
            else
            {
                var item = _registry.Library.FirstOrDefault(i => i.TypeId.StartsWith("chart.", StringComparison.Ordinal) && _registry.Type(i.TypeId)!.Parameters.Any(p => p.Key == "data"));
                if (item is null) return T("No chart type is installed.", "Kein Diagrammtyp installiert.");
                var doc = SketchDocument.Create(pageMm);
                doc = Edits.Add(doc, doc.Pages[0].Id, _registry.Create(item, new Vec2(pageMm.W / 2, pageMm.H / 2)).WithParam("data", data));
                OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang)?.Select(Office.MsoTriState.msoTrue);
            }
            Log.Info("Imported chart data from " + System.IO.Path.GetFileName(fileName));
            return null;
        }

        /// <summary>
        /// Imports plotting or drawing code (read, never executed): matplotlib and pgfplots become charts and figures, TikZ
        /// drawings basic shapes, lines, arrows and texts (one group), all in one unit and one undo step. Returns the report.
        /// </summary>
        internal string ImportCode(string text)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return T("Please select a slide first.", "Bitte zuerst eine Folie auswählen.");
            var setup = _app.ActivePresentation.PageSetup;
            var pageMm = new Size2(setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
            var format = CodeImportFormat.Detect(text);
            if (format is null) return T("The text is neither a matplotlib script nor pgfplots or TikZ code.", "Der Text ist weder ein matplotlib-Skript noch pgfplots- oder TikZ-Code.");
            var report = new CodeImportReport();
            var created = new List<SketchObject>();
            if (format is CodeImportFormat.Matplotlib or CodeImportFormat.Pgfplots)
            {
                var result = format == CodeImportFormat.Matplotlib
                    ? InventaSketch.Modules.Charts.ChartCodeImport.Matplotlib(_registry, text, pageMm)
                    : InventaSketch.Modules.Charts.ChartCodeImport.Pgfplots(_registry, text, pageMm);
                created.AddRange(result.Charts);
                report.Add(result.Report);
            }
            if (format == CodeImportFormat.Tikz || format == CodeImportFormat.Pgfplots && text.Contains("\\begin{tikzpicture}"))
            {
                var drawing = TikzImport.Parse(text, report, skipAxisPictures: format == CodeImportFormat.Pgfplots);
                var shapes = TikzImport.Elements(_registry, drawing, pageMm).ToList();
                if (shapes.Count > 1)
                {
                    var gid = Ids.New("g");
                    shapes = shapes.Select(o => o with { GroupId = gid }).ToList();
                }
                created.AddRange(shapes);
            }
            var lines = new List<string>();
            if (created.Count > 0)
            {
                var doc = SketchDocument.Create(pageMm);
                doc = Edits.Add(doc, doc.Pages[0].Id, created.ToArray());
                _app.StartNewUndoEntry();
                OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang)?.Select(Office.MsoTriState.msoTrue);
                lines.Add(report.Skipped.Count == 0 ? T("Imported completely.", "Vollständig importiert.")
                    : T("Imported; " + report.Skipped.Count + " part(s) were not imported:", "Importiert; " + report.Skipped.Count + " Teil(e) wurden nicht importiert:"));
            }
            else lines.Add(T("Nothing could be imported:", "Nichts konnte importiert werden:"));
            lines.AddRange(report.Skipped.Take(12).Select(k => (k.Line > 0 ? T("line ", "Zeile ") + k.Line + ": " : "") + k.Reason.Get(_lang)));
            if (report.Skipped.Count > 12) lines.Add("…");
            Log.Info($"Imported {format} code: {created.Count} element(s), {report.Skipped.Count} skipped");
            return string.Join("\n", lines);
        }

        /// <summary>"Clean slides …": the dialog, then the engine's cleaning of the chosen scope in one undo step and a report.</summary>
        private void CleanSlidesCommand()
        {
            try
            {
                if (_app is null || _registry is null || CurrentSlide(_app) is null) return;
                var hasSelection = ExportScope().Selection;
                var choice = CleanSlides.Ask(hasSelection, _lang, null);
                if (choice is null) return;
                _app.StartNewUndoEntry();
                var report = CleanSlides.Run(_app, _registry, choice, _lang);
                MessageBox.Show(report, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log.Error("Clean slides", ex);
            }
        }

        /// <summary>Clean slides without the dialog (automation).</summary>
        internal string CleanSlidesAuto(string scope, string mode, int seed)
        {
            if (_app is null || _registry is null) return "";
            var s = scope == "selection" ? CleanSlides.Scope.Selection : scope == "presentation" ? CleanSlides.Scope.Presentation : CleanSlides.Scope.Slide;
            var options = new SanitizeOptions { Mode = SanitizeOptions.ParseMode(mode) ?? SanitizeMode.Normalised, Seed = seed, StripMeta = true, Lang = _lang };
            _app.StartNewUndoEntry();
            return CleanSlides.Run(_app, _registry, new CleanSlides.Choice(s, options), _lang);
        }

        private static bool IsPictureFile(string path)
            => new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

        /// <summary>"Chart from picture …": the clipboard picture, else a picture file chosen by the user.</summary>
        private void ChartFromPictureCommand()
        {
            try
            {
                if (Clipboard.ContainsImage() && Clipboard.GetImage() is Bitmap clip)
                {
                    using (clip) ShowNote(ChartFromPicture(clip, T("clipboard", "Zwischenablage")));
                    return;
                }
                using var dialog = new OpenFileDialog
                {
                    Title = T("Chart from picture", "Diagramm aus Bild"),
                    Filter = T("Pictures", "Bilder") + " (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|" + T("All files", "Alle Dateien") + " (*.*)|*.*",
                };
                if (dialog.ShowDialog() != DialogResult.OK) return;
                ShowNote(ChartFromPictureFile(dialog.FileName));
            }
            catch (Exception ex)
            {
                Log.Error("Chart from picture", ex);
            }

            static void ShowNote(string? note)
            {
                if (note is not null) MessageBox.Show(note, "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        /// <summary>A picture file as a chart on the current slide (automation and the import dialog); returns the note for the user.</summary>
        internal string? ChartFromPictureFile(string path)
        {
            using var bmp = new Bitmap(path);
            return ChartFromPicture(bmp, System.IO.Path.GetFileName(path));
        }

        /// <summary>
        /// Charts v2 stage 5: the picture becomes an editable chart in the middle of the slide (one undo step, selected);
        /// returns what the user should know (what was read, whether values come from the axis labels).
        /// </summary>
        private string? ChartFromPicture(Bitmap picture, string source)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return T("Please select a slide first.", "Bitte zuerst eine Folie ausw\u00e4hlen.");
            var setup = _app.ActivePresentation.PageSetup;
            var pageMm = new Size2(setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
            var image = ToPixelImage(picture);
            var result = InventaSketch.Modules.Charts.Scanning.ChartFromPicture.Build(_registry, image, new Vec2(pageMm.W / 2, pageMm.H / 2), _lang);
            Log.Info($"Chart from picture ({source}, {picture.Width}x{picture.Height}): {(result.Chart is null ? "nothing found" : result.Chart.Type + ", " + result.Series + " series")}");
            if (result.Chart is null) return result.Message.Get(_lang);
            var doc = SketchDocument.Create(pageMm);
            doc = Edits.Add(doc, doc.Pages[0].Id, result.Chart);
            _app.StartNewUndoEntry();
            OnSlide.SketchUnits.Draw(slide, _registry, doc, _lang)?.Select(Office.MsoTriState.msoTrue);
            return result.Message.Get(_lang);
        }

        /// <summary>A bitmap as RGBA pixels for the scanner.</summary>
        internal static InventaSketch.Modules.Charts.Scanning.PixelImage ToPixelImage(Bitmap source)
        {
            using var bmp = new Bitmap(source.Width, source.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.White); g.DrawImage(source, 0, 0, source.Width, source.Height); }
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var argb = new int[bmp.Width * bmp.Height];
                for (var y = 0; y < bmp.Height; y++)
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, argb, y * bmp.Width, bmp.Width);
                return InventaSketch.Modules.Charts.Scanning.PixelImage.FromArgb(bmp.Width, bmp.Height, argb);
            }
            finally { bmp.UnlockBits(data); }
        }

        /// <summary>Tag of the comparison marks (native shapes, not InventaSketch units).</summary>
        internal const string DiffTag = "ISK_DIFF";

        /// <summary>
        /// Variants: compares the InventaSketch elements of the current slide with the previous slide (a duplicate keeps the
        /// elements' ids, <see cref="Variants"/>) and marks them on the current slide – added green, changed orange, removed as
        /// a dashed grey frame where they were – with a legend. Called again, it removes the marks. One undo step. Returns a
        /// message for the user when there is nothing to compare, else null.
        /// </summary>
        internal string? CompareWithPrevious()
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return T("Please select a slide first.", "Bitte zuerst eine Folie auswählen.");
            _app.StartNewUndoEntry();
            var marks = slide.Shapes.Cast<PowerPoint.Shape>().Where(sh => { try { return sh.Tags[DiffTag] == "1"; } catch { return false; } }).ToList();
            if (marks.Count > 0)
            {
                foreach (var m in marks) m.Delete();
                Log.Info($"Comparison marks removed ({marks.Count})");
                return null;
            }
            if (slide.SlideIndex < 2) return T("There is no previous slide to compare with.", "Es gibt keine vorherige Folie zum Vergleichen.");
            var previous = _app.ActivePresentation.Slides[slide.SlideIndex - 1];
            SketchDocument Doc(PowerPoint.Slide sl)
            {
                var doc = SketchDocument.Create();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var objs = OnSlide.SketchUnits.All(sl).SelectMany(u => u.Objects).Where(o => seen.Add(o.Id)).ToArray();
                return objs.Length == 0 ? doc : Edits.Add(doc, doc.Pages[0].Id, objs);
            }
            var before = Doc(previous);
            var after = Doc(slide);
            var diff = Variants.Diff(before, after);
            if (diff.None) return T("No differences to the previous slide.", "Keine Unterschiede zur vorherigen Folie.");
            void Mark(SketchDocument doc, string id, int bgr, bool dashed)
            {
                if (doc.Get(id) is not { } o) return;
                var r = Variants.Bounds(doc, o);
                var pad = 1.5;
                var box = slide.Shapes.AddShape(Office.MsoAutoShapeType.msoShapeRoundedRectangle,
                    (float)((r.X - pad) * Geo.PtPerMm), (float)((r.Y - pad) * Geo.PtPerMm), (float)Math.Max(4, (r.W + 2 * pad) * Geo.PtPerMm), (float)Math.Max(4, (r.H + 2 * pad) * Geo.PtPerMm));
                box.Fill.Visible = Office.MsoTriState.msoFalse;
                box.Line.ForeColor.RGB = bgr;
                box.Line.Weight = 2f;
                if (dashed) box.Line.DashStyle = Office.MsoLineDashStyle.msoLineDash;
                box.Name = "ISK_DIFF " + id;
                box.Tags.Add(DiffTag, "1");
            }
            // Colours as 0x00BBGGRR (PowerPoint RGB): green, orange, grey.
            const int green = 0x3C9A2E, orange = 0x0080F5, grey = 0x8C8C8C;
            foreach (var id in diff.Added) Mark(after, id, green, false);
            foreach (var id in diff.Changed) Mark(after, id, orange, false);
            foreach (var id in diff.Removed) Mark(before, id, grey, true);
            var w = _app.ActivePresentation.PageSetup.SlideWidth;
            var legend = slide.Shapes.AddTextbox(Office.MsoTextOrientation.msoTextOrientationHorizontal, w - 250, 6, 244, 20);
            legend.TextFrame.TextRange.Text = T($"Compared with slide {previous.SlideIndex}: {diff.Added.Count} added, {diff.Changed.Count} changed, {diff.Removed.Count} removed",
                $"Vergleich mit Folie {previous.SlideIndex}: {diff.Added.Count} neu, {diff.Changed.Count} geändert, {diff.Removed.Count} entfernt");
            legend.TextFrame.TextRange.Font.Size = 9;
            legend.TextFrame.TextRange.ParagraphFormat.Alignment = PowerPoint.PpParagraphAlignment.ppAlignRight;
            legend.Name = "ISK_DIFF legend";
            legend.Tags.Add(DiffTag, "1");
            Log.Info($"Compared slide {slide.SlideIndex} with {previous.SlideIndex}: +{diff.Added.Count} ~{diff.Changed.Count} -{diff.Removed.Count}");
            return null;
        }

        /// <summary>Compatibility check of the presentation for profile <paramref name="profileId"/> (automation, UI tests).</summary>
        internal List<PatentCheck.Item> RunPatentCheck(string profileId)
        {
            if (_app is null || _registry is null) return new List<PatentCheck.Item>();
            var profile = InventaSketch.Modules.Patent.PatentProfiles.All.FirstOrDefault(p => p.Id == profileId) ?? InventaSketch.Modules.Patent.PatentProfiles.CommonSafe;
            return PatentCheck.Run(_app.ActivePresentation, _registry, profile);
        }

        /// <summary>Button ids of the floating bar as last shown (UI tests).</summary>
        internal string LastBarIds() => _onSlide?.LastBarIds ?? "";

        /// <summary>Screen rectangle of the floating bar as last shown (UI tests).</summary>
        internal string LastBarRect() => _onSlide?.LastBarRect ?? "";
        internal string CalcSheetText(string mode, bool insert) => _onSlide?.CalcSheetText(mode, insert) ?? "";

        internal bool ApplyLineGroup(double g)
        {
            if (_app is null || _registry is null || CurrentSlide(_app) is not PowerPoint.Slide slide) return false;
            if (!Style.LineGroups.Any(x => Math.Abs(x - g) < 1e-9)) return false;
            double? group = Math.Abs(g - Style.DesignLineGroup) < 1e-9 ? null : g;
            var units = OnSlide.SketchUnits.All(slide);
            _app.StartNewUndoEntry();
            OnSlide.SlideStyle.Write(slide, OnSlide.SlideStyle.Current(slide) with { Group = group });
            foreach (var u in units)
            {
                if (u.Doc.Settings.LineGroup == group) continue;
                OnSlide.SketchUnits.Replace(slide, u, u.Doc with { Settings = u.Doc.Settings with { LineGroup = group } }, _registry, _lang);
            }
            _ribbon?.Invalidate();
            Log.Info($"Line group {g.ToString(System.Globalization.CultureInfo.InvariantCulture)} for {units.Count} unit(s)");
            return true;
        }

        // ------------------------------------------------------------------ sidebar editor (custom task pane)

        /// <summary>Shows or hides the sidebar editor (ribbon toggle and automation).</summary>
        internal bool ShowEditor(bool visible)
        {
            if (_onSlide is null) return false;
            return _onSlide.OnUi(() =>
            {
                OnEditorToggle(null!, visible);
                _ribbon?.InvalidateControl("IskEditor");
                return ActivePane()?.Pane.Visible == true;
            });
        }

        /// <summary>Opens (or closes) the compatibility check window on the UI thread (automation, UI tests); true if it is open.</summary>
        internal bool ShowPatentCheck(bool visible)
        {
            if (_onSlide is null || _app is null || _registry is null) return false;
            return _onSlide.OnUi(() =>
            {
                _patentForm?.Close();
                _patentForm = null;
                if (visible) { _patentForm = new PatentCheckForm(_app, _registry, _lang); _patentForm.Show(); }
                return _patentForm is not null;
            });
        }

        /// <summary>Screen rectangle of a shape of the current slide (automation, UI tests).</summary>
        internal string ScreenRectOf(string shapeName) => _onSlide?.ScreenRectOf(shapeName) ?? "";

        internal string PartAtOf(string shapeName, double xPt, double yPt) => _onSlide?.PartAtOf(shapeName, xPt, yPt) ?? "";
        internal string SelectedPartKey() => _onSlide?.SelectedPartKey() ?? "";
        internal string LastHandles() => _onSlide?.LastHandles ?? "";
        internal string LastShownHandles() => _onSlide?.LastShownHandles ?? "";
        internal string LastHalo() => _onSlide?.LastHalo ?? "";
        internal string LastCommandIds() => _onSlide?.LastCommandIds ?? "";
        internal string LastPieItems() => _onSlide?.LastPieItems ?? "";
        internal string LastDropItems() => _onSlide?.LastDropItems ?? "";
        internal string DragHandlesOf(string shapeName) => _onSlide?.DragHandlesOf(shapeName) ?? "";

        internal string BuildPortsOf(string shapeName) => _onSlide?.BuildPortsOf(shapeName) ?? "";

        // Element values (Calc 2) for the automation object.
        internal string ValuesOf(string shapeName) => _onSlide?.ValuesOf(shapeName) ?? "";
        internal string ChecksOf(string shapeName) => _onSlide?.ChecksOf(shapeName) ?? "";
        internal bool MuteCheckOf(string checkId, bool mute) => _onSlide?.MuteCheckOf(checkId, mute) ?? false;
        internal bool SetCheckThresholdOf(string key, string lower, string upper) => _onSlide?.SetCheckThresholdOf(key, lower, upper) ?? false;
        internal string ValueSourcesOf(string shapeName) => _onSlide?.ValueSourcesOf(shapeName) ?? "";
        internal bool SetUnitPreferenceOf(string kind, string? unit) => _onSlide?.SetUnitPreferenceOf(kind, unit) ?? false;
        internal string SetValueOf(string shapeName, string key, string text) => _onSlide?.SetValueOf(shapeName, key, text) ?? "no on-slide controller";
        internal bool ClearValueOf(string shapeName, string key) => _onSlide?.ClearValueOf(shapeName, key) ?? false;
        internal bool ShowValuesOf(string shapeName, bool on) => _onSlide?.ShowValuesOf(shapeName, on) ?? false;
        internal string DragValueOf(string shapeName, string key, double si, bool preview) => _onSlide?.DragValueOf(shapeName, key, si, preview) ?? "";
        internal string ValueBadgeState() => _onSlide?.ValueBadgeState() ?? "";
        internal string LastValueBadge() => _onSlide?.LastValueBadge ?? "";
        internal bool ValueCardOpen(bool close) => _onSlide?.ValueCardOpen(close) ?? false;

        /// <summary>Runs a bar/pie command on the selected unit (automation).</summary>
        internal bool RunUnitCommand(string commandId) => _onSlide?.RunCommand(commandId) ?? false;

        /// <summary>Runs an input command with a scripted value instead of the prompt (automation).</summary>
        internal bool RunUnitCommand(string commandId, string input) => _onSlide?.RunCommand(commandId, input) ?? false;

        /// <summary>The selected unit's designations found on other slides ("W3=2,4"), for UI tests.</summary>
        internal string SameNameElsewhere() => _onSlide?.SameNameElsewhereText() ?? "";

        internal bool ActivateTab()
        {
            if (_onSlide is null || _ribbon is null) return false;
            return _onSlide.OnUi(() => { _ribbon.ActivateTab("IskTab"); return true; });
        }

        internal bool RunSidebarScript(string script)
        {
            if (_onSlide is null) return false;
            return _onSlide.OnUi(() => ActivePane() is { } pane && pane.Pane.Visible && pane.Content.Run(script));
        }

        internal string SidebarState() => _onSlide?.OnUi(() =>
            ActivePane() is { } pane && pane.Pane.Visible ? pane.State() : "") ?? "";

        private static double DeviceScale()
        {
            try
            {
                using var g = Graphics.FromHwnd(IntPtr.Zero);
                return Math.Max(1, g.DpiX / 96.0);
            }
            catch
            {
                return 1;
            }
        }

        public void CTPFactoryAvailable(Office.ICTPFactory CTPFactoryInst) => _ctpFactory = CTPFactoryInst;

        private PowerPoint.DocumentWindow? RibbonWindow(Office.IRibbonControl? control) =>
            control?.Context as PowerPoint.DocumentWindow ?? (_app is { } app && app.Windows.Count > 0 ? app.ActiveWindow : null);

        private Sidebar.SidebarBridge? PaneFor(PowerPoint.DocumentWindow? window) =>
            window is not null && _panes.TryGetValue(window.HWND, out var bridge) ? bridge : null;

        private Sidebar.SidebarBridge? ActivePane() => PaneFor(RibbonWindow(null));

        private void RemovePane(int key)
        {
            var bridge = _panes[key];
            _panes.Remove(key);
            Cleanup(() => bridge.Pane.VisibleStateChange -= PaneVisibilityChanged);
            Cleanup(bridge.Dispose);
        }

        private void PaneVisibilityChanged(Office.CustomTaskPane pane)
        {
            try
            {
                var bridge = _panes.Values.FirstOrDefault(p => p.Pane.Equals(pane));
                if (pane.Visible) bridge?.PushCurrentSelection();
                else bridge?.InvalidateContext();
                _ribbon?.InvalidateControl("IskEditor");
            }
            catch (Exception ex) { Log.Error("Sidebar visibility", ex); }
        }

        public bool GetEditorPressed(Office.IRibbonControl control)
        {
            try { return PaneFor(RibbonWindow(control))?.Pane.Visible == true; }
            catch { return false; }
        }

        public void OnEditorToggle(Office.IRibbonControl control, bool pressed)
        {
            try
            {
                var window = RibbonWindow(control);
                if (window is null) return;
                var bridge = PaneFor(window);
                if (bridge is null)
                {
                    if (!pressed || _ctpFactory is null || _app is null) return;
                    var setup = window.Presentation.PageSetup;
                    var pane = _ctpFactory.CreateCTP("InventaSketch.AddIn.TaskPane", "InventaSketch", window);
                    try
                    {
                        pane.DockPosition = Office.MsoCTPDockPosition.msoCTPDockPositionRight;
                        pane.Width = (int)Math.Round(400 * DeviceScale());
                        if (pane.ContentControl is not Sidebar.TaskPaneControl content)
                            throw new InvalidOperationException("PowerPoint could not create the sidebar control.");
                        content.Query = string.Format(CultureInfo.InvariantCulture, "?lang={0}&theme={1}&w={2:0.###}&h={3:0.###}",
                            _lang == Lang.De ? "de" : "en", OfficeTheme.IsDark() ? "dark" : "light",
                            setup.SlideWidth / Geo.PtPerMm, setup.SlideHeight / Geo.PtPerMm);
                        bridge = new Sidebar.SidebarBridge(_app, window, pane, content, () => _registry!, () => _lang, InsertNow);
                        pane.VisibleStateChange += PaneVisibilityChanged;
                        _panes.Add(window.HWND, bridge);
                    }
                    catch
                    {
                        Cleanup(pane.Delete);
                        throw;
                    }
                }
                bridge.Pane.Visible = pressed;
            }
            catch (Exception ex)
            {
                Log.Error("OnEditorToggle", ex);
                MessageBox.Show(T("The editor could not be opened. Details are in the log: ", "Der Editor konnte nicht geöffnet werden. Details im Protokoll: ") + Log.File,
                    "InventaSketch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void OnAbout(Office.IRibbonControl control)
        {
            try { AboutDialog.Show(null, _lang == Lang.De); }
            catch (Exception ex) { Log.Error("OnAbout", ex); }
        }
    }

    /// <summary>
    /// Converts a bitmap to IPictureDisp for ribbon images as a 32-bit top-down DIB with premultiplied alpha
    /// (PICTYPE_BITMAP), so thumbnails stay transparent on light and dark Office themes (AxHost's converter drops the
    /// alpha channel and leaves a white box). Ported from Slidemax (Brand.PictureConverter) with the copyright holder's
    /// approval. The picture owns the bitmap handle.
    /// </summary>
    internal static class PictureConverter
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct PictDesc
        {
            public int Size;
            public int Type;
            public IntPtr Handle;
            public IntPtr Palette;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ClrUsed;
            public int ClrImportant;
        }

        [System.Runtime.InteropServices.DllImport("oleaut32.dll")]
        private static extern int OleCreatePictureIndirect(ref PictDesc desc, ref Guid iid, bool own, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.IDispatch)] out object picture);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        private static Guid _pictureDisp = new("7BF80981-BF32-101A-8BBB-00AA00300CAB");

        public static object ToPicture(Image image)
        {
            using var bmp = new Bitmap(image);
            int w = bmp.Width, h = bmp.Height;
            // Top-down (negative height), BI_RGB, pixels premultiplied as GDI+ delivers them in PArgb.
            var header = new BitmapInfoHeader { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(BitmapInfoHeader)), Width = w, Height = -h, Planes = 1, BitCount = 32 };
            var hbitmap = CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
            if (hbitmap == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
            try
            {
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try
                {
                    var row = new byte[w * 4];
                    for (var y = 0; y < h; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                        System.Runtime.InteropServices.Marshal.Copy(row, 0, bits + y * w * 4, row.Length);
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
                var desc = new PictDesc { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(PictDesc)), Type = 1, Handle = hbitmap };
                System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(OleCreatePictureIndirect(ref desc, ref _pictureDisp, true, out var picture));
                return picture;
            }
            catch
            {
                DeleteObject(hbitmap);
                throw;
            }
        }
    }}
