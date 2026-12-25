using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Emredilek.PermissionTrace
{
    // The merger report may repeat the same source, reject one occurrence or describe a removal.
    // Never infer that a permission ships solely because an ADDED record exists.
    internal sealed class Origins
    {
        static readonly Regex Tag = new Regex(@"^uses-permission(?:-sdk-(?:23|m))?#(\S+)");
        static readonly Regex Source = new Regex(@"^(ADDED|MERGED|IMPLIED|INJECTED|REJECTED|REMOVED) from (?:\[([^\]]+)\] )?(.*)$");
        static readonly Regex Package = new Regex(@"(?:implementation|api|compileOnly|runtimeOnly)\s*\(?\s*['""]([\w.-]+:[\w.-]+):[^'""]+['""].*?//\s*(?:Assets|Packages)/([^/\s]+)(?:/.*)?");
        static readonly Regex Dependency = new Regex(@"^([| ]*)[+\\]--- (?:project (:[\w.:-]+)|([\w.-]+:[\w.-]+)(?=:|\s|$))");
        readonly Dictionary<string, SortedSet<string>> active = new Dictionary<string, SortedSet<string>>();
        readonly Dictionary<string, SortedSet<string>> mentioned = new Dictionary<string, SortedSet<string>>();
        readonly Dictionary<string, SortedSet<string>> paths = new Dictionary<string, SortedSet<string>>();
        readonly Dictionary<string, SortedSet<string>> packages = new Dictionary<string, SortedSet<string>>();
        public IEnumerable<string> All => mentioned.Keys.OrderBy(n => n, StringComparer.Ordinal);

        static void Record(Dictionary<string, SortedSet<string>> data, string key, string text)
        {
            if (!data.TryGetValue(key, out var list)) data.Add(key, list = new SortedSet<string>(StringComparer.Ordinal));
            list.Add(text);
        }

        public Origins(string file, string app, string tree, string gradle)
        {
            string name = "";
            foreach (string line in Input.Text(file).Split('\n'))
            {
                if (line.Length == 0 || char.IsWhiteSpace(line[0])) continue;
                if (char.IsLower(line[0]))
                {
                    var tag = Tag.Match(line);
                    name = tag.Success ? tag.Groups[1].Value.Replace("$" + "{applicationId}", app) : "";
                    continue;
                }
                if (name.Length == 0) continue;
                var row = Source.Match(line.TrimEnd());
                if (!row.Success) continue;
                string origin = row.Groups[2].Value.Trim(':');
                if (origin.Length == 0)
                {
                    string path = row.Groups[3].Value.Replace('\\', '/');
                    var match = Regex.Match(path, @"(?:^|/)([\w.-]+)/src/([\w.-]+)/AndroidManifest\.xml");
                    origin = match.Success ? match.Groups[1].Value + "/" + match.Groups[2].Value : "unattributed manifest";
                }
                Record(mentioned, name, origin);
                if (row.Groups[1].Value != "REJECTED" && row.Groups[1].Value != "REMOVED")
                    Record(active, name, origin);
            }
            if (gradle != "")
                foreach (string line in Input.Text(gradle).Split('\n'))
                {
                    var match = Package.Match(line.Replace('\\', '/'));
                    if (match.Success) Record(packages, match.Groups[1].Value, match.Groups[2].Value);
                }
            if (tree == "") return;
            var stack = new List<string>();
            foreach (string line in Input.Text(tree).Split('\n'))
            {
                var m = Dependency.Match(line);
                if (!m.Success)
                {
                    if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '|') stack.Clear();
                    continue;
                }
                int depth = m.Groups[1].Length / 5;
                if (depth > stack.Count || depth > 64) continue;
                stack.RemoveRange(depth, stack.Count - depth);
                string key = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                stack.Add(key);
                var trail = stack.Take(depth).Where(s => !s.StartsWith(":", StringComparison.Ordinal)).ToArray();
                if (trail.Length > 0) Record(paths, key, string.Join(" > ", trail));
            }
        }

        public bool Covers(Manifest data)
        {
            return data.declarations.All(d => !d.Value.Any(x => x == "base" || x.StartsWith("base · ", StringComparison.Ordinal))
                || mentioned.ContainsKey(d.Key));
        }

        public string[] Owners(string permission, bool shipped)
        {
            return (shipped ? active : mentioned).TryGetValue(permission, out var values) ?
                values.ToArray() : Array.Empty<string>();
        }

        public string Describe(string owner)
        {
            var pieces = owner.Split(':');
            if (pieces.Length < 3) return owner;
            string key = pieces[0] + ":" + pieces[1];
            var routes = new SortedSet<string>(StringComparer.Ordinal);
            if (packages.TryGetValue(key, out var direct)) foreach (string d in direct) routes.Add(d);
            if (paths.TryGetValue(key, out var parents))
                foreach (string path in parents)
                {
                    var root = path.Split(' ')[0];
                    if (packages.TryGetValue(root, out var roots))
                        foreach (string p in roots) routes.Add(p + " > " + path);
                    else routes.Add(path);
                }
            return routes.Count == 0 ? owner : owner + "  via  " + string.Join(" or ", routes);
        }
    }
}
