using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using InventaSketch.Core;

namespace InventaSketch.Web.Engine
{
    /// <summary>Reads one legacy model from a local PowerPoint snapshot when Office.js clips string properties.</summary>
    internal static class LegacyDocumentModel
    {
        private const int MiB = 1024 * 1024;
        private const int MaxXml = 4 * MiB;
        private const int MaxGzip = MiB;
        private const int MaxJson = 8 * MiB;
        private const string PropertiesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
        private const string ValueNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private static readonly uint[] CrcTable = MakeCrcTable();

        public static string Recover(byte[] pptx, string mirrorId, string unitId, string unitType, string livePartsJson)
        {
            if (pptx.Length > 64 * MiB || !ValidId(mirrorId) || !ValidId(unitId) ||
                string.IsNullOrEmpty(unitType) || livePartsJson.Length > MaxXml) return "";
            try
            {
                var parts = JsonSerializer.Deserialize<string[]>(livePartsJson);
                if (parts is not { Length: > 0 and <= 8192 } || !BoundedDirectory(pptx)) return "";
                using var file = new MemoryStream(pptx, writable: false);
                using var zip = new ZipArchive(file, ZipArchiveMode.Read);
                var entries = zip.Entries.Where(e => e.FullName == "docProps/custom.xml").Take(2).ToArray();
                if (entries.Length != 1 || entries[0].Length > MaxXml) return "";
                var entry = entries[0];
                using var compressed = entry.Open();
                var xml = ReadLimited(compressed, MaxXml);
                if (xml.Length != entry.Length || Crc32(xml) != entry.Crc32) return "";
                var payload = JoinProperties(xml, mirrorId, parts);
                return payload.Length > 0 && IsModel(payload, unitId, unitType, MaxGzip, MaxJson) ? payload : "";
            }
            catch (Exception e) when (InvalidInput(e)) { return ""; }
        }

        // Regular shape tags and current mirrors already support large drawings. Recovery-specific limits apply
        // only to legacy properties extracted from an archive, not to their existing import path.
        public static bool IsModel(string payload, string id, string type) => IsModel(payload, id, type, int.MaxValue, int.MaxValue);

