using System.Globalization;
using CharacterArchive.Models;

namespace CharacterArchive.Services;

// DisplaySnapshot replaces the detached record object on every character mutation.
// Keep only the most recent formatting per character, never game/texture handles.
internal sealed class OverviewTextCache(LocalizationService localizer)
{
    internal sealed record Row(CharacterRecord Source, ResolvedLanguage Language, PlayTimeDisplayMode Mode,
        CultureInfo Culture, string Switch, string Level, string PlayTime, string Scenario, string Expansion,
        string Total, string Overall, string Patch, string LastSeen);

    private readonly Dictionary<ulong, Row> rows = [];

    public Row Get(CharacterRecord record, PlayTimeDisplayMode mode)
    {
        var language = localizer.Current;
        var culture = CultureInfo.CurrentCulture;
        if (rows.TryGetValue(record.ContentId, out var row) && ReferenceEquals(row.Source, record) &&
            row.Language == language && row.Mode == mode && ReferenceEquals(row.Culture, culture))
            return row;

        var expansion = record.MainScenario?.ExpansionProgress;
        return rows[record.ContentId] = new Row(record, language, mode, culture,
            $"{localizer.Text("Switch", "切替")}##relog{record.ContentId}", record.Level.ToString(),
            PlayTimeFormatter.Format(record.PlayTimeMinutes, mode, language), Summary(record.MainScenario),
            expansion?.Name ?? Missing, Completion(expansion?.AllCampaigns), Completion(expansion?.Overall),
            Patch(expansion), record.LastSeenAt.ToString("yyyy/MM/dd HH:mm:ss"));
    }

    private string Missing => localizer.Text("Not acquired", "未取得");

    public string Summary(MainScenarioProgress? progress) => progress is null
        ? Missing : $"{State(progress.Status)}: {progress.QuestName}";

    public string State(MainScenarioStatus status) => status switch
    {
        MainScenarioStatus.InProgress => localizer.Text("In progress", "受注中"),
        MainScenarioStatus.Available => localizer.Text("Not accepted", "未受注"),
        MainScenarioStatus.LastCompleted => localizer.Text("Last completed", "直前にクリア"),
        MainScenarioStatus.UpToDate => localizer.Text("Latest available story completed", "現在の最終クエストまで完了"),
        _ => Missing,
    };

    public string Patch(MainScenarioExpansion? scope, bool counts = false) =>
        scope?.Patch is { } patch ? $"{patch} · {Completion(scope.PatchProgress, counts)}" : Missing;

    public string Completion(QuestCompletion? progress, bool includeCounts = false)
    {
        if (progress is null) return Missing;
        var percent = progress.Percent.ToString("0.0", CultureInfo.InvariantCulture);
        return includeCounts && !progress.MilestoneOnly ? $"{percent}% ({progress.Completed}/{progress.Total})" : $"{percent}%";
    }
}
