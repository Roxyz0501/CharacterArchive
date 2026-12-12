using CharacterArchive.Models;

namespace CharacterArchive.Services;

public sealed class CharacterRepository
{
    private readonly object syncRoot = new();
    private readonly Action markDirty;
    private readonly Configuration configuration;
    public long Revision { get; private set; }
    internal long CharacterRevision { get; private set; }
    // Read-only UI snapshots, at most one per archived character. Never expose these
    // through Snapshot() or return a mutable configuration record to the UI.
    private readonly Dictionary<ulong, CharacterRecord> displayRows = [];

    public CharacterRepository(Action markDirty, Configuration configuration)
    {
        this.markDirty = markDirty;
        this.configuration = configuration;
    }

    public IReadOnlyList<CharacterRecord> Snapshot()
    {
        lock (syncRoot)
        {
            return configuration.Characters
                .Select(Clone)
                .OrderByDescending(record => record.LastSeenAt)
                .ToArray();
        }
    }

    internal CharacterRecord[] DisplaySnapshot()
    {
        lock (syncRoot)
        {
            var rows = new CharacterRecord[configuration.Characters.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                var source = configuration.Characters[i];
                if (!displayRows.TryGetValue(source.ContentId, out var row))
                {
                    row = Clone(source);
                    row.Jobs.Sort(static (a, b) => a.RowId.CompareTo(b.RowId));
                    displayRows[source.ContentId] = row;
                }
                rows[i] = row;
            }
            return rows.OrderByDescending(r => r.LastSeenAt).ToArray();
        }
    }

    internal MappingRow[] MappingSnapshot()
    {
        lock (syncRoot)
            return configuration.Characters.Select(static c => new MappingRow(c)).ToArray();
    }

    public CharacterRecord Upsert(CharacterRecord captured) => Store(captured, true)!;

    internal CharacterRecord? Capture(CharacterRecord captured, bool lookup)
        => Store(captured, false, lookup);

    private CharacterRecord? Store(CharacterRecord captured, bool returnCopy, bool lookup = false)
    {
        lock (syncRoot)
        {
            var existing = Find(captured.ContentId);
            if (!IsComplete(captured) || (existing is not null && HasRegression(existing.Jobs, captured.Jobs)))
                throw new InvalidDataException("Character/job data is incomplete; the previous record was preserved.");
            if (existing is null)
            {
                existing = Clone(captured);
                configuration.Characters.Add(existing);
            }
            else
            {
                var lodestoneId = existing.LodestoneId;
                var profileImageUrl = existing.ProfileImageUrl;
                var profileImagePath = existing.ProfileImagePath;
                var profileImageIsFace = existing.ProfileImageIsFace;
                var playTimeMinutes = existing.PlayTimeMinutes;
                var playTimeUpdatedAt = existing.PlayTimeUpdatedAt;
                var firstSeen = existing.FirstSeenAt;
                var mainScenario = existing.MainScenario;
                // Optional fields can temporarily be unavailable. Do not erase previously known values.
                if (string.IsNullOrWhiteSpace(captured.Race)) captured.Race = existing.Race;
                if (string.IsNullOrWhiteSpace(captured.Tribe)) captured.Tribe = existing.Tribe;
                if (string.IsNullOrWhiteSpace(captured.GuardianDeity)) captured.GuardianDeity = existing.GuardianDeity;
                if (string.IsNullOrWhiteSpace(captured.StartTown)) captured.StartTown = existing.StartTown;
                if (string.IsNullOrWhiteSpace(captured.CurrentWorld))
                {
                    captured.CurrentWorld = existing.CurrentWorld;
                    captured.CurrentWorldId = existing.CurrentWorldId;
                }
                Copy(captured, existing, reuseJobs: SameJobs(existing.Jobs, captured.Jobs));
                existing.LodestoneId = lodestoneId;
                existing.ProfileImageUrl = profileImageUrl;
                existing.ProfileImagePath = profileImagePath;
                existing.ProfileImageIsFace = profileImageIsFace;
                existing.PlayTimeMinutes = playTimeMinutes;
                existing.PlayTimeUpdatedAt = playTimeUpdatedAt;
                existing.FirstSeenAt = firstSeen;
                existing.MainScenario = mainScenario;
            }

            SaveUnsafe(existing.ContentId);
            return returnCopy || (lookup && string.IsNullOrWhiteSpace(existing.LodestoneId)) ? Clone(existing) : null;
        }
    }

    private CharacterRecord? Find(ulong id)
    {
        foreach (var row in configuration.Characters)
            if (row.ContentId == id) return row;
        return null;
    }

    private static bool HasRegression(List<JobLevelRecord> old, List<JobLevelRecord> next)
    {
        for (var i = 0; i < old.Count; i++)
        {
            var prior = old[i];
            if (prior.Level <= 0) continue;
            if (i < next.Count && prior.RowId == next[i].RowId && next[i].Level >= prior.Level) continue;
            // Legacy records need not have the same row order as the current sheet.
            bool found = false;
            foreach (var job in next)
                if (job.RowId == prior.RowId && job.Level >= prior.Level) { found = true; break; }
            if (!found) return true;
        }
        return false;
    }

    private static bool SameJobs(List<JobLevelRecord> old, List<JobLevelRecord> next)
    {
        if (old.Count != next.Count) return false;
        for (int i = 0; i < old.Count; i++)
            if (old[i].RowId != next[i].RowId || old[i].Level != next[i].Level ||
                old[i].Name != next[i].Name || old[i].Abbreviation != next[i].Abbreviation) return false;
        return true;
    }

