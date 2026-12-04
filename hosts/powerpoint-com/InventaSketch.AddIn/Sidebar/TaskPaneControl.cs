using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace InventaSketch.AddIn.Sidebar
{
    /// <summary>
    /// Content of the InventaSketch custom task pane: a WebView2 hosting the same editor as the web add-in
    /// (sidebar.html: library, stage, inspector, pie menu, floating bar) from the add-in folder. Slide work goes through
    /// <see cref="SidebarBridge"/>. Created by Office through its ProgId (ICTPFactory.CreateCTP).
    /// </summary>
    [ComVisible(true)]
    [Guid("3E4B8064-5C25-452F-8F79-22581212A547")]
    [ProgId("InventaSketch.AddIn.TaskPane")]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class TaskPaneControl : UserControl
    {
        public const string HostName = "app.inventasketch";
        private static readonly object EnvironmentLock = new();
        private static Task<CoreWebView2Environment>? _environment;
        private static bool _loaderChecked;
        private readonly WebView2 _web;
        private bool _started;
        private volatile bool _editorReady;
        internal bool EditorReady => _editorReady;
        internal sealed record ScriptRun(int Id, bool Completed, bool? BooleanResult, string? Error);
        private int _scriptSequence;
        private ScriptRun _script = new(0, false, null, null);
        internal ScriptRun LastScript => Volatile.Read(ref _script);

        /// <summary>JSON messages posted by the editor (window.chrome.webview.postMessage).</summary>
        internal event Action<string>? MessageReceived;

        /// <summary>Query string for sidebar.html (language, theme, slide size); set before the pane is shown.</summary>
        internal string Query { get; set; } = "";

        public TaskPaneControl()
        {
            _web = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(_web);
            HandleCreated += (_, _) => _ = StartAsync();
        }

        public static string AppFolder => Path.Combine(Path.GetDirectoryName(typeof(TaskPaneControl).Assembly.Location)!, "App");

        private static Task<CoreWebView2Environment> GetEnvironment()
        {
            lock (EnvironmentLock)
            {
                if (!_loaderChecked)
                {
                    var dir = Path.GetDirectoryName(typeof(TaskPaneControl).Assembly.Location)!;
                    var arch = Environment.Is64BitProcess ? "win-x64" : "win-x86";
                    var loader = Path.Combine(dir, "runtimes", arch, "native");
                    if (Directory.Exists(loader))
                    {
                        try { CoreWebView2Environment.SetLoaderDllFolderPath(loader); }
                        catch (InvalidOperationException) { /* Another add-in has already initialized the process-wide loader. */ }
                    }
                    _loaderChecked = true;
                }
                // A writable user data folder is mandatory: the default would be next to POWERPNT.EXE.
                if (_environment is null || _environment.IsFaulted || _environment.IsCanceled)
                    _environment = CoreWebView2Environment.CreateAsync(null, Path.Combine(Log.Folder, "WebView2"), null);
                return _environment;
            }
        }

        private async Task StartAsync()
        {
            if (_started) return;
            _started = true;
            try
            {
                var env = await GetEnvironment();
                if (IsDisposed || Disposing) return;
                await _web.EnsureCoreWebView2Async(env);
                if (IsDisposed || Disposing) return;
                var core = _web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.SetVirtualHostNameToFolderMapping(HostName, AppFolder, CoreWebView2HostResourceAccessKind.Allow);
                core.NavigationStarting += (_, _) => _editorReady = false;
                core.WebMessageReceived += (_, e) =>
                {
                    try
                    {
                        if (!IsEditorPage(e.Source)) return;
                        var json = e.WebMessageAsJson;
                        if (!_editorReady)
                        {
                            using var message = System.Text.Json.JsonDocument.Parse(json);
                            if (message.RootElement.TryGetProperty("type", out var kind) && kind.GetString() == "ready") _editorReady = true;
                        }
                        MessageReceived?.Invoke(json);
                    }
                    catch (Exception ex) { Log.Error("Sidebar message", ex); }
                };
                if (!File.Exists(Path.Combine(AppFolder, "sidebar.html")))
                {
                    core.NavigateToString("<p style='font-family:Segoe UI;padding:12px'>InventaSketch: sidebar files missing (" + AppFolder + "). Run scripts\\install-com.ps1 after building hosts\\office-web.</p>");
                    return;
                }
                core.Navigate("https://" + HostName + "/sidebar.html" + Query);
                Log.Info("Sidebar started (WebView2 " + env.BrowserVersionString + ")");
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                Log.Error("Sidebar start", ex);
                var label = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = "InventaSketch: WebView2 could not be started. " + ex.Message,
                    Padding = new Padding(12),
                };
                Controls.Add(label);
                label.BringToFront();
            }
        }

        internal static bool IsEditorPage(string source) =>
            Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.IsDefaultPort && uri.Host == HostName && uri.AbsolutePath == "/sidebar.html";

        /// <summary>Starts a script in the ready editor without blocking the Office UI.</summary>
        internal bool Run(string script)
        {
            try
            {
                if (!_editorReady || !IsHandleCreated || IsDisposed || Disposing) return false;
                var pending = new ScriptRun(Interlocked.Increment(ref _scriptSequence), false, null, null);
                Interlocked.Exchange(ref _script, pending);
                // Office is handling a synchronous external COM call here. Give WebView2 its own turn on the
                // control's owning STA after the automation call has returned to PowerPoint's message loop.
                BeginInvoke(new Action(() => _ = RunScriptAsync(script, pending)));
                return true;
            }
            catch (Exception ex) { Log.Error("Sidebar script", ex); return false; }
        }

        private async Task RunScriptAsync(string script, ScriptRun pending)
        {
            try
            {
                if (!_editorReady || _web.CoreWebView2 is not { } core || !IsEditorPage(core.Source))
                    throw new InvalidOperationException("The sidebar editor is no longer open.");
                var result = await core.ExecuteScriptAsync(script).ConfigureAwait(false);
                bool? flag = result == "true" ? true : result == "false" ? false : null;
                Interlocked.CompareExchange(ref _script, pending with { Completed = true, BooleanResult = flag }, pending);
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref _script, pending with { Completed = true, Error = ex.Message }, pending);
                Log.Error("Sidebar script completion", ex);
            }
        }

        /// <summary>Sends a JSON message to the editor (window.chrome.webview "message" event).</summary>
        internal void Post(string json)
        {
            try { if (_web.CoreWebView2 is { } core && IsEditorPage(core.Source)) core.PostWebMessageAsJson(json); }
            catch (Exception ex) { Log.Error("Sidebar post", ex); }
        }
    }
}
