using System.Collections.Generic;
using System.Linq;
using InventaSketch.AddIn.OnSlide;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    /// <summary>Document mirror for LibreOffice exchange: same names, chunking and bounds format as the LibreOffice extension.</summary>
    public class DocumentMirrorTests
    {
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
    }
}
