using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn.OnSlide
{
    /// <summary>Maintains the presentation-level model tags written by the Office.js add-in.</summary>
    internal static class WebModelTags
    {
        private const string Prefix = "ISK_M_";
        private const int ChunkSize = 30000; // Office.js chunkTag: KEY, KEY_2 … KEY_n, KEY_N = count.

        internal static void Sync(PowerPoint.Presentation presentation, IReadOnlyDictionary<string, string> models, IEnumerable<string>? preservedKeys = null)
        {
            var tags = presentation.Tags;
            var existing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 1; i <= tags.Count; i++)
            {
                var name = tags.Name(i);
                if (name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) existing[name] = tags[name];
            }
            if (existing.Count == 0) return;
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (preservedKeys is not null) live.UnionWith(preservedKeys);
            foreach (PowerPoint.Slide slide in presentation.Slides)
                foreach (PowerPoint.Shape shape in slide.Shapes) CollectKeys(shape, live);
            var desired = Updated(existing, live, models);
            foreach (var entry in desired)
                if (!existing.TryGetValue(entry.Key, out var old) || old != entry.Value) tags.Add(entry.Key, entry.Value);
            foreach (var key in existing.Keys)
                if (!desired.ContainsKey(key)) tags.Delete(key);
        }

        private static void CollectKeys(PowerPoint.Shape shape, HashSet<string> live)
        {
            // An ungrouped web drawing can have individually named pieces ending in #1, #2, …
            var name = Regex.Replace(shape.Name, @"#\d+$", "");
            var key = DocumentMirror.Alias(name) ?? DocumentMirror.ParseName(name)?.Id ?? shape.Tags["ISK_ID"];
            if (!string.IsNullOrEmpty(key)) live.Add(key);
            else if (shape.Type == Office.MsoShapeType.msoGroup)
                foreach (PowerPoint.Shape child in shape.GroupItems) CollectKeys(child, live);
        }

        internal static Dictionary<string, string> Updated(Dictionary<string, string> existing, IEnumerable<string> live,
            IReadOnlyDictionary<string, string> models)
        {
            var desired = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var roots = new HashSet<string>(live.Select(key => Prefix + key), StringComparer.OrdinalIgnoreCase);
            var native = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in models) native[Prefix + entry.Key] = entry.Value;
            foreach (var root in roots)
            {
                if (!existing.TryGetValue(root, out var old)) continue;
                if (!native.TryGetValue(root, out var payload))
                {
                    // Some older web files have no other copy of the model. Preserve their declared parts.
                    desired[root] = old;
                    if (roots.Contains(root + "_N") || !existing.TryGetValue(root + "_N", out var countText)) continue;
                    desired[root + "_N"] = countText;
                    var validCount = int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0;
                    foreach (var part in existing)
                        if (part.Key.StartsWith(root + "_", StringComparison.OrdinalIgnoreCase) && !roots.Contains(part.Key)
                            && int.TryParse(part.Key.Substring(root.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                            && index >= 2 && (!validCount || index <= count)) desired[part.Key] = part.Value;
                    continue;
                }
                var parts = Math.Max(1, (int)Math.Ceiling(payload.Length / (double)ChunkSize));
                // A colliding tag cannot describe two models. The native drawing already has its validated
                // local tags and document properties. Preserve the other drawing's independent base tag.
                if (parts > 1 && (roots.Contains(root + "_N") || Enumerable.Range(2, parts - 1).Any(i => roots.Contains(PartName(root, i))))) continue;
                for (var i = 1; i <= parts; i++)
                {
                    var offset = (i - 1) * ChunkSize;
                    desired[i == 1 ? root : PartName(root, i)] = payload.Substring(offset, Math.Min(ChunkSize, payload.Length - offset));
                }
                if (parts > 1) desired[root + "_N"] = parts.ToString(CultureInfo.InvariantCulture);
            }
            return desired;
        }

        private static string PartName(string root, int number) => root + "_" + number.ToString(CultureInfo.InvariantCulture);
    }
}
