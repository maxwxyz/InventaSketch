using System;
using System.IO;
using System.Linq;
using InventaSketch.Core;
using Xunit;

namespace InventaSketch.Engine.Tests
{
    public class PumpSpeedChartTests
    {
        [Theory]
        [InlineData("process.pump.centrifugal", "3000 rpm", "process-faster", true)]
        [InlineData("process.pump.centrifugal", "600 rpm", "process-static-head", false)]
        [InlineData("bs.heat.pump", "1800 rpm", "circulator", true)]
        public void WriteLinkedPumpSpeedGallery(string item, string speed, string file, bool hasOperatingPoint)
        {
            var registry = ModuleCatalog.CreateDefault();
            var api = new EngineApi(registry);
            var session = EngineApiTests.Call(api, "createSession", new { lang = "de" }).GetProperty("session").GetString()!;
            var id = EngineApiTests.Insert(api, session, item, 60, 60);
            var ids = new[] { id };
            EngineApiTests.Call(api, "setParam", new { session, ids, key = "curveReferenceSpeed", value = "1500 rpm" });
            EngineApiTests.Call(api, "setParam", new { session, ids, key = "curveComparisonSpeed", value = speed });
            EngineApiTests.Call(api, "applyAction", new { session, ids, action = "t:values.chart=pump" });
            var doc = api.Sessions.Get(session).Doc;
            var chart = doc.Objects.Values.Single(o => o.Type == Characteristics.ChartTypeId);
            var set = Characteristics.Resolve(registry, doc, Characteristics.LinkOf(chart)!)!;
            Assert.Equal(hasOperatingPoint, set.Point("opAtSpeed") is not null);
            var svg = SvgRenderer.RenderPrimitives(registry.Render(chart, new RenderContext(doc, Lang.De).For(registry)));
            Assert.Contains("Pumpe bei", svg);
            var directory = Path.Combine(AppContext.BaseDirectory, "gallery", "pump-speed");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, file + ".svg"), svg);
        }

        [Fact]
        public void CirculatorSpeedComparisonUsesLitresPerHourSurvivesReopenAndSupportsUndo()
        {
            var registry = ModuleCatalog.CreateDefault();
            var api = new EngineApi(registry);
            var session = EngineApiTests.Call(api, "createSession", new { lang = "de" }).GetProperty("session").GetString()!;
            var pump = EngineApiTests.Insert(api, session, "bs.heat.pump", 50, 50);
            var ids = new[] { pump };
            EngineApiTests.Call(api, "applyAction", new { session, ids, action = "t:values.chart=pump" });
            var editor = api.Sessions.Get(session);
            var chart = editor.Doc.Objects.Values.Single(o => o.Type == Characteristics.ChartTypeId);
            var link = Characteristics.LinkOf(chart)!;
            EngineApiTests.Call(api, "setParam", new { session, ids, key = "curveReferenceSpeed", value = "1000 rpm" });
            var state = EngineApiTests.Call(api, "setParam", new { session, ids, key = "curveComparisonSpeed", value = "2000 rpm" });
            Assert.Contains(chart.Id, state.GetProperty("dependents").EnumerateArray().Select(id => id.GetString()));

            var reopened = EngineApiTests.Call(api, "openDocument", new { json = DocumentJson.Serialize(editor.Doc) }).GetProperty("session").GetString()!;
            var set = Characteristics.Resolve(registry, api.Sessions.Get(reopened).Doc, link)!;
            Assert.Equal("l/h", set.X.Unit);
            var curve = set.Curve("pumpAtSpeed")!;
            Assert.Equal(6000, curve.Points.Last().X, 7);
            Assert.Equal(24, curve.Points.First().Y, 7);
            Assert.NotNull(set.Point("opAtSpeed"));
            EngineApiTests.Call(api, "undo", new { session });
            Assert.Null(Characteristics.Resolve(registry, editor.Doc, link)!.Curve("pumpAtSpeed"));
        }
    }
}
