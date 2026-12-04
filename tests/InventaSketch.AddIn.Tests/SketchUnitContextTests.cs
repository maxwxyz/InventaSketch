using System.Linq;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using InventaSketch.Engine;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    /// <summary>
    /// Units on a slide each hold their own model; neighbour-dependent objects (walls) are rendered with the other units
    /// as context. These checks need no PowerPoint (the shape reference is not touched).
    /// </summary>
    public class SketchUnitContextTests
    {
        private static SketchDocument Unit(SketchObject o)
        {
            var doc = SketchDocument.Create();
            return Edits.Add(doc, doc.Pages[0].Id, o);
        }

        [Fact]
        public void OperatingPointPreviewRendersTheWholeTemporaryChartWhileTheSlideKeepsItsPumpFlow()
        {
            var registry = ModuleCatalog.CreateDefault();
            var pump = registry.Create(registry.Item("process.pump.centrifugal")!, Vec2.Zero)
                .WithParam("curveH0", "40 m").WithParam("curveQmax", "100 m³/h")
                .WithParam("curveHstat", "10 m").WithParam("flowRate", "70 m³/h");
            var slide = Characteristics.InsertChart(Unit(pump), pump, "pump", registry.Type(Characteristics.ChartTypeId)!);
            var chart = slide.Objects.Values.Single(o => o.Type == Characteristics.ChartTypeId);
            var source = new SketchUnit(null!, pump.Id, Unit(pump), default);
            var chartUnit = new SketchUnit(null!, chart.Id, Unit(chart), default);
            Assert.True(SketchUnits.HasDependentDisplays(registry, new[] { source, chartUnit }));
            Assert.False(SketchUnits.HasDependentDisplays(registry, new[] { source }));

            var context = SketchUnits.WithContext(chartUnit.Doc, new[] { source });
            var ctx = new RenderContext(context, Lang.En).For(registry);
            var grip = registry.DragHandles(chart, ctx).Single(h => h.Key == "op.op");
            // Sample 21 on the pump curve corresponds to 50 m³/h.
            var target = registry.PageAnchors(chart, ctx).Single(a => a.Id == "s1.21").P;
            var preview = OnSlideController.PreviewGrip(registry, context, chart, grip, target, Lang.En);
            Assert.Same(pump, context.Get(pump.Id));
            Assert.NotEqual(grip.Position, preview.Handle!.Position);
            Assert.NotEqual(grip.Label.En, preview.Handle.Label.En);
            var committed = DocumentHandles.Move(registry, context, chart.Id, grip.Key, target, Lang.En);
            var committedDrawing = Prim.Flatten(registry.Render(chart, new RenderContext(committed, Lang.En))).ToList();
            Assert.Equal(SvgRenderer.RenderPrimitives(committedDrawing), SvgRenderer.RenderPrimitives(preview.Drawing));
            Assert.NotEqual(SvgRenderer.RenderPrimitives(Prim.Flatten(registry.Render(chart, ctx)).ToList()),
                SvgRenderer.RenderPrimitives(preview.Drawing));
            Assert.Equal(50, Characteristics.Resolve(registry, preview.Doc, Characteristics.LinkOf(chart))!.Point("op")!.X, 8);
            Assert.Equal(70, Characteristics.Resolve(registry, context, Characteristics.LinkOf(chart))!.Point("op")!.X, 8);
        }

        [Fact]
        public void WallsInSeparateUnitsJoinWhenRenderedWithContext()
        {
            var registry = ModuleCatalog.CreateDefault();
            var item = registry.Item("arch.wall")!;
            var a = registry.Create(item, Vec2.Zero) with { Points = new[] { new Vec2(0, 0), new Vec2(60, 0) } };
            var b = registry.Create(item, Vec2.Zero) with { Points = new[] { new Vec2(60, 0), new Vec2(60, 40) } };
            var unitA = Unit(a);
            var unitB = new SketchUnit(null!, b.Id, Unit(b), default);

            Assert.True(SketchUnits.NeedsContext(registry, unitA));
            Assert.False(SketchUnits.NeedsContext(registry, Unit(registry.Create(registry.Item("arch.furniture.bed")!, Vec2.Zero))));

            int Caps(SketchDocument doc) => registry.Render(doc.Get(a.Id)!, new RenderContext(doc)).Count(p => p.Tag == "wall-cap");
            Assert.Equal(2, Caps(unitA));                                     // alone: both ends capped
            var context = SketchUnits.WithContext(unitA, new[] { unitB });
            Assert.Equal(1, Caps(context));                                   // L joint with the other unit's wall
            Assert.Equal(2, context.ObjectsOn(context.Pages[0]).Count());
            Assert.Same(unitA, SketchUnits.WithContext(unitA, new SketchUnit[0]));

            // The joined wall depends on the edited one, so the host redraws its unit as well.
            Assert.Contains(b.Id, ChangeSet.DependentsOf(registry, context, context, new[] { a.Id }, Lang.En));
        }
    }
}
