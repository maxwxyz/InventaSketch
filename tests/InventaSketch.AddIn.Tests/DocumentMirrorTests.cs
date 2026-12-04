using System.Collections.Generic;
using System.Linq;
using InventaSketch.AddIn.OnSlide;
using InventaSketch.Core;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    /// <summary>Document mirror for LibreOffice exchange: same names, chunking and bounds format as the LibreOffice extension.</summary>
    public class DocumentMirrorTests
    {
        // The out-of-process PowerPoint proxy supports these automation members but not the Office PIA interface.
        private sealed class DispatchProperties
        {
            private readonly List<DispatchProperty> _properties = new();
            public int Count => _properties.Count;
            public DispatchProperty this[int i] => _properties[i - 1];
            public DispatchProperty Add(string name, bool link, int type, object value, object? source = null)
            {
                var result = new DispatchProperty(this, name, type, value);
                _properties.Add(result);
                return result;
            }
            public void Remove(DispatchProperty property) => _properties.Remove(property);
        }

        private sealed class DispatchProperty
        {
            private readonly DispatchProperties _owner;
            public DispatchProperty(DispatchProperties owner, string name, int type, object value)
            {
                _owner = owner;
                Name = name;
                Type = type;
                Value = value;
            }
            public string Name { get; }
            public int Type { get; }
            public object Value { get; set; }
            public void Delete() => _owner.Remove(this);
        }

        [Fact]
        public void DocumentPropertiesUseOnlyAutomationMembersAndPreserveOtherProperties()
        {
            var properties = new DispatchProperties();
            properties.Add("Other", false, 1, 15);
            properties.Add("ISK_MODEL_x", false, 1, 4);
            var map = DocumentMirror.ByName(properties);
            DocumentMirror.Set(properties, map, "ISK_MODEL_x", "drawing");
            DocumentMirror.Set(properties, map, "ISK_MODEL_x_1", "chunk");
            DocumentMirror.Set(properties, map, "ISK_MODEL_x_1", "replacement");
            Assert.Equal("drawingreplacement", DocumentMirror.Join(n => DocumentMirror.Value(map, n), "isk_model_x"));
            DocumentMirror.Remove(map, "isk_model_x_1");
            Assert.Equal(2, properties.Count);
            Assert.Equal("15", DocumentMirror.Value(DocumentMirror.ByName(properties), "Other"));
        }

        [Fact]
        public void ParsesUnitNamesLikeLibreOffice()
        {
            Assert.Equal(("mech.gear.spur", "o3a50fce3934f"), DocumentMirror.ParseName("ISK:mech.gear.spur:o3a50fce3934f"));
            const string alias = "m00112233445566778899aabbccddeeff";
            Assert.Equal(("elec.resistor", "r1"), DocumentMirror.ParseName("ISK:elec.resistor:r1@" + alias));
            Assert.Equal(alias, DocumentMirror.Alias("ISK:elec.resistor:r1@" + alias));
            Assert.Null(DocumentMirror.Alias("ISK:elec.resistor:r1"));
            Assert.Null(DocumentMirror.ParseName("ISK:elec.resistor:r1@broken"));
            foreach (var name in new[] { null, "", "Rectangle 1", "ISK:", "ISK:typeonly", "ISK:t:bad id", "isk:t:id" })
                Assert.Null(DocumentMirror.ParseName(name));
        }

        [Fact]
        public void ChunksJoinBack()
        {
            var value = new string('a', 25) + new string('b', 25) + "c";
            var chunks = DocumentMirror.Chunks("ISK_MODEL_x", value, 25);
            Assert.Equal(new[] { "ISK_MODEL_x", "ISK_MODEL_x_1", "ISK_MODEL_x_2" }, chunks.Select(c => c.Name));
            var store = chunks.ToDictionary(c => c.Name, c => c.Value);
            Assert.Equal(value, DocumentMirror.Join(n => store.TryGetValue(n, out var v) ? v : null, "ISK_MODEL_x"));
            Assert.Null(DocumentMirror.Join(n => store.TryGetValue(n, out var v) ? v : null, "ISK_MODEL_y"));
            Assert.Single(DocumentMirror.Chunks("k", ""));
            Assert.Single(DocumentMirror.Chunks("k", new string('z', 25), 25));
        }

        [Fact]
        public void NewModelPropertiesFitOfficeJsAndLegacyLongStringsStillJoin()
        {
            var value = "isk1:" + new string('x', 550);
            Assert.Equal(new[] { 255, 255, 45 }, DocumentMirror.Chunks("ISK_MODEL_x", value).Select(c => c.Value.Length));
            Assert.Equal(value, DocumentMirror.Join(n => n == "ISK_MODEL_x" ? value : null, "ISK_MODEL_x"));
        }

        [Fact]
        public void BoundsUseTheLibreOfficeFormat()
        {
            var json = DocumentMirror.BoundsJson(10.5f, 20f, 100.25f, 50f, 90);
            Assert.Equal("{\"x\":10.5,\"y\":20,\"w\":100.25,\"h\":50,\"r\":27000}", json);
            Assert.Equal(new[] { 10.5f, 20f, 100.25f, 50f }, DocumentMirror.ParseBounds(json));
            Assert.Null(DocumentMirror.ParseBounds("{\"x\":1}"));
            Assert.Null(DocumentMirror.ParseBounds(null));
        }

        [Fact]
        public void OrphansAreMirrorsOfVanishedUnits()
        {
            var names = new[] { "ISK_MODEL_a", "ISK_MODEL_a_1", "ISK_BOUNDS_a", "ISK_MODEL_b", "ISK_MODEL_b_1", "ISK_BOUNDS_b", "Other" };
            Assert.Equal(new[] { "ISK_MODEL_b", "ISK_MODEL_b_1", "ISK_BOUNDS_b" }, DocumentMirror.Orphans(names, new HashSet<string> { "a" }));
        }

        [Fact]
        public void TagsChunkedByTheWebAddInAreJoined()
        {
            var tags = new Dictionary<string, string> { ["ISK_MODEL"] = "isk1:abc", ["ISK_MODEL_2"] = "def", ["ISK_MODEL_3"] = "gh", ["ISK_MODEL_N"] = "3" };
            string? Read(string k) => tags.TryGetValue(k, out var v) ? v : "";
            Assert.Equal("isk1:abcdefgh", SketchUnits.JoinChunks(Read, "ISK_MODEL"));
            tags.Remove("ISK_MODEL_N");
            Assert.Equal("isk1:abc", SketchUnits.JoinChunks(Read, "ISK_MODEL"));
        }

        [Fact]
        public void IncompleteOrInvalidShapeTagNeverOverwritesAnIntactMirror()
        {
            var doc = SketchDocument.Create();
            string Payload(string id) => DocumentJson.ToCompact(Edits.Add(doc, doc.Pages[0].Id,
                new SketchObject { Id = id, Type = "elec.resistor" }));
            var own = Payload("own");
            var foreign = Payload("other");
            Assert.Equal((own, true), DocumentMirror.ChooseModel("own", "elec.resistor", own, () => foreign, () => null));
            Assert.Equal((own, false), DocumentMirror.ChooseModel("own", "elec.resistor", foreign, () => own, () => null));
            Assert.Equal((own, false), DocumentMirror.ChooseModel("own", "elec.resistor", "isk1:bad", () => foreign, () => own));
            Assert.Null(DocumentMirror.ChooseModel("own", "elec.resistor", "broken", () => null, () => foreign).Payload);
            Assert.False(DocumentMirror.TagsMatch("own", "elec.resistor", "other", "elec.resistor"));
            Assert.False(DocumentMirror.TagsMatch("own", "elec.resistor", "own", "basic.rect"));
            foreach (var count in new[] { "2", "invalid", "0", "2147483647" })
                Assert.Null(SketchUnits.JoinChunks(k => k == "M" ? "prefix" : k == "M_N" ? count : "", "M", 2));
        }

        [Fact]
        public void NativeWebAndLibreOfficeBoundsKeepTheirRotation()
        {
            const string web = "{\"left\":1,\"top\":2,\"width\":3,\"height\":4,\"rotation\":15}";
            Assert.Equal(new float[] { 1, 2, 3, 4 }, DocumentMirror.ParseTagBounds(web));
            Assert.Equal(15f, DocumentMirror.TagRotation(null, web));
            Assert.Equal(320f, DocumentMirror.MirrorRotation(DocumentMirror.BoundsJson(1, 2, 3, 4, 320)));
            Assert.Null(DocumentMirror.ParseTagBounds("NaN;0;1;2"));
            Assert.Null(DocumentMirror.ParseBounds("{\"x\":2,\"y\":1,\"w\":3,\"h\":-1}"));
            Assert.Contains("ISK_BOUNDS_child_1", DocumentMirror.Orphans(new[] { "ISK_BOUNDS_child_1" }, new HashSet<string> { "child" }));
        }

        [Fact]
        public void RemovingASuffixedUnitDoesNotAppendItsModelToTheSurvivingParent()
        {
            string[] names = { "ISK_MODEL_u", "ISK_MODEL_u_1", "ISK_BOUNDS_u_1", "ISK_MODEL_u_3", "ISK_MODEL_u_3_1", "OTHER" };
            Assert.Equal(new[] { "ISK_MODEL_u_1", "ISK_MODEL_u_3" }, DocumentMirror.ObsoleteChunks(names, "u", 1, new HashSet<string> { "u" }));
            Assert.Equal(new[] { "ISK_MODEL_u_3" }, DocumentMirror.ObsoleteChunks(names, "u", 1, new HashSet<string> { "u", "u_1" }));
        }

        [Fact]
        public void NativeFormattingReachesTheMirrorWithoutChangingTheEmbeddedDockingTarget()
        {
            var doc = SketchDocument.Create();
            var target = new SketchObject { Id = "r", Type = "elec.resistor", Style = new Style { Stroke = "#000000" } };
            var line = new SketchObject { Id = "w", Type = "elec.wire", Points = new[] { Vec2.Zero, new Vec2(4, 5) },
                Attach = new Attachment?[] { null, new Attachment(target.Id, 0, 0) } };
            doc = Edits.Add(doc, doc.Pages[0].Id, target, line);
            var payload = DocumentJson.ToCompact(doc);
            var saved = DocumentMirror.ChooseModel("w", "elec.wire", payload, () => null, () => null,
                own => Edits.Update(own, own.Objects.Keys, o => o with { Style = new Style { Stroke = "#C00000" } }));
            var result = DocumentJson.FromCompact(saved.Payload!);
            Assert.Equal("#C00000", result.Get("w")!.Style!.Stroke);
            Assert.Equal("#000000", result.Get("r")!.Style!.Stroke);
            Assert.Equal(line.Points, result.Get("w")!.Points);
            Assert.Equal(payload, DocumentMirror.ChooseModel("w", "elec.wire", payload, () => null, () => null, own => own).Payload);
        }

        [Fact]
        public void InaccessibleCopiesKeepSeparateValidatedModelsOrExplainThePhysicalCollision()
        {
            var doc = SketchDocument.Create();
            string Payload(string current) => DocumentJson.ToCompact(Edits.Add(doc, doc.Pages[0].Id,
                new SketchObject { Id = "r", Type = "elec.resistor" }.WithParam("current", current)));
            var a = new SavedUnitGroups.Unit("ISK:elec.resistor:r", Payload("2 A"), null);
            var b = a with { Payload = Payload("3 A") };
            var error = Assert.Throws<System.InvalidOperationException>(() => DocumentMirror.RequireDistinctHiddenCopies(new[] { a, b }));
            Assert.Contains("Ungroup", error.Message);
            Assert.Contains("PowerPoint-Gruppen", error.Message);
            DocumentMirror.RequireDistinctHiddenCopies(new[] { a, a, b with { Name = a.Name + "@m00112233445566778899aabbccddeeff" } });
        }
    }
}
