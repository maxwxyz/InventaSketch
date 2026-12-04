using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using InventaSketch.Core;
using Office = Microsoft.Office.Core;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;

namespace InventaSketch.AddIn.OnSlide
{
    /// <summary>
    /// Document-level mirror of the unit models for exchange with LibreOffice (ADR-0006). LibreOffice drops PowerPoint
    /// shape tags, but keeps the shape name <c>ISK:&lt;type&gt;:&lt;id&gt;</c> and custom document properties. So before
    /// saving, every unit's model goes to <c>ISK_MODEL_&lt;id&gt;</c> (chunks <c>_1</c>, <c>_2</c> … of 255 characters
    /// for Office.js) and its drawn bounds to <c>ISK_BOUNDS_&lt;id&gt;</c>; after opening, units drawn by
    /// LibreOffice (named, with a mirrored model, without tags) get their tags back and become editable here.
    /// </summary>
    internal static class DocumentMirror
    {
        public const string ModelPrefix = "ISK_MODEL_";
        public const string BoundsPrefix = "ISK_BOUNDS_";
        public const int Chunk = 255;
        private const int StringProperty = 4; // msoPropertyTypeString

        private static readonly Regex UnitName = new(@"^ISK:([^:]+):([0-9A-Za-z_.-]{1,64})(?:@(m[0-9a-f]{32}))?$", RegexOptions.CultureInvariant);

        internal static string? Alias(string? name)
        {
            var match = UnitName.Match(name ?? "");
            return match.Success && match.Groups[3].Success ? match.Groups[3].Value : null;
        }

        // ------------------------------------------------------------------ format (pure, unit-tested)

        /// <summary>(type, id) from a unit name <c>ISK:&lt;type&gt;:&lt;id&gt;</c>; null for other shapes.</summary>
        internal static (string Type, string Id)? ParseName(string? name)
        {
            var m = UnitName.Match(name ?? "");
            return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : null;
        }

        /// <summary>Property names and values of a chunked value: base, base_1, base_2 … (at least one part).</summary>
        internal static List<(string Name, string Value)> Chunks(string baseName, string value, int chunk = Chunk)
        {
            value ??= "";
            var list = new List<(string, string)>();
            for (var i = 0; i == 0 || i * chunk < value.Length; i++)
                list.Add((i == 0 ? baseName : baseName + "_" + i.ToString(CultureInfo.InvariantCulture),
                    value.Substring(Math.Min(value.Length, i * chunk), Math.Min(chunk, Math.Max(0, value.Length - i * chunk)))));
            return list;
        }

