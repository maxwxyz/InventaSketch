using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using InventaSketch.AddIn.OnSlide;
using Xunit;

namespace InventaSketch.AddIn.Tests
{
    public class SavedUnitGroupsTests
    {
        [Fact]
        public void LegacyNestedModelNeedsTheSameSlideAndAllPhysicalLeafNamesAndIds()
        {
            const string p = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            using var data = new MemoryStream();
            using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
            {
                void Put(string name, string xml)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                    writer.Write(xml);
                }
                Put("ppt/presentation.xml", $"<p:presentation xmlns:p='{p}' xmlns:r='{r}'><p:sldIdLst><p:sldId id='259' r:id='rA'/></p:sldIdLst></p:presentation>");
                Put("ppt/_rels/presentation.xml.rels", $"<Relationships xmlns='{rel}'><Relationship Id='rA' Target='slides/slide7.xml'/></Relationships>");
                Put("ppt/slides/slide7.xml", $"<p:sld xmlns:p='{p}' xmlns:r='{r}'><p:cSld><p:spTree><p:grpSp><p:nvGrpSpPr><p:cNvPr name='ordinary group' id='11'/></p:nvGrpSpPr>" +
                    "<p:grpSp><p:nvGrpSpPr><p:cNvPr name='ISK:elec.resistor:abc' id='9'/><p:nvPr><p:custDataLst><p:tags r:id='rT'/></p:custDataLst></p:nvPr></p:nvGrpSpPr>" +
                    "<p:cxnSp><p:nvCxnSpPr><p:cNvPr name='lead' id='6'/></p:nvCxnSpPr></p:cxnSp><p:sp><p:nvSpPr><p:cNvPr name='body' id='8'/></p:nvSpPr></p:sp></p:grpSp>" +
                    "<p:sp><p:nvSpPr><p:cNvPr name='unrelated' id='10'/></p:nvSpPr></p:sp></p:grpSp></p:spTree></p:cSld></p:sld>");
                Put("ppt/slides/_rels/slide7.xml.rels", $"<Relationships xmlns='{rel}'><Relationship Id='rT' Target='../tags/tag5.xml'/></Relationships>");
                Put("ppt/tags/tag5.xml", $"<p:tagLst xmlns:p='{p}'><p:tag name='ISK_ID' val='abc'/><p:tag name='ISK_TYPE' val='elec.resistor'/><p:tag name='ISK_MODEL' val='chunk '/><p:tag name='ISK_MODEL_N' val='2'/><p:tag name='ISK_MODEL_2' val='two'/></p:tagLst>");
            }
            data.Position = 0;
            using var groups = new SavedUnitGroups(data);
            var visible = new HashSet<(int, string)> { (6, "lead"), (8, "body"), (10, "unrelated") };
            var unit = Assert.Single(groups.Find(259, visible));
            Assert.Equal("ISK:elec.resistor:abc", unit.Name);
            Assert.Equal("chunk two", unit.Payload);
            Assert.True(unit.FromSavedFile);
            Assert.Empty(groups.Find(258, visible));
            Assert.Empty(groups.Find(259, new HashSet<(int, string)> { (6, "lead"), (8, "different") }));
            Assert.Empty(groups.Find(259, new HashSet<(int, string)> { (6, "lead") }));
        }
    }
}
