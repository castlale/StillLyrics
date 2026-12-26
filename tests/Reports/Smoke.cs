using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // Supply a fixture directory as argument 2 for an isolated run.
    internal static class Smoke
    {
        private static string Batch(ReportAnalysis snapshot)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 24 * 1024 * 1024 };
            var catalog = json.Deserialize<Dictionary<string, object>>(snapshot.Catalog());
            var reports = new Dictionary<string, object>();
            foreach (var kind in new[] { "month", "quarter", "year" })
            {
                var keys = (System.Collections.IList)catalog[kind];
                if (keys.Count == 0) continue;
                var key = (string)keys[0];
                reports[key] = json.DeserializeObject(snapshot.Report(key));
            }
            return json.Serialize(new { catalog, reports });
        }

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length > 2) throw new ArgumentException();
                var folder = args.Length < 2 ? ReportWindow.HistoryDirectory : Path.GetFullPath(args[1]);
                if (args.Length == 2 && !Directory.Exists(folder)) throw new DirectoryNotFoundException();
                var snapshot = ReportWindow.ReadSnapshot(folder);
                var query = args.Length == 0 ? "catalog" : args[0];
                Console.WriteLine(query == "catalog" ? snapshot.Catalog() : query == "batch" ? Batch(snapshot) : snapshot.Report(query));
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("Report unavailable (" + e.GetType().Name + "). Usage: Smoke.exe [catalog|key|batch] [history-directory]");
                return 1;
            }
        }
    }
}
