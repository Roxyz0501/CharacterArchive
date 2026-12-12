using System.Text;
using CharacterArchive.Models;

namespace CharacterArchive.Services;

internal readonly record struct MappingRow(string Name, string World, string? Lodestone, string Folder, DateTime Seen)
{
    public MappingRow(CharacterRecord record) : this(record.CharacterName, record.HomeWorld,
        record.LodestoneId, record.ConfigFolderName, record.LastSeenAt) { }
}

public static class CsvExporter
{
    public static string Export(
        IEnumerable<CharacterRecord> records,
        string outputDirectory,
        ResolvedLanguage language = ResolvedLanguage.Japanese)
    {
        var path = Path.Combine(outputDirectory, $"character_file_mapping_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.csv");

        ExportToPath(records, path, language);
        return path;
    }

    public static void ExportToPath(
        IEnumerable<CharacterRecord> records,
        string path,
        ResolvedLanguage language = ResolvedLanguage.Japanese)
        => Write(records.Select(static record => new MappingRow(record)), path, false);

    internal static void ExportMapping(CharacterRepository repository, string path)
        => Write(repository.MappingSnapshot(), path, true);

    private static void Write(IEnumerable<MappingRow> records, string path, bool newestFirstOnTies)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        // This is an exported data schema, not UI text. Keep it stable across UI languages.
        const string header = "キャラクター名,サーバー名,ロドストID,設定ファイル名";
        var rows = records.OrderBy(r => r.World, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase);
        // The old UI passed a LastSeenAt-descending snapshot to a stable CSV sort.
        if (newestFirstOnTies) rows = rows.ThenByDescending(r => r.Seen);

        var temporary = Path.GetFullPath(path) + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true))
                {
                    writer.WriteLine(header);
                    foreach (var row in rows)
                    {
                        Field(writer, row.Name);
                        writer.Write(',');
                        Field(writer, row.World);
                        writer.Write(',');
                        Field(writer, row.Lodestone ?? string.Empty);
                        writer.Write(',');
                        Field(writer, row.Folder);
                        writer.WriteLine();
                    }
                }
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Field(StreamWriter writer, string value)
    {
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\""));
        writer.Write('"');
    }
}
