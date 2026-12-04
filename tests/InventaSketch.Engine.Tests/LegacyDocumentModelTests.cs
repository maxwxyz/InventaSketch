using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using InventaSketch.Core;
using InventaSketch.Web.Engine;
using Xunit;

namespace InventaSketch.Engine.Tests
{
    public class LegacyDocumentModelTests
    {
        private const string Id = "oc8889d4fdccb";
        private const string Alias = "m458ca553d00445008e64df0656290769";
        private const string Type = "elec.resistor";
        private static readonly XNamespace Properties = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
        private static readonly XNamespace Values = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

        // Actual docProps/custom.xml from a COM copy edited and saved in LibreOffice. The rest of the deck is immaterial.
        private static XDocument Fixture()
        {
            var assembly = typeof(LegacyDocumentModelTests).Assembly;
            using var source = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("libreoffice-old-custom.xml")));
            return XDocument.Load(source!);
        }

        private static XElement Property(XDocument xml, string name) =>
            xml.Root!.Elements().Single(e => (string?)e.Attribute("name") == name);

        private static byte[] Package(string xml, bool duplicate = false)
        {
            using var file = new MemoryStream();
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
            {
                for (int i = 0; i < (duplicate ? 2 : 1); i++)
                {
                    using var writer = new StreamWriter(zip.CreateEntry("docProps/custom.xml").Open(), new UTF8Encoding(false));
                    writer.Write(xml);
                }
            }
            return file.ToArray();
        }

        private static string Recover(XDocument xml, string key, params string[] live) =>
            LegacyDocumentModel.Recover(Package(xml.ToString()), key, Id, Type, JsonSerializer.Serialize(live));

        [Theory]
        [InlineData(Id, "2 A", 553)]
        [InlineData(Alias, "4 A", 541)]
        public void RecoversTheCorrectOccurrenceFromTheActualLegacyProperties(string key, string current, int length)
        {
            var xml = Fixture();
            string raw = Property(xml, "ISK_MODEL_" + key).Value;
            Assert.Equal(length, raw.Length);
            string result = Recover(xml, key, raw[..255]);
            Assert.Equal(raw, result);
            Assert.Equal(current, DocumentJson.FromCompact(result).Get(Id)!.Params["current"].Text);
        }

        [Fact]
        public void EachLiveChunkMustCorrespondToTheSameXmlPropertyAndOccurrence()
        {
            var xml = Fixture();
            var first = Property(xml, "ISK_MODEL_" + Id).Elements().Single();
            string payload = first.Value;
            first.Value = payload[..300];
            xml.Root!.Add(new XElement(Properties + "property", new XAttribute("name", "ISK_MODEL_" + Id + "_1"),
                new XElement(Values + "lpwstr", payload[300..])));
            Assert.Equal(payload, Recover(xml, Id, payload[..255], payload[300..]));
            Assert.Empty(Recover(xml, Id, payload[..255]));
            Assert.Empty(Recover(xml, Id, payload[..255], "other"));
            Assert.Empty(Recover(xml, Alias, payload[..255]));
            xml.Root.Add(new XElement(Properties + "property", new XAttribute("name", "ISK_BOUNDS_" + Id + "_1"),
                new XElement(Values + "lpwstr", "{}")));
            Assert.Empty(Recover(xml, Id, payload[..255], payload[300..]));
        }

        [Fact]
        public void RejectsDamagedTruncatedAndMismatchedModels()
        {
            string model = Property(Fixture(), "ISK_MODEL_" + Id).Value;
            Assert.True(LegacyDocumentModel.IsModel(model, Id, Type));
            Assert.False(LegacyDocumentModel.IsModel(model[..255], Id, Type));
            Assert.False(LegacyDocumentModel.IsModel(model, Alias, Type));
            Assert.False(LegacyDocumentModel.IsModel(model, Id, "basic.rect"));
            var bytes = Convert.FromBase64String(model[5..]);
            bytes[^8] ^= 1; // GZip CRC
            Assert.False(LegacyDocumentModel.IsModel("isk1:" + Convert.ToBase64String(bytes), Id, Type));
            Assert.False(LegacyDocumentModel.IsModel("isk1:" + Convert.ToBase64String(bytes[..^8]), Id, Type));
            Assert.False(LegacyDocumentModel.IsModel("isk1:" + Convert.ToBase64String(Encoding.UTF8.GetBytes("{}")), Id, Type));
        }

        [Fact]
        public void AValidGzipEnvelopeStillNeedsAMatchingDocumentWithinTheRecoveryLimit()
        {
            var xml = Fixture();
            var prop = Property(xml, "ISK_MODEL_" + Id).Elements().Single();
            var model = DocumentJson.FromCompact(prop.Value);
            prop.Value = DocumentJson.ToCompact(model with { Format = "foreign" });
            Assert.False(LegacyDocumentModel.IsModel(prop.Value, Id, Type));
            // A highly compressible title keeps the ZIP small while crossing the recovery-only JSON cap.
            prop.Value = DocumentJson.ToCompact(model with { Title = new string('a', 8 * 1024 * 1024) });
            Assert.Empty(Recover(xml, Id, prop.Value[..255]));
            Assert.True(LegacyDocumentModel.IsModel(prop.Value, Id, Type));
        }

        [Fact]
        public void AcceptsGroupedAndAttachedObjectsUsingTheDrawPlansUnitIdentity()
        {
            var doc = SketchDocument.Create();
            var objects = new[] {
                new SketchObject { Id = "target", Type = "basic.rect" },
                new SketchObject { Id = "r1", GroupId = "g12", Type = "elec.resistor", Attach = new[] { new Attachment("target", 0, 0) } },
                new SketchObject { Id = "r2", GroupId = "g12", Type = "elec.capacitor" },
            };
            doc = doc with { Objects = objects.ToDictionary(o => o.Id), Pages = new[] { doc.Pages[0] with { Order = new[] { "target", "r1", "r2" } } } };
            string payload = DocumentJson.ToCompact(doc);
            Assert.True(LegacyDocumentModel.IsModel(payload, "r1", "elec.resistor"));
            Assert.True(LegacyDocumentModel.IsModel(payload, "g12", "elec.resistor"));
            Assert.False(LegacyDocumentModel.IsModel(payload, "g12", "elec.capacitor"));
        }

        [Fact]
        public void RejectsAmbiguousXmlZipAndUnsafeResourceSizes()
        {
            var xml = Fixture();
            string raw = Property(xml, "ISK_MODEL_" + Id).Value;
            string live = JsonSerializer.Serialize(new[] { raw[..255] });
            string Try(byte[] file) => LegacyDocumentModel.Recover(file, Id, Id, Type, live);
            Assert.Empty(Try(Package(xml.ToString(), duplicate: true)));
            Assert.Empty(Try(Package("<!DOCTYPE foo [<!ENTITY bar 'unsafe'>]>" + xml)));
            Assert.Empty(Try(Package(new string(' ', 4 * 1024 * 1024 + 1))));
            Assert.Empty(Try(Package(xml.ToString())[..^10]));
            xml.Root!.Add(new XElement(Property(xml, "ISK_MODEL_" + Id)));
            Assert.Empty(Try(Package(xml.ToString())));
        }
    }
}
