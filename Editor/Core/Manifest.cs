using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Emredilek.PermissionTrace
{
    internal sealed class Manifest
    {
        const string Android = "http://schemas.android.com/apk/res/android";
        public string Package, Version;
        public readonly SortedDictionary<string, SortedSet<string>> declarations =
            new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);

        void Add(string module, string tag, string name, string maximum, string flags)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Permission name missing.");
            if (!declarations.TryGetValue(name, out var specs))
                declarations.Add(name, specs = new SortedSet<string>(StringComparer.Ordinal));
            specs.Add(module + (tag == "uses-permission" ? "" : " · API 23+") +
                (maximum == "" ? "" : " · max API " + maximum) + (flags == "" ? "" : " · flags " + flags));
        }

        static bool IsPermission(string s) => s == "uses-permission" || s == "uses-permission-sdk-23" ||
            s == "uses-permission-sdk-m";

        static string Attr(Wire element, string name, string ns = Android)
        {
            foreach (Wire a in element.Fields(4))
            {
                if (a.String(2) != name || a.String(1) != ns) continue;
                var raw = a.String(3);
                if (raw.Length > 0) return raw;
                var item = a.Get(6);
                if (item == null) return "";
                var primitive = item.Get(7)?.Fields().FirstOrDefault();
                if (primitive != null) return primitive.integer.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return item.Get(2)?.String(1) ?? item.Get(3)?.String(1) ?? "";
            }
            return "";
        }

        public static Manifest Load(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Select an existing AAB or AndroidManifest.xml.");
            var data = new Manifest();
            if (path.EndsWith(".aab", StringComparison.OrdinalIgnoreCase))
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    var entries = zip.Entries.Where(e => e.FullName.EndsWith("/manifest/AndroidManifest.xml", StringComparison.Ordinal)
                        && e.FullName.Count(c => c == '/') == 2).ToList();
                    if (entries.Count > 512 || entries.Count(e => e.FullName.StartsWith("base/", StringComparison.Ordinal)) != 1)
                        throw new InvalidDataException("Expected exactly one base module.");
                    foreach (var entry in entries)
                    {
                        string module = entry.FullName.Split('/')[0];
                        var root = Wire.Read(entry).Get(1);
                        if (root?.String(3) != "manifest") throw new InvalidDataException("Invalid AAPT2 manifest.");
                        if (module == "base")
                        {
                            data.Package = Attr(root, "package", "");
                            data.Version = Attr(root, "versionCode");
                        }
                        foreach (var node in root.Fields(5))
                        {
                            var tag = node.Get(1);
                            if (tag == null || !IsPermission(tag.String(3))) continue;
                            data.Add(module, tag.String(3), Attr(tag, "name"), Attr(tag, "maxSdkVersion"),
                                Attr(tag, "usesPermissionFlags"));
                        }
                    }
                }
            }
            else
            {
                using (var xml = XmlReader.Create(path, new XmlReaderSettings {
                    XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16777216
                }))
                {
                    XElement root = XElement.Load(xml);
                    if (root.Name != "manifest") throw new InvalidDataException("Expected a merged Android manifest.");
                    XNamespace android = Android;
                    data.Package = (string)root.Attribute("package");
                    data.Version = (string)root.Attribute(android + "versionCode") ?? "";
                    foreach (XElement el in root.Elements().Where(e => IsPermission(e.Name.LocalName)))
                        data.Add("base", el.Name.LocalName, (string)el.Attribute(android + "name"),
                            (string)el.Attribute(android + "maxSdkVersion") ?? "",
                            (string)el.Attribute(android + "usesPermissionFlags") ?? "");
                }
            }
            if (string.IsNullOrWhiteSpace(data.Package)) throw new InvalidDataException("Missing application identifier.");
            return data;
        }

        public bool MatchesBase(Manifest other)
        {
            if (Package != other.Package || Version != other.Version) return false;
            var parts = declarations.SelectMany(d => d.Value.Where(s => s == "base" ||
                s.StartsWith("base · ", StringComparison.Ordinal)).Select(s => d.Key + "=" + s));
            return parts.SequenceEqual(other.declarations.SelectMany(d => d.Value.Select(s => d.Key + "=" + s)));
        }
    }
}
