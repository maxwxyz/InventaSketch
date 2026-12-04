using System.Linq;
using System;
using System.Collections.Generic;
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
        public void AWebConnectorOwnsItsResolvedGeometryButNotTheDockingTarget()
        {
            var target = new SketchObject { Id = "r", Type = "elec.resistor", Transform = new Transform(12, 20) };
            var line = new SketchObject { Id = "line", Type = "elec.wire", Points = new[] { Vec2.Zero, new Vec2(9, 9) },
                Attach = new Attachment?[] { new Attachment("r", 0.5, 0.5), null } };
            var full = Unit(target);
            full = Edits.Add(full, full.Pages[0].Id, line);
            var compact = EngineApi.CompactOf(full, full.Pages[0], new[] { line.Id });
            var own = SketchUnits.OwnedModel(compact, line.Id, line.Type)!;
            Assert.Equal(new[] { line.Id }, own.Pages[0].Order);
            Assert.Null(own.Get(target.Id));
            Assert.Equal(full.ResolvePoints(line)[0], own.Get(line.Id)!.Points![0]);
            Assert.Equal(target.Id, own.Get(line.Id)!.Attach![0]!.ObjectId);
        }

        [Fact]
        public void RotationUsesTheDrawnAngleAndLeavesUnrecordedLegacyAnglesAlone()
        {
            var doc = Unit(new SketchObject { Id = "r", Type = "elec.resistor", Transform = new Transform(2, 3, 17) });
            var box = new System.Drawing.RectangleF(2, 3, 40, 20);
            var reference = new float[] { 2, 3, 40, 20 };
            Assert.Same(doc, SketchUnits.Reconcile(doc, reference, box, 17, 17));
            Assert.Same(doc, SketchUnits.Reconcile(doc, reference, box, null, 60));
            var turned = SketchUnits.Reconcile(doc, reference, box, 350, 20);
            Assert.Equal(47, turned.Get("r")!.Transform.Rotation, 6);
        }

        [Fact]
        public void AFailedReplacementLeavesItsOriginalAndCleansOnlyTheNewShape()
        {
            var events = new List<string>();
            Assert.Throws<InvalidOperationException>(() => SketchUnits.StageReplacement(() => "new", _ => throw new InvalidOperationException(),
                () => events.Add("deleted original"), s => events.Add("discarded " + s)));
            Assert.Equal(new[] { "discarded new" }, events);
            Assert.Null(SketchUnits.StageReplacement<string>(() => null, _ => events.Add("placed"), () => events.Add("deleted original"), _ => events.Add("discarded")));
            Assert.Single(events);
            Assert.Equal("new", SketchUnits.StageReplacement(() => "new", _ => events.Add("placed"), () => events.Add("deleted original"), _ => events.Add("discarded")));
            Assert.Equal(new[] { "discarded new", "placed", "deleted original" }, events);
        }

        [Fact]
        public void ReidentifyingAPhysicalCopyPreservesItsNumeralsAndInternalAndExternalLinks()
        {
            var source = new SketchObject { Id = "source", Type = "elec.resistor", GroupId = "g", Ref = "12" };
            var chart = new SketchObject { Id = "chart", Type = Characteristics.ChartTypeId, GroupId = "g" }
                .WithParam(Characteristics.LinkParam, Characteristics.Link(source.Id, "curve"));
            var wire = new SketchObject { Id = "wire", Type = "elec.wire", GroupId = "g", Points = new[] { Vec2.Zero, new Vec2(1, 2) },
                Attach = new Attachment?[] { new Attachment(source.Id, 0.5, 0.5), new Attachment("external", 0, 0) } };
            var doc = Unit(source);
            doc = Edits.Add(doc, doc.Pages[0].Id, chart, wire);
            var copied = SketchUnits.WithNewIds(doc, Vec2.Zero, preserveMetadata: true);
            var objects = copied.ObjectsOn(copied.Pages[0]).ToList();
            Assert.NotEqual("source", objects[0].Id);
            Assert.Equal("12", objects[0].Ref);
            Assert.Equal(Characteristics.Link(objects[0].Id, "curve"), objects[1].Str(Characteristics.LinkParam, ""));
            Assert.Equal(objects[0].Id, objects[2].Attach![0]!.ObjectId);
            Assert.Equal("external", objects[2].Attach![1]!.ObjectId);
            Assert.Single(objects.Select(o => o.GroupId).Distinct());
            Assert.Null(SketchUnits.WithNewIds(doc, new Vec2(5, 5)).Objects.Values.Single(o => o.Type == source.Type).Ref);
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
