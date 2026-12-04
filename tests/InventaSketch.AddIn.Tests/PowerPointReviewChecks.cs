using System;
using System.IO;
using System.Linq;
using InventaSketch.Core;
using InventaSketch.Engine;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    // Called from the real PowerPoint scenario review-integrity.ps1.
    public static class PowerPointReviewChecks
    {
        private static PlanOp Rectangle() => new()
        {
            Op = "rect", X = 50, Y = 60, W = 30, H = 20, Opacity = 0.4,
            Stroke = new PlanStroke { Color = "#112233", Weight = 2 },
            Fill = new PlanFill { Kind = "solid", Color = "#ddaa44" },
        };

        public static void NativeDrawing(object nativeSlide)
        {
            var slide = (PowerPoint.Slide)nativeSlide;
            var renderer = new ComRenderer(slide);
            var plan = new PlanUnit { Id = "assembly", Name = "review-assembly", Type = "test", Payload = "test" };
            plan.ObjectIds.Add("left");
            plan.ObjectIds.Add("right");
            plan.Ops.Add(new PlanOp { Op = "group", Tag = "left", Children = new() { Rectangle(), Rectangle() } });
            plan.Ops.Add(new PlanOp { Op = "group", Tag = "right", Children = new() { Rectangle() } });
            var count = slide.Shapes.Count;
            var group = renderer.DrawUnit(plan)!;
            var members = group.GroupItems.Cast<PowerPoint.Shape>().ToList();
            var shape = Assert.Single(members, s => s.Tags["ISK_OBJECT"].Equals("right", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(members, s => s.Tags["ISK_OBJECT"].Equals("left", StringComparison.OrdinalIgnoreCase));
            Assert.InRange(shape.Line.Transparency, 0.599f, 0.601f);
            Assert.InRange(shape.Fill.Transparency, 0.599f, 0.601f);
            var id = group.Id;
            // The malformed final op throws after PowerPoint has created the nested native shapes above.
            plan.Ops.Add(new PlanOp { Op = "polyline", Points = new() { new double[] { 0, 0 }, Array.Empty<double>() } });
            Assert.Throws<IndexOutOfRangeException>(() => renderer.DrawUnit(plan));
            Assert.Equal(count + 1, slide.Shapes.Count);
            Assert.Equal(id, group.Id);
            group.Delete();
        }

        public static void DecimalFormatting(object nativeWindow)
        {
            var window = (PowerPoint.DocumentWindow)nativeWindow;
            var slide = (PowerPoint.Slide)window.View.Slide;
            var text = slide.Shapes.AddTextbox(Office.MsoTextOrientation.msoTextOrientationHorizontal, 10, 10, 100, 25);
            text.TextFrame.TextRange.Text = "12.3";
            text.TextFrame.TextRange.Characters(4, 1).Font.Bold = Office.MsoTriState.msoTrue;
            var model = slide.Shapes.AddTextbox(Office.MsoTextOrientation.msoTextOrientationHorizontal, 10, 45, 100, 25);
            model.TextFrame.TextRange.Text = "4.5";
            model.Tags.Add("ISK_ID", "inside-user-group");
            var group = slide.Shapes.Range(new[] { text.Name, model.Name }).Group();
            Assert.Equal(1, Tools.SwitchDecimals(window.Application, ',', false));
            var nativeText = group.GroupItems.Cast<PowerPoint.Shape>().Single(s => string.IsNullOrEmpty(s.Tags["ISK_ID"])).TextFrame.TextRange;
            Assert.Equal("12,3", nativeText.Text);
            Assert.Equal(Office.MsoTriState.msoTrue, nativeText.Characters(4, 1).Font.Bold);
            Assert.Equal("4.5", group.GroupItems.Cast<PowerPoint.Shape>().Single(s => !string.IsNullOrEmpty(s.Tags["ISK_ID"])).TextFrame.TextRange.Text);
            group.Delete();
        }

        public static void ExportSelectedSlide(object nativePresentation, int slideId, string directory)
        {
            var presentation = (PowerPoint.Presentation)nativePresentation;
            Assert.Equal(1, Tools.Produce(presentation, new[] { slideId }, directory, "selected.pptx", "selected.pdf", false));
            Assert.True(new FileInfo(Path.Combine(directory, "selected.pdf")).Length > 100);
        }

        public static void ReturnToFinding(object checkedWindow, int slideId, int shapeId) =>
            Assert.True(PatentCheckForm.Navigate((PowerPoint.DocumentWindow)checkedWindow, slideId, shapeId));

        public static string LegacyWebPayload()
        {
            var doc = SketchDocument.Create();
            var resistor = new SketchObject { Id = "webonly", Type = "elec.resistor" }.WithParam("current", "5 A");
            return DocumentJson.ToCompact(Edits.Add(doc, doc.Pages[0].Id, resistor));
        }

        public static void CheckExportedWebPayload(string payload)
        {
            var doc = DocumentJson.FromCompact(payload);
            var resistor = doc.Get("webonly")!;
            Assert.Equal("5 A", resistor.Params["current"].ToString());
            var edited = resistor.WithParam("current", "7 A");
            Assert.Equal("7 A", edited.Params["current"].ToString());
        }
    }
}
