using CharacterArchive;
using CharacterArchive.Models;
using CharacterArchive.Services;

internal static class ArchiveRegressionTests
{
    public static void Run(List<string> failures)
    {
        int checks = 0, dirty = 0;
        void Check(bool ok, string label) { checks++; if (!ok) failures.Add(label); }
        var config = new Configuration { DisplayLanguage = DisplayLanguage.Japanese };
        var repo = new CharacterRepository(() => dirty++, config);
        var cache = new OverviewTextCache(new LocalizationService(config));
        var input = ArchiveProbe.Sample(1);
        input.Jobs.Reverse();
        input.LodestoneId = null;
        var request = repo.Capture(input, true)!;
        Check(request is { ContentId: 1, LodestoneId: null }, "lookup receives missing-ID target");
        request.CharacterName = "Changed";
        request.Jobs[0].Level = 1;
        input.Jobs[0].Level = 2;
        Check(repo.Snapshot()[0].Jobs[0].Level == 90 && repo.Snapshot()[0].CharacterName != "Changed",
            "capture input, lookup target and saved jobs do not alias");
        Check(repo.Capture(ArchiveProbe.Sample(2), true) is null, "known ID skips auto lookup");
        var first = repo.DisplaySnapshot();
        Check(first[0].ContentId == 2 && first[1].Jobs[0].RowId == 1 && repo.Snapshot()[1].Jobs[0].RowId == 42,
            "display order independent of persisted job order");
        var old = first[1];
        var label = cache.Get(old, PlayTimeDisplayMode.GameStyle);
        Check(label.Scenario == "受注中: Example" && label.Patch == "7.1 · 42.8%" && label.Total == "90.0%" &&
            label.Overall == "66.0%" && label.Switch.EndsWith("##relog1"), "overview preserves values and interaction IDs");
        var rev = repo.CharacterRevision;
        config.HiddenCharacterIds.Add(1);
        repo.SaveSettings();
        Check(repo.CharacterRevision == rev && ReferenceEquals(label, cache.Get(old, PlayTimeDisplayMode.GameStyle)),
            "settings mark dirty without recreating unchanged characters");
        Check(cache.Get(old, PlayTimeDisplayMode.TotalHours).PlayTime == "00300:01:00", "mode change invalidates labels");
        foreach (var language in Enum.GetValues<DisplayLanguage>())
        {
            config.DisplayLanguage = language;
            var localizer = new LocalizationService(config);
            var row = cache.Get(old, PlayTimeDisplayMode.GameStyle);
            Check(row.Scenario == localizer.Text("In progress", "受注中") + ": Example" &&
                row.PlayTime == PlayTimeFormatter.Format(old.PlayTimeMinutes, PlayTimeDisplayMode.GameStyle, localizer.Current)
                && row.Switch == localizer.Text("Switch", "切替") + "##relog1", "language switch " + language);
        }
        repo.SetPlayTime(1, 777);
        var changed = repo.DisplaySnapshot();
        Check(ReferenceEquals(first[0], changed[0]) && !ReferenceEquals(old, changed[1]) &&
            old.PlayTimeMinutes != 777 && cache.Get(changed[1], PlayTimeDisplayMode.TotalHours).PlayTime == "00012:57:00",
            "single-row refresh and old frame isolation");
        var capture = ArchiveProbe.Sample(1);
        capture.LastSeenAt = DateTime.UnixEpoch.AddDays(1);
        capture.Jobs[0].Name = "Renamed";
        capture.Jobs[0].Abbreviation = "R";
        capture.Jobs[0].Level++;
        Check(repo.Capture(capture, false) is null, "non-lookup capture needs no return copy");
        var top = repo.DisplaySnapshot()[0];
        Check(top.ContentId == 1 && top.PlayTimeMinutes == 777 && top.LastSeenAt == capture.LastSeenAt &&
            top.Jobs[0] is { Name: "Renamed", Abbreviation: "R", Level: 91 }, "reordered and updated jobs; last seen moves to top");
        try { repo.Capture(ArchiveProbe.Sample(1), false); Check(false, "regression accepted"); }
        catch (InvalidDataException) { Check(ReferenceEquals(top, repo.DisplaySnapshot()[0]), "regression cannot evict valid row"); }
        repo.SetLodestoneData(1, "abc", "url", "path");
        var same = dirty;
        Check(repo.SetLodestoneDataIfUnchanged(1, "abc", "abc", "url", "path") &&
            repo.SetLodestoneDataIfUnchanged(1, "abc", "abc", null, null) && dirty == same, "idempotent image update");
        Check(repo.SetLodestoneDataIfUnchanged(1, "abc", "abc", "other", "path") &&
            dirty == same + 1 && repo.DisplaySnapshot()[0].ProfileImageUrl == "other", "changed URL is not suppressed");
        repo.SetLodestoneId(1, "edited");
        Check(!repo.SetLodestoneDataIfUnchanged(1, "abc", "abc", "url", "path") &&
            repo.DisplaySnapshot()[0].LodestoneId == "edited", "stale lookup rejected");
        var msq = top.MainScenario!;
        repo.SetMainScenario(1, msq with { Sequence = 4 });
        Check(repo.DisplaySnapshot()[0].MainScenario!.Sequence == 4, "sequence invalidates snapshot");
        var a = ArchiveProbe.Sample(10);
        var b = ArchiveProbe.Sample(11);
        var c = ArchiveProbe.Sample(12);
        a.CharacterName = b.CharacterName = c.CharacterName = "Case, \"One\"\r\nNext";
        a.HomeWorld = "world";
        b.HomeWorld = c.HomeWorld = "WORLD";
        b.LastSeenAt = c.LastSeenAt;
        c.LodestoneId = null;
        config = new Configuration { Characters = [a, b, c], HiddenCharacterIds = [11] };
        repo = new CharacterRepository(() => dirty++, config);
        var baseline = dirty;
        var path = Path.Combine(Path.GetTempPath(), $"archive-test-{Guid.NewGuid():N}.csv");
        try
        {
            CsvExporter.ExportMapping(repo, path);
            var bytes = File.ReadAllBytes(path);
            CsvExporter.ExportToPath(repo.Snapshot(), path);
            var output = File.ReadAllText(path);
            Check(bytes.SequenceEqual(File.ReadAllBytes(path)) && output.IndexOf("Folder11") < output.IndexOf("Folder12") &&
                output.IndexOf("Folder12") < output.IndexOf("Folder10") && output.Contains("\"Case, \"\"One\"\"\r\nNext\"") &&
                output.Contains("\"\",\"Folder12\""), "stable newest-first ties, hidden rows, quotes, newline and null ID");
            repo.SetLodestoneId(12, "latest");
            CsvExporter.ExportMapping(repo, path);
            Check(File.ReadAllText(path).Contains("\"latest\",\"Folder12\"") && dirty == baseline + 1,
                "CSV reads latest committed edit and never dirties configuration");
        }
        finally { File.Delete(path); }
        Console.WriteLine($"Archive optimization checks: {checks}");
    }
}
