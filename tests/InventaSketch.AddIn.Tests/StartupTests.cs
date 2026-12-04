using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using InventaSketch.AddIn;
using InventaSketch.Core;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    /// <summary>Fast, robust start: Office must neither wait for the module library nor disable the add-in as slow.</summary>
    [Collection("Ribbon cache")]
    public class StartupTests
    {
        private static Assembly ResolveReference(Assembly requester, string name)
        {
            var reference = requester.GetReferencedAssemblies().Single(r => r.Name == name);
            var resolved = Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(reference.FullName, requester));
            return Assert.IsAssignableFrom<Assembly>(resolved);
        }

        [Fact]
        public void ResolverFollowsDirectAndTransitiveJsonReferences()
        {
            var addIn = typeof(Connect).Assembly;
            var json = ResolveReference(addIn, "System.Text.Json");
            var memory = ResolveReference(json, "System.Memory");
            var unsafeLibrary = ResolveReference(memory, "System.Runtime.CompilerServices.Unsafe");
            Assert.Equal("System.Runtime.CompilerServices.Unsafe", unsafeLibrary.GetName().Name);
            Assert.Equal("InventaSketch.Engine", ResolveReference(addIn, "InventaSketch.Engine").GetName().Name);
        }

        [Fact]
        public void ResolverLeavesUnrelatedRequestsToTheirOwnLoader()
        {
            var own = typeof(Connect).Assembly;
            var json = own.GetReferencedAssemblies().Single(r => r.Name == "System.Text.Json");
            Assert.Null(Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(json.FullName)));
            Assert.Null(Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(json.FullName, typeof(string).Assembly)));
            // Even a neighbouring, unrelated DLL with its own JSON reference has no edge from the add-in.
            Assert.Null(Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(json.FullName, typeof(StartupTests).Assembly)));
            Assert.Null(Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(typeof(StartupTests).Assembly.FullName, own)));
            json.SetPublicKeyToken(new byte[8]);
            Assert.Null(Connect.ResolveFromAddInDirectory(null, new ResolveEventArgs(json.FullName, own)));
        }

        // PowerPoint starts without the test host's binding redirects. Keep the new domain's cache in its temp folder.
        public sealed class StartupProbe : MarshalByRefObject
        {
            public bool WarmAndRoundTrip(string folder)
            {
                var binds = new List<string>();
                Assembly? Observe(object? _, ResolveEventArgs args)
                {
                    binds.Add(args.Name + " <- " + (args.RequestingAssembly?.FullName ?? "(none)") + " @ " + (args.RequestingAssembly?.Location ?? ""));
                    return null;
                }
                AppDomain.CurrentDomain.AssemblyResolve += Observe;
                RibbonCache.Folder = folder;
                try
                {
                    if (Connect.WarmRibbonCache() != 2) return false;
                    var drawing = SketchDocument.Create(new Size2(210, 297));
                    var reopened = DocumentJson.FromCompact(DocumentJson.ToCompact(drawing));
                    return reopened.Pages[0].Id == drawing.Pages[0].Id;
                }
                catch (Exception ex) { throw new InvalidOperationException(string.Join("\n", binds), ex); }
                finally { AppDomain.CurrentDomain.AssemblyResolve -= Observe; }
            }
        }

        [Fact]
        public void ColdStartWarmsTheRibbonAndReadsModelsWithoutHostBindingRedirects()
        {
            var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "isk-startup-" + Guid.NewGuid().ToString("N")));
            var config = Path.Combine(temp.FullName, "powerpoint.config");
            File.WriteAllText(config, "<configuration/>");
            var domain = AppDomain.CreateDomain("Isolated add-in startup", null,
                new AppDomainSetup { ApplicationBase = temp.FullName, ConfigurationFile = config });
            try
            {
                var probe = (StartupProbe)domain.CreateInstanceFromAndUnwrap(new Uri(typeof(StartupTests).Assembly.EscapedCodeBase).LocalPath, typeof(StartupProbe).FullName!);
                Assert.True(probe.WarmAndRoundTrip(temp.FullName));
            }
            finally
            {
                AppDomain.Unload(domain);
                temp.Delete(true);
            }
        }

        [Fact]
        public void ResilienceRepairsLoadBehaviorAndTheDoNotDisableEntry()
        {
            var store = new Dictionary<(string, string), int>();
            int? Read(string k, string n) => store.TryGetValue((k, n), out var v) ? v : null;
            bool registered = true;
            bool Exists(string k) => registered && k == Resilience.AddInKey;
            store[(Resilience.AddInKey, "LoadBehavior")] = 2; // Office reset it after a slow start
            var writes = Resilience.Repairs(Read, Exists);
            Assert.Equal(new[]
            {
                new RegistryWrite(Resilience.AddInKey, "LoadBehavior", 3),
                new RegistryWrite(@"Software\Microsoft\Office\16.0\PowerPoint\Resiliency\DoNotDisableAddinList", "InventaSketch.AddIn.Connect", 1),
            }, writes);
            foreach (var w in writes) store[(w.Key, w.Name)] = w.Value;
            Assert.Empty(Resilience.Repairs(Read, Exists));
            registered = false; // registered for all users only: nothing to repair here
            store.Clear();
            Assert.Empty(Resilience.Repairs(Read, Exists));
        }

        [Fact]
        public void OwnDisabledItemsAreRecognised()
        {
            Assert.True(Resilience.IsOwnDisabledItem(System.Text.Encoding.Unicode.GetBytes(@"C:\Users\x\AppData\Local\InventaSketch\AddIn\InventaSketch.AddIn.dll")));
            Assert.True(Resilience.IsOwnDisabledItem(System.Text.Encoding.Unicode.GetBytes("\u0001\0InventaSketch.AddIn.Connect\0")));
            Assert.False(Resilience.IsOwnDisabledItem(System.Text.Encoding.Unicode.GetBytes("Slidemax.AddIn.Connect")));
            Assert.False(Resilience.IsOwnDisabledItem(@"C:\Documents\InventaSketch\Project.pptx"));
            Assert.False(Resilience.IsOwnDisabledItem("InventaSketch.AddIn.Connect.Helper"));
            Assert.False(Resilience.IsOwnDisabledItem(@"C:\Addins\OtherInventaSketch.AddIn.dll"));
            Assert.False(Resilience.IsOwnDisabledItem(null));
        }

        [Fact]
        public void RibbonCacheIsBoundToTheBuild()
        {
            var old = RibbonCache.Folder;
            var dir = Path.Combine(Path.GetTempPath(), "isk-ribbon-" + Guid.NewGuid().ToString("N"));
            try
            {
                RibbonCache.Folder = dir;
                Assert.Null(RibbonCache.Load(Lang.De));
                Assert.True(RibbonCache.Store(Lang.De, () => "<customUI/>"));
                Assert.Equal("<customUI/>", RibbonCache.Load(Lang.De));
                Assert.False(RibbonCache.Store(Lang.De, () => "<customUI/>")); // unchanged: no write
                Assert.Null(RibbonCache.Load(Lang.En));
                // A cache of another build is ignored.
                var file = RibbonCache.FileOf(Lang.De);
                File.WriteAllText(file, "<!-- isk-ribbon other-build -->\n<customUI/>");
                Assert.Null(RibbonCache.Load(Lang.De));
            }
            finally
            {
                RibbonCache.Folder = old;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void ConcurrentRibbonWritersPublishOnlyCompleteFiles()
        {
            var old = RibbonCache.Folder;
            var dir = Path.Combine(Path.GetTempPath(), "isk-ribbon-" + Guid.NewGuid().ToString("N"));
            try
            {
                RibbonCache.Folder = dir;
                var documents = Enumerable.Range(0, 6).Select(n => "<customUI>" + new string((char)('a' + n), 4096) + "</customUI>").ToArray();
                var writes = new bool[documents.Length];
                System.Threading.Tasks.Parallel.For(0, documents.Length, i =>
                    writes[i] = RibbonCache.Store(Lang.En, () => documents[i], force: true));
                Assert.All(writes, value => Assert.True(value));
                Assert.Contains(RibbonCache.Load(Lang.En), documents);
                Assert.Single(Directory.GetFiles(dir));
            }
            finally
            {
                RibbonCache.Folder = old;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void WarmingWritesAValidRibbonForBothLanguages()
        {
            var old = RibbonCache.Folder;
            var dir = Path.Combine(Path.GetTempPath(), "isk-ribbon-" + Guid.NewGuid().ToString("N"));
            try
            {
                RibbonCache.Folder = dir;
                Assert.Equal(2, Connect.WarmRibbonCache());
                foreach (var lang in new[] { Lang.De, Lang.En })
                {
                    var xml = RibbonCache.Load(lang);
                    Assert.NotNull(xml);
                    var doc = System.Xml.Linq.XDocument.Parse(xml!);
                    Assert.Contains(doc.Descendants(), e => (string?)e.Attribute("id") == "IskTab");
                    Assert.True(doc.Descendants().Count(e => e.Name.LocalName == "gallery") > 10, "galleries of the library categories");
                }
                Assert.Contains("Werkzeuge", RibbonCache.Load(Lang.De));
                Assert.Contains("Tools", RibbonCache.Load(Lang.En));
            }
            finally
            {
                RibbonCache.Folder = old;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
