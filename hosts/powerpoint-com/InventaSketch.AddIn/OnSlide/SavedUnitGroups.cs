using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace InventaSketch.AddIn.OnSlide
{
    // GroupItems in desktop PowerPoint exposes primitives, even when the file contains a named intermediate group.
    // Relate the saved group to the live slide by physical slide ID and the ID AND name of every enclosed primitive.
    // Never infer membership from a filename, slide index, model ID or an equal-looking shape on another slide.
    internal sealed class SavedUnitGroups : IDisposable
    {
        internal sealed record Unit(string Name, string? Payload, string? Bounds, bool FromSavedFile = false);
        private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private readonly ZipArchive _zip;
        private readonly Dictionary<int, string> _slides = new();
        private readonly Dictionary<int, List<(HashSet<(int, string)> Leaves, Unit Unit)>> _units = new();

        internal SavedUnitGroups(Stream stream)
        {
            _zip = new ZipArchive(stream, ZipArchiveMode.Read);
            try
            {
                const string presentation = "ppt/presentation.xml";
                var rels = Relationships(presentation);
                foreach (var slide in Xml(presentation)?.Root?.Element(P + "sldIdLst")?.Elements(P + "sldId") ?? Enumerable.Empty<XElement>())
                    if (int.TryParse((string?)slide.Attribute("id"), out var id) && rels.TryGetValue((string?)slide.Attribute(R + "id") ?? "", out var path))
                        _slides[id] = path;
            }
            catch { _zip.Dispose(); throw; }
        }

        private XDocument? Xml(string path)
        {
            var entry = _zip.GetEntry(path);
            if (entry is null) return null;
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 });
            return XDocument.Load(reader);
        }

        private Dictionary<string, string> Relationships(string part)
        {
            var slash = part.LastIndexOf('/') + 1;
            var document = Xml(part.Substring(0, slash) + "_rels/" + part.Substring(slash) + ".rels");
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var source = new Uri("http://package/" + part);
            foreach (var rel in document?.Root?.Elements() ?? Enumerable.Empty<XElement>())
                if ((string?)rel.Attribute("TargetMode") != "External" && (string?)rel.Attribute("Id") is string id &&
                    (string?)rel.Attribute("Target") is string target && Uri.TryCreate(source, target, out var uri) && uri.Host == "package")
                    result[id] = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
            return result;
        }

        private static XElement? Properties(XElement shape) => shape.Elements().FirstOrDefault()?.Element(P + "cNvPr");

        private static bool IsShape(XElement e) => e.Name.Namespace == P && (e.Name.LocalName == "grpSp" || e.Name.LocalName == "sp" ||
            e.Name.LocalName == "pic" || e.Name.LocalName == "cxnSp" || e.Name.LocalName == "graphicFrame");

        internal IEnumerable<Unit> Find(int slideId, HashSet<(int, string)> visible)
        {
            if (!_slides.TryGetValue(slideId, out var part)) yield break;
            if (!_units.TryGetValue(slideId, out var units))
            {
                units = new List<(HashSet<(int, string)>, Unit)>();
                var rels = Relationships(part);
                foreach (var group in Xml(part)?.Descendants(P + "grpSp") ?? Enumerable.Empty<XElement>())
                {
                    var name = (string?)Properties(group)?.Attribute("name");
                    if (DocumentMirror.ParseName(name) is null) continue;
                    var leaves = new HashSet<(int, string)>();
                    foreach (var shape in group.Descendants().Where(e => IsShape(e) && e.Name != P + "grpSp"))
                        if (Properties(shape) is { } attr && int.TryParse((string?)attr.Attribute("id"), out var id) && (string?)attr.Attribute("name") is string leaf)
                            leaves.Add((id, leaf));
                    if (leaves.Count == 0) continue;
                    var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var tagRel = group.Elements().FirstOrDefault()?.Descendants(P + "tags").FirstOrDefault()?.Attribute(R + "id");
                    if (tagRel is not null && rels.TryGetValue(tagRel.Value, out var target))
                        foreach (var tag in Xml(target)?.Root?.Elements(P + "tag") ?? Enumerable.Empty<XElement>())
                            if ((string?)tag.Attribute("name") is string k) tags[k] = (string?)tag.Attribute("val") ?? "";
                    string? Get(string key) => tags.TryGetValue(key, out var value) ? value : null;
                    var (type, owner) = DocumentMirror.ParseName(name)!.Value;
                    var model = DocumentMirror.TagsMatch(owner, type, Get("ISK_ID"), Get("ISK_TYPE")) ?
                        SketchUnits.JoinChunks(Get, "ISK_MODEL", tags.Count) : null;
                    var bounds = DocumentMirror.ParseTagBounds(Get(SketchUnits.BoundsTag));
                    var drawn = bounds is null ? null : DocumentMirror.BoundsJson(bounds[0], bounds[1], bounds[2], bounds[3],
                        DocumentMirror.TagRotation(Get(SketchUnits.RotationTag), Get(SketchUnits.BoundsTag)) ?? 0);
                    units.Add((leaves, new Unit(name!, model, drawn, true)));
                }
                _units[slideId] = units;
            }
            foreach (var unit in units)
                if (unit.Leaves.IsSubsetOf(visible)) yield return unit.Unit;
        }

        public void Dispose() => _zip.Dispose();
    }
}