        private static bool IsModel(string payload, string id, string type, int gzipLimit, int jsonLimit)
        {
            if (string.IsNullOrEmpty(payload) || !ValidId(id) || string.IsNullOrEmpty(type) ||
                !payload.StartsWith("isk1:", StringComparison.Ordinal)) return false;
            try
            {
                var text = payload.AsSpan(5);
                if (text.Length == 0 || text.Length % 4 != 0 || text.Length > (gzipLimit + 2L) / 3 * 4) return false;
                foreach (char c in text) if (char.IsWhiteSpace(c)) return false;
                var bytes = Convert.FromBase64String(payload.Substring(5));
                if (bytes.Length < 18 || bytes.Length > gzipLimit || bytes[0] != 31 || bytes[1] != 139 || bytes[2] != 8) return false;
                uint expectedSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4));
                if (expectedSize > jsonLimit) return false;
                using var input = new MemoryStream(bytes, writable: false);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                var json = ReadLimited(gzip, (int)expectedSize);
                if (json.Length != expectedSize || Crc32(json) != BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(bytes.Length - 8))) return false;
                var doc = DocumentJson.Deserialize(Utf8.GetString(json));
                if (doc.Pages is not { Count: 1 } || doc.Pages[0]?.Order is null || doc.Objects is null) return false;
                var ordered = doc.Pages[0].Order;
                // CompactOf also includes attachment targets. BuildUnit names a single object by its own id,
                // or an assembly by its group id and the type of the first group member in page order.
                if (doc.Objects.TryGetValue(id, out var unit) && unit?.Id == id && unit.Type == type && ordered.Contains(id)) return true;
                var members = ordered.Select(key => doc.Get(key)).Where(o => o?.GroupId == id).Take(2).ToArray();
                return members.Length == 2 && members[0]!.Type == type;
            }
            catch (Exception e) when (InvalidInput(e)) { return false; }
        }

        private static bool ValidId(string id) => id is { Length: > 0 and <= 64 } &&
            id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-');

        private static string JoinProperties(byte[] xml, string id, string[] live)
        {
            string model = "ISK_MODEL_" + id, bounds = "ISK_BOUNDS_" + id + "_";
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { model };
            for (int i = 1; i <= live.Length; i++) wanted.Add(model + "_" + i);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var stream = new MemoryStream(xml, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXml
            });
            reader.MoveToContent();
            if (reader.LocalName != "Properties" || reader.NamespaceURI != PropertiesNamespace) return "";
            while (reader.Read())
            {
                if (reader.Depth > 32) return "";
                if (reader.Depth != 1 || !reader.IsStartElement("property", PropertiesNamespace)) continue;
                var name = reader.GetAttribute("name");
                if (name == null) continue;
                if (name.StartsWith(bounds, StringComparison.OrdinalIgnoreCase)) { owners.Add(name); continue; }
                if (!wanted.Contains(name)) continue;
                using var property = reader.ReadSubtree();
                property.Read();
                property.ReadStartElement();
                if (property.MoveToContent() != XmlNodeType.Element || property.NamespaceURI != ValueNamespace ||
                    property.LocalName is not ("lpwstr" or "lpstr" or "bstr")) return "";
                var value = property.ReadElementContentAsString();
                if (property.MoveToContent() != XmlNodeType.EndElement || !values.TryAdd(name, value)) return "";
            }
            var assembled = new StringBuilder();
            bool recovered = false;
            for (int i = 0; i < live.Length; i++)
            {
                if (i > 0 && owners.Contains(bounds + i)) return "";
                if (!values.TryGetValue(i == 0 ? model : model + "_" + i, out var raw) || string.IsNullOrEmpty(live[i])) return "";
                if (raw != live[i])
                {
                    if (live[i].Length != 255 || !raw.StartsWith(live[i], StringComparison.Ordinal)) return "";
                    recovered = true;
                }
                if (raw.Length + (long)assembled.Length > 5 + (MaxGzip + 2L) / 3 * 4) return "";
                assembled.Append(raw);
            }
            if (!owners.Contains(bounds + live.Length) && values.ContainsKey(model + "_" + live.Length)) return "";
            return recovered ? assembled.ToString() : "";
        }

        // Reject large ZIP directories before ZipArchive materializes one object per entry. PowerPoint packages
        // within the recovery limit use ordinary single-disk ZIP, including archives with a ZIP comment.
        private static bool BoundedDirectory(byte[] file)
        {
            int start = Math.Max(0, file.Length - 22 - ushort.MaxValue);
            for (int i = file.Length - 22; i >= start; i--)
            {
                var end = file.AsSpan(i);
                if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != end.Length - 22) continue;
                int count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
                if (count is < 1 or > 16384 || size > 4 * MiB || (long)offset + size != i ||
                    BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 ||
                    BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != count) return false;
                int cursor = (int)offset;
                for (int entry = 0; entry < count; entry++)
                {
                    if (i - cursor < 46) return false;
                    var header = file.AsSpan(cursor);
                    if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014b50) return false;
                    cursor += 46 + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) +
                        BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
                }
                return cursor == i;
            }
            return false;
        }

        private static byte[] ReadLimited(Stream source, int limit)
        {
            using var result = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = source.Read(buffer)) > 0)
            {
                if (result.Length + count > limit) throw new InvalidDataException("Entry exceeds its size limit.");
                result.Write(buffer, 0, count);
            }
            return result.ToArray();
        }

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++) value = (value >> 1) ^ ((value & 1) == 0 ? 0 : 0xedb88320u);
                table[i] = value;
            }
            return table;
        }

        private static uint Crc32(byte[] bytes)
        {
            uint value = uint.MaxValue;
            foreach (byte b in bytes) value = CrcTable[(value ^ b) & 255] ^ (value >> 8);
            return ~value;
        }

        private static bool InvalidInput(Exception e) => e is IOException or InvalidDataException or FormatException or
            XmlException or JsonException or ArgumentException or InvalidOperationException or NotSupportedException;
    }
}
