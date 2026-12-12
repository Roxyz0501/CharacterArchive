using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using CharacterArchive;
using CharacterArchive.Models;
using CharacterArchive.Services;

internal static class ArchiveProbe
{
    public static CharacterRecord Sample(int i) => new()
    {
        ContentId = (ulong)i, CharacterName = $"Synthetic {i:D3}", HomeWorld = $"Demo{i % 5}",
        HomeWorldId = 1, CurrentClassJobId = 20, ClassJob = "Job 20", Level = 90,
        Jobs = Enumerable.Range(1, 42).Select(j => new JobLevelRecord { RowId = (uint)j, Name = $"Job {j}", Level = 90 }).ToList(),
        ConfigFolderName = $"Folder{i}", LodestoneId = i.ToString(), PlayTimeMinutes = 18000u + (uint)i,
        FirstSeenAt = DateTime.UnixEpoch, LastSeenAt = DateTime.UnixEpoch.AddMinutes(i),
        MainScenario = new(65537, "Example", "Chapter", MainScenarioStatus.InProgress, 1, DateTime.UnixEpoch)
        {
            ExpansionProgress = new(5, "Story", new(33, 50), null)
            { AllCampaigns = new(900, 1000), Patch = "7.1", PatchProgress = new(3, 7) },
        },
    };

    public static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ja-JP");
        var config = new Configuration { Characters = Enumerable.Range(1, 64).Select(Sample).ToList(), DisplayLanguage = DisplayLanguage.Japanese };
        var dirty = 0;
        var repo = new CharacterRepository(() => dirty++, config);
        var capture = Sample(32);
        var localizer = new LocalizationService(config);
        var rows = repo.Snapshot().ToArray();
        var sum = 0;
        Measure("capture", 3000, () => { capture.LastSeenAt = capture.LastSeenAt.AddSeconds(1); repo.Capture(capture, false); });
        Measure("same-msq", 10000, () => repo.SetMainScenario(32, capture.MainScenario!));
        uint minutes = 100;
        Measure("one-change + view", 300, () => { repo.SetPlayTime(32, ++minutes); sum += repo.DisplaySnapshot().Length; });
        Measure("settings + view", 300, () =>
        {
            var rev = repo.CharacterRevision;
            config.HideCompletedMainScenario = !config.HideCompletedMainScenario;
            repo.SaveSettings();
            if (rev != repo.CharacterRevision) sum += repo.DisplaySnapshot().Length;
        });
        var text = new OverviewTextCache(localizer);
        Measure("overview text", 500, () =>
        {
            foreach (var r in rows)
            {
                var t = text.Get(r, config.PlayTimeDisplayMode);
                sum += t.Switch.Length + t.Level.Length + t.PlayTime.Length + t.Scenario.Length + t.Total.Length +
                    t.Overall.Length + t.Patch.Length + t.LastSeen.Length;
            }
        });
        var before = dirty;
        Measure("same-lookup", 5000, () => repo.SetLodestoneDataIfUnchanged(32, "32", "32", null, null));
        Console.WriteLine($"Repeated lookup dirty marks (including warmup): {dirty - before}");
        var path = Path.Combine(Path.GetTempPath(), $"archive-{Guid.NewGuid():N}.csv");
        try
        {
            Measure("export + flush", 8, () => CsvExporter.ExportMapping(repo, path));
            var bytes = File.ReadAllBytes(path);
            Console.WriteLine($"CSV bytes={bytes.Length} SHA256={Convert.ToHexString(SHA256.HashData(bytes))}");
        }
        finally { File.Delete(path); }
        GC.KeepAlive(sum);
    }

    private static void Measure(string name, int iterations, Action run)
    {
        for (int i = 0; i < Math.Min(100, iterations); i++) run();
        var times = new double[5];
        var sizes = new long[5];
        for (int n = 0; n < times.Length; n++)
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++) run();
            times[n] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
            sizes[n] = (GC.GetAllocatedBytesForCurrentThread() - bytes) / iterations;
        }
        Array.Sort(times);
        Array.Sort(sizes);
        Console.WriteLine($"{name}: {iterations} x 5; {times[2]:F3} us/op; {sizes[2]} B/op");
    }
}
