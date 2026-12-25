using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Emredilek.PermissionTrace
{
    public static class Analyzer
    {
        public static Dictionary<string,string> Defaults(string root)
        {
            var folder = Input.FindGradle(root);
            string output = Input.Existing(folder, "launcher/build");
            string xml = Input.Latest(Input.Existing(output, "intermediates/bundle_manifest/release"), "AndroidManifest.xml");
            string aab = Input.Latest(Input.Existing(output, "outputs/bundle/release"), "*.aab");
            return new Dictionary<string,string> {
                ["input"] = aab == "" ? xml : aab,
                ["paired"] = aab == "" ? "" : xml,
                ["merger"] = Input.Existing(output, "outputs/logs/manifest-merger-release-report.txt"),
                ["gradle"] = Input.Existing(folder, "unityLibrary/build.gradle")
            };
        }

        static string Advice(string id)
        {
            switch (id)
            {
                case "com.google.android.gms.permission.AD_ID":
                    return "Check the advertising ID declaration against your SDK configuration.";
                case "android.permission.RECORD_AUDIO":
                case "android.permission.CAMERA":
                    return "Review the feature that needs this sensor and its runtime permission flow.";
                case "android.permission.READ_MEDIA_IMAGES":
                case "android.permission.READ_MEDIA_VIDEO":
                    return "Review the Play photo and video policy and whether a system picker is sufficient.";
                case "android.permission.ACCESS_BACKGROUND_LOCATION":
                    return "Review the background location use case and declaration.";
                case "android.permission.FOREGROUND_SERVICE":
                    return "Inspect the corresponding service and service types before changing a dependency.";
                case "android.permission.QUERY_ALL_PACKAGES":
                case "android.permission.MANAGE_EXTERNAL_STORAGE":
                case "android.permission.READ_CONTACTS":
                case "android.permission.USE_EXACT_ALARM":
                    return "Review the use case and applicable Play requirements before release.";
                default: return "";
            }
        }

        public static Report Run(IDictionary<string,string> opts)
        {
            string input = opts.Value("input"), log = opts.Value("merger"), pair = opts.Value("paired");
            var manifest = Manifest.Load(input);
            var report = new Report { subject = manifest.Package };
            var names = manifest.declarations;
            Origins info = null;
            bool bundle = input.EndsWith(".aab", StringComparison.OrdinalIgnoreCase);
            if (log != "")
            {
                bool paired = !bundle || (pair != "" && pair.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    && manifest.MatchesBase(Manifest.Load(pair)));
                if (paired)
                {
                    var candidates = new Origins(log, manifest.Package, opts.Value("tree"), opts.Value("gradle"));
                    if (candidates.Covers(manifest) && candidates.All.Any()) info = candidates;
                }
                if (info == null)
                    report.Add("review", "Attribution withheld",
                        "The matching bundle XML is missing, the base manifest differs or the merger log lacks coverage.",
                        "Select outputs from the same release. A bundle alone can only confirm declarations.");
            }
            if (info == null) report.notes.Add("Inventory only. No module attribution.");
            else report.notes.Add("Sources are evidence from the supplied base module log. Keep outputs from one build together.");
            report.notes.Add("A declaration does not prove runtime access or store compliance. No permissions were changed.");
            var previous = new Dictionary<string, Finding>();
            bool compare = opts.Value("baseline") != "";
            if (compare)
            {
                var snapshot = Report.Load(opts.Value("baseline"));
                if (snapshot.subject != report.subject)
                    throw new InvalidDataException("Select a baseline for the same application ID.");
                previous = snapshot.rows.Where(r => r.marks.Contains("present")).ToDictionary(r => r.title);
            }

            string without = opts.Value("without");
            int affected = 0;
            if (without != "" && info == null)
                throw new InvalidDataException("The what-if preview requires matched merger evidence.");
            int added = 0, shared = 0, changed = 0, removed = 0, excluded = 0;
            foreach (var pairEntry in names)
            {
                string id = pairEntry.Key;
                bool fromBase = pairEntry.Value.Any(v => v == "base" || v.StartsWith("base · ", StringComparison.Ordinal));
                string[] owners = fromBase && info != null ? info.Owners(id, true) : Array.Empty<string>();
                string action = Advice(id);
                string status = action == "" ? "info" : "review";
                string label = "Declared";
                var marks = new List<string> { "present" };
                marks.AddRange(pairEntry.Value.Select(v => "scope=" + v));
                marks.AddRange(owners.Select(o => "owner=" + o));
                if (owners.Length > 1) shared++;
                if (compare && !previous.TryGetValue(id, out _))
                {
                    ++added;
                    label = "Added";
                    status = "review";
                }
                else if (compare)
                {
                    var old = previous[id].marks;
                    bool scope = !old.Where(m => m.StartsWith("scope=")).SequenceEqual(marks.Where(m => m.StartsWith("scope=")));
                    bool origin = owners.Length > 0 && old.Any(m => m.StartsWith("owner=")) &&
                        !old.Where(m => m.StartsWith("owner=")).SequenceEqual(marks.Where(m => m.StartsWith("owner=")));
                    if (scope || origin)
                    {
                        ++changed;
                        label = scope && origin ? "Scope and sources changed" : scope ? "Scope changed" : "Sources changed";
                        status = "review";
                    }
                }
                var row = report.Add(status, id, label + " · " + string.Join(", ", pairEntry.Value) +
                    (owners.Length == 0 ? " · source unknown" : " · " + owners.Length + " source(s)"), action);
                row.marks = marks;
                if (info != null) row.sources.AddRange(owners.Select(info.Describe));
                if (without != "")
                {
                    var remaining = owners.Where(owner => owner != without &&
                        !owner.StartsWith(without + ":", StringComparison.Ordinal)).ToArray();
                    if (remaining.Length != owners.Length)
                    {
                        affected++;
                        row.marks.Add("preview");
                        row.detail += remaining.Length == 0 ? " · no other known source" :
                            " · still declared by " + remaining.Length + " other source(s)";
                        row.action = (remaining.Length == 0 ?
                            "Confirm with a new build. Removing a dependency can change the graph." :
                            "Remaining sources · " + string.Join(", ", remaining)) + " " + action;
                    }
                }
                if (compare && previous.TryGetValue(id, out var oldRow) && label != "Declared")
                    row.sources.Add("Previous · " + string.Join(", ", oldRow.marks.Skip(1)));
            }
            foreach (string old in previous.Keys.Where(k => !names.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal))
            {
                removed++;
                report.Add("info", old, "Removed since the baseline. Absent from this release.").marks.Add("removed");
            }
            if (info != null)
                foreach (var id in info.All.Where(n => !names.ContainsKey(n)))
                {
                    excluded++;
                    var r = report.Add("info", id, "Mentioned by the merger but absent from the final manifest.");
                    r.marks.Add("absent");
                    r.sources.AddRange(info.Owners(id, false).Select(owner => "Log mention · " + owner));
                }

            report.summary = names.Count + " permissions" +
                (info == null ? "" : " · " + shared + " shared · " + excluded + " absent") +
                (compare ? " · " + added + " added · " + changed + " changed · " + removed + " removed" : "");
            if (without != "")
            {
                report.notes.Insert(0, "Preview excluding " + without + " · " + affected +
                    " matching permission(s). No file or dependency was changed.");
                if (affected == 0) report.Add("review", "No matching source",
                    "Use an exact module name or group:artifact from the evidence list.");
            }
            report.rows = report.rows.OrderByDescending(r => r.marks.Contains("preview"))
                .ThenByDescending(r => r.status == "review").ToList();
            return report;
        }
    }
}