        /// <summary>Joins base, base_1, base_2 … read with <paramref name="read"/> (null = missing); null if base is missing.</summary>
        internal static string? Join(Func<string, string?> read, string baseName)
        {
            var first = read(baseName);
            if (first is null) return null;
            var sb = new StringBuilder(first);
            for (var i = 1; ; i++)
            {
                var part = read(baseName + "_" + i.ToString(CultureInfo.InvariantCulture));
                if (part is null) break;
                sb.Append(part);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Bounds in the LibreOffice extension's format: {"x","y","w","h"} in points and "r", the rotation in 1/100 degree
        /// counter-clockwise (PowerPoint's <c>Rotation</c> is clockwise in degrees).
        /// </summary>
        internal static string BoundsJson(float x, float y, float w, float h, float rotationClockwise)
        {
            string N(float v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
            var r = (int)Math.Round(-rotationClockwise * 100) % 36000;
            if (r < 0) r += 36000;
            return "{\"x\":" + N(x) + ",\"y\":" + N(y) + ",\"w\":" + N(w) + ",\"h\":" + N(h) + ",\"r\":" + r.ToString(CultureInfo.InvariantCulture) + "}";
        }

        /// <summary>x, y, w, h (pt) from <see cref="BoundsJson"/>; null if unreadable.</summary>
        internal static float[]? ParseBounds(string? json)
        {
            return JsonBounds(json, "x", "y", "w", "h");
        }

        private static float[]? JsonBounds(string? json, params string[] keys)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                using var data = JsonDocument.Parse(json!);
                var b = new float[4];
                for (var i = 0; i < keys.Length; i++)
                    if (data.RootElement.ValueKind != JsonValueKind.Object || !data.RootElement.TryGetProperty(keys[i], out var p) ||
                        p.ValueKind != JsonValueKind.Number || !p.TryGetSingle(out b[i]) || float.IsInfinity(b[i])) return null;
                return b[2] < 0 || b[3] < 0 ? null : b;
            }
            catch (JsonException) { return null; }
        }

        private static float? JsonAngle(string? json, string key)
        {
            if (string.IsNullOrEmpty(json) || !json!.TrimStart().StartsWith("{", StringComparison.Ordinal)) return null;
            try
            {
                using var data = JsonDocument.Parse(json);
                return data.RootElement.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.Number &&
                    p.TryGetSingle(out var r) && !float.IsInfinity(r) ? r : (float?)null;
            }
            catch (JsonException) { return null; }
        }

        internal static float? TagRotation(string? tag, string? bounds) =>
            float.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && !float.IsInfinity(r) && !float.IsNaN(r) ? r : JsonAngle(bounds, "rotation");

        internal static float? MirrorRotation(string? bounds)
            => JsonAngle(bounds, "r") is float r ? ((-r / 100) % 360 + 360) % 360 : (float?)null;

        /// <summary>Mirror properties of units that are no longer in the presentation (same rule as the LibreOffice extension).</summary>
        internal static List<string> Orphans(IEnumerable<string> names, ICollection<string> alive)
        {
            var list = new List<string>();
            foreach (var n in names)
            {
                foreach (var prefix in new[] { ModelPrefix, BoundsPrefix })
                {
                    if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var rest = n.Substring(prefix.Length);
                    var baseId = Regex.Replace(rest, @"_\d+$", "");
                    if (!alive.Contains(rest) && (prefix == BoundsPrefix || !alive.Contains(baseId))) list.Add(n);
                }
            }
            return list;
        }

        /// <summary>"left;top;width;height" of the ISK_BOUNDS tag; null if unreadable.</summary>
        internal static float[]? ParseTagBounds(string? tag)
        {
            var parts = (tag ?? "").Split(';');
            if (parts.Length != 4) return JsonBounds(tag, "left", "top", "width", "height");
            var v = new float[4];
            for (var i = 0; i < 4; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || float.IsInfinity(v[i]) || float.IsNaN(v[i])) return null;
            return v[2] < 0 || v[3] < 0 ? null : v;
        }

        // ------------------------------------------------------------------ PowerPoint

        internal const string LeafUnit = "ISK_UNIT";
        private const string LeafModel = "ISK_UNIT_MODEL";
        private const string LeafBounds = "ISK_UNIT_BOUNDS";

        private static bool Root(PowerPoint.Shape s) => ParseName(s.Name) is not null || !string.IsNullOrEmpty(s.Tags["ISK_ID"]);

        private static IEnumerable<PowerPoint.Shape> Leaves(PowerPoint.Shape group, bool retainUnits = false)
        {
            var children = group.GroupItems;
            for (var i = 1; i <= children.Count; i++)
            {
                var child = children[i];
                if (child.Type == Office.MsoShapeType.msoGroup && !(retainUnits && Root(child)))
                    foreach (var leaf in Leaves(child, retainUnits)) yield return leaf;
                else yield return child;
            }
        }

        private static void TagIfChanged(PowerPoint.Shape shape, string key, string value)
        {
            if (shape.Tags[key] != value) shape.Tags.Add(key, value);
        }

        // Grouping the drawing together with a native PowerPoint shape makes its root invisible to the COM API.
        // Each primitive records its physical unit name. Only one carries a backup for grouping before the first save.
        internal static void MarkLeaves(PowerPoint.Shape shape, string name, string model, string? bounds = null)
        {
            if (shape.Type != Office.MsoShapeType.msoGroup || ParseName(name) is null) return;
            var first = true;
            foreach (var leaf in Leaves(shape))
            {
                TagIfChanged(leaf, LeafUnit, name);
                if (first)
                {
                    first = false;
                    TagIfChanged(leaf, LeafModel, model);
                    TagIfChanged(leaf, LeafBounds, bounds ?? BoundsJson(shape.Left, shape.Top, shape.Width, shape.Height, shape.Rotation));
                }
                else if (!string.IsNullOrEmpty(leaf.Tags[LeafModel]))
                {
                    leaf.Tags.Delete(LeafModel);
                    if (!string.IsNullOrEmpty(leaf.Tags[LeafBounds])) leaf.Tags.Delete(LeafBounds);
                }
            }
        }

        private sealed class Inventory
        {
            public List<PowerPoint.Shape> Roots { get; } = new();
            public List<SavedUnitGroups.Unit> Nested { get; } = new();
        }

        private static Inventory Scan(PowerPoint.Presentation pres, bool inspectNested, IEnumerable<string>? mirroredKeys = null)
        {
            var found = new Inventory();
            var pending = new List<(int Slide, HashSet<(int, string)> Leaves, bool ModelTrace)>();
            foreach (PowerPoint.Slide slide in pres.Slides)
                foreach (PowerPoint.Shape s in slide.Shapes)
                {
                    if (Root(s)) { found.Roots.Add(s); continue; }
                    if (s.Type != Office.MsoShapeType.msoGroup) continue;
                    var legacyLeaves = new HashSet<(int, string)>();
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    var backups = new HashSet<string>(StringComparer.Ordinal);
                    var trace = false;
                    foreach (var leaf in Leaves(s, true))
                    {
                        if (Root(leaf)) { found.Roots.Add(leaf); continue; }
                        if (!inspectNested) continue;
                        var name = leaf.Tags[LeafUnit];
                        if (ParseName(name) is null)
                        {
                            legacyLeaves.Add((leaf.Id, leaf.Name));
                            trace |= leaf.Name.StartsWith("isk-part-", StringComparison.OrdinalIgnoreCase) ||
                                !string.IsNullOrEmpty(leaf.Tags[NativeFormat.ObjectTag]) || !string.IsNullOrEmpty(leaf.Tags[NativeFormat.Tag]);
                            continue;
                        }
                        names.Add(name);
                        var model = leaf.Tags[LeafModel];
                        if (!string.IsNullOrEmpty(model))
                        {
                            backups.Add(name);
                            found.Nested.Add(new SavedUnitGroups.Unit(name, model, leaf.Tags[LeafBounds]));
                        }
                    }
                    foreach (var name in names.Except(backups)) found.Nested.Add(new SavedUnitGroups.Unit(name, null, null));
                    if (legacyLeaves.Count > 0) pending.Add((slide.SlideID, legacyLeaves, trace));
                }
            if (pending.Count == 0) return found;
            var visible = new HashSet<string>(found.Roots.Select(s => Alias(s.Name) ?? ParseName(s.Name)?.Id ?? s.Tags["ISK_ID"]), StringComparer.OrdinalIgnoreCase);
            visible.UnionWith(found.Nested.Select(u => Alias(u.Name) ?? ParseName(u.Name)!.Value.Id));
            var unresolved = mirroredKeys?.Any(key => !visible.Contains(key)) == true;
            if ((!unresolved && !pending.Any(g => g.ModelTrace)) || !File.Exists(pres.FullName)) return found;
            using var stream = File.Open(pres.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                using var file = new SavedUnitGroups(stream);
                foreach (var group in pending.Where(g => unresolved || g.ModelTrace))
                    found.Nested.AddRange(file.Find(group.Slide, group.Leaves));
            }
            catch (InvalidDataException) { } // E.g. a binary .ppt, not an Open XML package.
            return found;
        }

        // PowerPoint returns an IDispatch, including when called from a separate automation process. The proxy
        // does not always expose Office.DocumentProperties or Office.DocumentProperty through QueryInterface.
        private static object Props(PowerPoint.Presentation pres) => pres.CustomDocumentProperties;

        private static object? Dispatch(object target, string member, BindingFlags operation, params object[] args)
            => target.GetType().InvokeMember(member, operation | BindingFlags.Public | BindingFlags.Instance |
                BindingFlags.OptionalParamBinding, null, target, args, CultureInfo.InvariantCulture);

        internal static string? ReadSetting(PowerPoint.Presentation pres, string key)
        {
            var map = ByName(Props(pres));
            return Join(name => Value(map, name), key);
        }

        internal static void WriteSetting(PowerPoint.Presentation pres, string key, string value)
        {
            var props = Props(pres);
            var map = ByName(props);
            ReplaceSettingChunks(key, value, (k, v) => Set(props, map, k, v), map.ContainsKey, k => Remove(map, k));
        }

        internal static void RemoveSetting(PowerPoint.Presentation pres, string key)
        {
            var map = ByName(Props(pres));
            Remove(map, key);
            for (var i = 1; map.ContainsKey(key + "_" + i.ToString(CultureInfo.InvariantCulture)); i++)
                Remove(map, key + "_" + i.ToString(CultureInfo.InvariantCulture));
        }

        internal static void ReplaceSettingChunks(string key, string value, Action<string, string> write,
            Func<string, bool> exists, Action<string> remove)
        {
            // Office.js can store up to 255 characters per custom string property.
            var chunks = Chunks(key, value, 255);
            foreach (var (name, text) in chunks) write(name, text);
            for (var i = chunks.Count; ; i++)
            {
                var name = key + "_" + i.ToString(CultureInfo.InvariantCulture);
                if (!exists(name)) break;
                remove(name);
            }
        }

        internal static Dictionary<string, object> ByName(object props)
        {
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var count = Convert.ToInt32(Dispatch(props, "Count", BindingFlags.GetProperty), CultureInfo.InvariantCulture);
            for (var i = 1; i <= count; i++)
            {
                var property = Dispatch(props, "Item", BindingFlags.GetProperty, i)!;
                var name = (string)Dispatch(property, "Name", BindingFlags.GetProperty)!;
                map[name] = property;
            }
            return map;
        }

        internal static string? Value(Dictionary<string, object> map, string name)
        {
            if (!map.TryGetValue(name, out var p)) return null;
            try { return Convert.ToString(Dispatch(p, "Value", BindingFlags.GetProperty), CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        internal static void Set(object props, Dictionary<string, object> map, string name, string value)
        {
            if (map.TryGetValue(name, out var p))
            {
                if (Value(map, name) == value) return;
                var originalType = Convert.ToInt32(Dispatch(p, "Type", BindingFlags.GetProperty), CultureInfo.InvariantCulture);
                if (originalType == StringProperty)
                {
                    Dispatch(p, "Value", BindingFlags.SetProperty, value);
                    return;
                }
                var original = Dispatch(p, "Value", BindingFlags.GetProperty);
                Dispatch(p, "Delete", BindingFlags.InvokeMethod);
                try { map[name] = Add(StringProperty, value); }
                catch
                {
                    map[name] = Add(originalType, original!);
                    throw;
                }
                return;
            }
            map[name] = Add(StringProperty, value);
            object Add(int type, object data) => Dispatch(props, "Add", BindingFlags.InvokeMethod, name, false, type, data)!;
        }

        internal static void Remove(Dictionary<string, object> map, string name)
        {
            if (!map.TryGetValue(name, out var p)) return;
            Dispatch(p, "Delete", BindingFlags.InvokeMethod);
            map.Remove(name);
        }

        internal static bool TagsMatch(string id, string? type, string? taggedId, string? taggedType) =>
            (string.IsNullOrEmpty(taggedId) || id == taggedId) && (string.IsNullOrEmpty(taggedType) || type == taggedType);

        internal static (string? Payload, bool Local) ChooseModel(string id, string type, string? local,
            Func<string?> property, Func<string?> presentationTag, Func<SketchDocument, SketchDocument>? nativeFormatting = null)
        {
            if (SketchUnits.OwnedModel(local, id, type) is { } owned)
            {
                // Keep the reference geometry paired with the saved bounds, while preserving PowerPoint colour and
                // font changes for hosts that discard native tags. Embedded docking targets belong to another
                // shape and keep their original model. The local undoable shape is never rewritten.
                if (nativeFormatting is not null)
                {
                    var folded = nativeFormatting(owned);
                    if (!ReferenceEquals(owned, folded))
                    {
                        var original = DocumentJson.FromCompact(local!);
                        var updated = Edits.Update(original, owned.Objects.Keys, o => o with { Style = folded.Get(o.Id)!.Style, Parts = folded.Get(o.Id)!.Parts });
                        return (DocumentJson.ToCompact(updated), true);
                    }
                }
                return (local, true);
            }
            var mirrored = property();
            if (SketchUnits.OwnedModel(mirrored, id, type) is not null) return (mirrored, false);
            var legacy = presentationTag();
            return SketchUnits.OwnedModel(legacy, id, type) is not null ? (legacy, false) : (null, false);
        }

        private sealed record Source(PowerPoint.Shape Shape, string Type, string Id, string Key, string? Model,
            bool Local, float[] Bounds, float? Angle);

        private static string? PropertyModel(Dictionary<string, object> properties, string key)
        {
            var root = ModelPrefix + key;
            return Join(n => n != root && properties.ContainsKey(BoundsPrefix + n.Substring(ModelPrefix.Length))
                ? null : Value(properties, n), root);
        }

        internal static IEnumerable<string> ObsoleteChunks(IEnumerable<string> names, string key, int count, ISet<string> physicalKeys)
        {
            var prefix = ModelPrefix + key + "_";
            foreach (var name in names)
            {
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var suffix = name.Substring(prefix.Length);
                if (suffix.Length > 0 && suffix[0] != '0' && int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var i)
                    && i >= count && !physicalKeys.Contains(key + "_" + suffix)) yield return name;
            }
        }

        private static Source SourceOf(PowerPoint.Shape s, PowerPoint.Presentation pres, Dictionary<string, object> properties, bool includeNativeFormatting)
        {
            var named = ParseName(s.Name);
            var taggedId = s.Tags["ISK_ID"];
            var taggedType = s.Tags["ISK_TYPE"];
            var id = named?.Id ?? taggedId;
            var type = named?.Type ?? taggedType;
            var key = Alias(s.Name) ?? id;
            var local = TagsMatch(id, type, taggedId, taggedType) ? SketchUnits.ModelTag(s) : null;
            string? delegatedBounds = null;
            string? PhysicalBackupOrMirror()
            {
                if (s.Type == Office.MsoShapeType.msoGroup)
                    foreach (var leaf in Leaves(s))
                    {
                        if (leaf.Tags[LeafUnit] != s.Name) continue;
                        var backup = leaf.Tags[LeafModel];
                        if (SketchUnits.OwnedModel(backup, id, type) is null) continue;
                        delegatedBounds = leaf.Tags[LeafBounds];
                        return backup;
                    }
                return PropertyModel(properties, key);
            }
            var model = ChooseModel(id, type, local, PhysicalBackupOrMirror,
                () => SketchUnits.JoinChunks(k => pres.Tags[k], "ISK_M_" + key.ToUpperInvariant(), pres.Tags.Count),
                includeNativeFormatting ? doc => NativeFormat.Fold(s, doc) : null);
            var tagBounds = model.Local ? s.Tags[SketchUnits.BoundsTag] : null;
            var propertyBounds = delegatedBounds ?? Value(properties, BoundsPrefix + key);
            var b = ParseTagBounds(tagBounds) ?? ParseBounds(propertyBounds) ?? new[] { s.Left, s.Top, s.Width, s.Height };
            var rotation = (model.Local ? TagRotation(s.Tags[SketchUnits.RotationTag], tagBounds) : null) ?? MirrorRotation(propertyBounds);
            return new Source(s, type, id, key, model.Payload, model.Local, b, rotation);
        }

        internal static void RequireDistinctHiddenCopies(IEnumerable<SavedUnitGroups.Unit> units)
        {
            foreach (var group in units.GroupBy(u => Alias(u.Name) ?? ParseName(u.Name)!.Value.Id, StringComparer.OrdinalIgnoreCase))
            {
                var backups = group.Select(u => u.Payload).Where(m => !string.IsNullOrEmpty(m)).Distinct(StringComparer.Ordinal);
                var (type, id) = ParseName(group.First().Name)!.Value;
                if (backups.Skip(1).Any() && backups.Count(model => SketchUnits.OwnedModel(model, id, type) is not null) > 1)
                    throw new InvalidOperationException("Ungroup the native PowerPoint groups containing the different copies of " +
                        group.First().Name + " and save again so each copy gets its own model. / Heben Sie die nativen PowerPoint-Gruppen um die unterschiedlichen Kopien von " +
                        group.First().Name + " auf und speichern Sie erneut, damit jede Kopie ihr eigenes Modell erhält.");
            }
        }

        /// <summary>
        /// Writes the mirror of all units (before saving) and removes the mirror of units that are gone. Units the user
        /// moved or resized natively keep their drawn bounds, so LibreOffice takes the native edit over like this add-in does.
        /// </summary>
        public static int Write(PowerPoint.Presentation pres)
        {
            var props = Props(pres);
            var map = ByName(props);
            // Read every occurrence first. Updating the shared mirror of the original must not change the
            // fallback of its as-yet-unprocessed copy. On a failed enumeration no properties are removed.
            var inventory = Scan(pres, true, map.Keys.Where(k => k.StartsWith(BoundsPrefix, StringComparison.OrdinalIgnoreCase)).Select(k => k.Substring(BoundsPrefix.Length)));
            RequireDistinctHiddenCopies(inventory.Nested);
            var sources = inventory.Roots.Select(s => SourceOf(s, pres, map, true)).ToList();
            string Key(SavedUnitGroups.Unit u) => Alias(u.Name) ?? ParseName(u.Name)!.Value.Id;
            var nestedKeys = new HashSet<string>(inventory.Nested.Select(Key), StringComparer.OrdinalIgnoreCase);
            var physicalKeys = new HashSet<string>(sources.Select(s => s.Key).Concat(nestedKeys), StringComparer.OrdinalIgnoreCase);
            var oldChunks = map.Keys.Where(n => n.StartsWith(ModelPrefix, StringComparison.OrdinalIgnoreCase) && n.LastIndexOf('_') > ModelPrefix.Length)
                .ToLookup(n => n.Substring(ModelPrefix.Length, n.LastIndexOf('_') - ModelPrefix.Length), StringComparer.OrdinalIgnoreCase);
            var alive = new HashSet<string>(sources.Where(s => s.Model is null).Select(s => s.Key), StringComparer.OrdinalIgnoreCase);
            alive.UnionWith(nestedKeys); // Reserve them before assigning aliases to visible copies.
            var reservedParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in physicalKeys)
                if (Regex.Match(key, @"^(.+)_[1-9]\d*$") is { Success: true } suffix) reservedParents.Add(suffix.Groups[1].Value);
            var written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void StoreModel(string key, string model, string? bounds)
            {
                var chunks = Chunks(ModelPrefix + key, model);
                foreach (var (name, value) in chunks) Set(props, map, name, value);
                foreach (var obsolete in ObsoleteChunks(oldChunks[key], key, chunks.Count, physicalKeys)) Remove(map, obsolete);
                if (bounds is not null) Set(props, map, BoundsPrefix + key, bounds);
                written[key] = model;
            }
            foreach (var group in inventory.Nested.GroupBy(Key, StringComparer.OrdinalIgnoreCase))
            {
                var key = group.Key;
                var hidden = group.First();
                var (type, id) = ParseName(hidden.Name)!.Value;
                if (group.Skip(1).Any())
                    hidden = group.OrderBy(u => u.FromSavedFile).FirstOrDefault(u => SketchUnits.OwnedModel(u.Payload, id, type) is not null) ?? hidden;
                var current = PropertyModel(map, key);
                var model = ChooseModel(id, type, hidden.FromSavedFile ? current : hidden.Payload,
                    () => hidden.FromSavedFile ? hidden.Payload : current,
                    () => SketchUnits.JoinChunks(k => pres.Tags[k], "ISK_M_" + key.ToUpperInvariant(), pres.Tags.Count));
                if (model.Payload is null) continue;
                var fromGroup = hidden.FromSavedFile ? !model.Local : model.Local;
                var bounds = fromGroup && ParseBounds(hidden.Bounds) is not null ? hidden.Bounds : Value(map, BoundsPrefix + key);
                StoreModel(key, model.Payload, bounds);
            }
            foreach (var src in sources)
            {
                if (src.Model is null) continue;
                var key = src.Key;
                if (reservedParents.Contains(key) || !alive.Add(key))
                {
                    do { key = "m" + Guid.NewGuid().ToString("N"); } while (!alive.Add(key));
                    src.Shape.Name = $"ISK:{src.Type}:{src.Id}@{key}";
                }
                var b = src.Bounds;
                var bounds = BoundsJson(b[0], b[1], b[2], b[3], src.Angle ?? 0);
                StoreModel(key, src.Model, bounds);
                MarkLeaves(src.Shape, src.Shape.Name, src.Model, bounds);
            }
            foreach (var name in Orphans(map.Keys.ToList(), alive)) Remove(map, name);
            WebModelTags.Sync(pres, written, nestedKeys);
            return written.Count;
        }

        /// <summary>
        /// Gives units drawn by LibreOffice (shape named <c>ISK:&lt;type&gt;:&lt;id&gt;</c> with a mirrored model, no tags)
        /// their tags back, so they are units here. The bounds recorded by LibreOffice become the drawn bounds, so a native
        /// move or resize done in LibreOffice is taken over on the next edit. Leaves the presentation's saved state as it was.
        /// </summary>
        public static int Adopt(PowerPoint.Presentation pres)
        {
            var candidates = Scan(pres, false).Roots;
            if (candidates.Count == 0) return 0;
            var map = ByName(Props(pres));
            var wasSaved = pres.Saved == Office.MsoTriState.msoTrue;
            var adopted = 0;
            foreach (var s in candidates)
            {
                try
                {
                    var src = SourceOf(s, pres, map, false);
                    if (Restore(src)) adopted++;
                }
                catch (Exception ex)
                {
                    Log.Error("Adopt unit " + s.Name, ex);
                }
            }
            if (wasSaved && adopted > 0) pres.Saved = Office.MsoTriState.msoTrue;
            return adopted;
        }

        private static bool Restore(Source src)
        {
            var shape = src.Shape;
            if (src.Model is null || (src.Local && shape.Tags["ISK_ID"] == src.Id && shape.Tags["ISK_TYPE"] == src.Type)) return false;
            shape.Tags.Add("ISK_ID", src.Id);
            shape.Tags.Add("ISK_TYPE", src.Type);
            shape.Tags.Add("ISK_MODEL", src.Model);
            if (!string.IsNullOrEmpty(shape.Tags["ISK_MODEL_N"])) shape.Tags.Add("ISK_MODEL_N", "1");
            shape.Tags.Add(SketchUnits.BoundsTag, string.Join(";", src.Bounds.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
            if (src.Angle is float r) shape.Tags.Add(SketchUnits.RotationTag, r.ToString("R", CultureInfo.InvariantCulture));
            if (!src.Local) NativeFormat.Snapshot(shape);
            return true;
        }

        // PowerPoint re-exposes the real model group after the user ungroups an ordinary container. Repair that
        // physical root on its first normal read. Never turn a primitive carrying a backup into an editable unit.
        internal static bool RestoreVisible(PowerPoint.Shape shape)
        {
            if (ParseName(shape.Name) is null || shape.Parent is not PowerPoint.Slide slide ||
                slide.Parent is not PowerPoint.Presentation pres) return false;
            var saved = pres.Saved;
            var restored = Restore(SourceOf(shape, pres, ByName(Props(pres)), false));
            if (restored && saved == Office.MsoTriState.msoTrue) pres.Saved = saved;
            return restored;
        }
    }
}