    public bool SetPlayTime(ulong contentId, uint totalMinutes)
    {
        lock (syncRoot)
        {
            var record = Find(contentId);
            if (record is null)
                return false;

            if (record.PlayTimeMinutes == totalMinutes) return true;

            record.PlayTimeMinutes = totalMinutes;
            record.PlayTimeUpdatedAt = DateTime.Now;
            SaveUnsafe(contentId);
            return true;
        }
    }

    public void SetLodestoneId(ulong contentId, string? lodestoneId)
    {
        lock (syncRoot)
        {
            var record = Find(contentId);
            if (record is null)
                return;

            var next = string.IsNullOrWhiteSpace(lodestoneId) ? null : lodestoneId.Trim();
            if (record.LodestoneId == next) return;
            record.LodestoneId = next;
            record.ProfileImageUrl = record.ProfileImagePath = null;
            record.ProfileImageIsFace = false;
            SaveUnsafe(contentId);
        }
    }

    public void SetLodestoneData(ulong contentId, string lodestoneId, string? imageUrl, string? imagePath)
        => SetLodestoneDataIfUnchanged(contentId, null, lodestoneId, imageUrl, imagePath, false);

    public bool SetLodestoneDataIfUnchanged(ulong contentId, string? expectedId, string lodestoneId,
        string? imageUrl, string? imagePath, bool compare = true)
    {
        lock (syncRoot)
        {
            var record = Find(contentId);
            if (record is null || (compare && record.LodestoneId != expectedId))
                return false;

            if (record.LodestoneId == lodestoneId && (string.IsNullOrWhiteSpace(imagePath) ||
                (record.ProfileImageIsFace && record.ProfileImagePath == imagePath && record.ProfileImageUrl == imageUrl)))
                return true;

            if (record.LodestoneId != lodestoneId)
            {
                record.ProfileImageUrl = record.ProfileImagePath = null;
                record.ProfileImageIsFace = false;
            }
            record.LodestoneId = lodestoneId;
            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                record.ProfileImageUrl = imageUrl;
                record.ProfileImagePath = imagePath;
                record.ProfileImageIsFace = true;
            }
            SaveUnsafe(contentId);
            return true;
        }
    }

    public void SetMainScenario(ulong contentId, MainScenarioProgress progress)
    {
        lock (syncRoot)
        {
            var record = Find(contentId);
            if (record is null || MainScenarioResolver.SameObservation(record.MainScenario, progress)) return;
            record.MainScenario = progress;
            SaveUnsafe(contentId);
        }
    }

    public void SaveSettings()
    {
        lock (syncRoot)
            SaveUnsafe();
    }

    // Callers apply settings immediately. The shared checkpoint owns disk persistence.
    private void SaveUnsafe(ulong? changedCharacter = null)
    {
        if (changedCharacter is { } id)
        {
            displayRows.Remove(id);
            CharacterRevision++;
        }
        Revision++;
        markDirty();
    }

    public static bool IsComplete(CharacterRecord record)
    {
        if (record.ContentId == 0 || string.IsNullOrWhiteSpace(record.CharacterName) ||
            string.IsNullOrWhiteSpace(record.HomeWorld) || record.HomeWorldId == 0 ||
            record.CurrentClassJobId == 0 || record.Level <= 0 || string.IsNullOrWhiteSpace(record.ClassJob))
            return false;
        foreach (var job in record.Jobs)
            if (job.RowId == record.CurrentClassJobId && job.Level >= record.Level) return true;
        return false;
    }

    private static CharacterRecord Clone(CharacterRecord source)
    {
        var clone = new CharacterRecord();
        Copy(source, clone);
        return clone;
    }

    private static void Copy(CharacterRecord source, CharacterRecord destination, bool reuseJobs = false)
    {
        destination.ContentId = source.ContentId;
        destination.CharacterName = source.CharacterName;
        destination.HomeWorld = source.HomeWorld;
        destination.HomeWorldId = source.HomeWorldId;
        destination.CurrentWorld = source.CurrentWorld;
        destination.CurrentWorldId = source.CurrentWorldId;
        destination.LodestoneId = source.LodestoneId;
        destination.ProfileImageUrl = source.ProfileImageUrl;
        destination.ProfileImagePath = source.ProfileImagePath;
        destination.ProfileImageIsFace = source.ProfileImageIsFace;
        destination.ConfigFolderName = source.ConfigFolderName;
        destination.ConfigFolderPath = source.ConfigFolderPath;
        destination.ConfigFolderExists = source.ConfigFolderExists;
        destination.Race = source.Race;
        destination.Tribe = source.Tribe;
        destination.Sex = source.Sex;
        destination.ClassJob = source.ClassJob;
        destination.CurrentClassJobId = source.CurrentClassJobId;
        destination.Level = source.Level;
        if (!reuseJobs) destination.Jobs = source.Jobs.Select(job => new JobLevelRecord
        {
            RowId = job.RowId,
            Name = job.Name,
            Abbreviation = job.Abbreviation,
            Level = job.Level,
        }).ToList();
        destination.GrandCompany = source.GrandCompany;
        destination.GuardianDeity = source.GuardianDeity;
        destination.StartTown = source.StartTown;
        destination.PlayTimeMinutes = source.PlayTimeMinutes;
        destination.PlayTimeUpdatedAt = source.PlayTimeUpdatedAt;
        destination.MainScenario = source.MainScenario;
        destination.FirstSeenAt = source.FirstSeenAt;
        destination.LastSeenAt = source.LastSeenAt;
    }
}
