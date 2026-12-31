using System.Text;
using CharacterArchive;
using CharacterArchive.Models;
using CharacterArchive.Services;

if (args.Contains("--probe")) { ArchiveProbe.Run(); return 0; }

var failures = new List<string>();
OptionalResourceTests.Run(failures);
CompletionTests.Run(failures);
ArchiveRegressionTests.Run(failures);

var projectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
var mainWindowSource = File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Windows", "MainWindow.cs"));
PlayTimeLogTests.Run(failures, File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Plugin.cs")));
var standardTabsSource = File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Windows", "StandardPluginTabs.cs"));
AssertEqual(1, CountOccurrences(mainWindowSource, "StandardPluginTabs.DrawStandardTrailingTabs("), "共通末尾タブ呼び出しは1回");
Assert(!mainWindowSource.Contains("ImGui.BeginTabItem(T(\"Settings\"", StringComparison.Ordinal), "Settingsを個別描画しない");
Assert(mainWindowSource.IndexOf("Character File Mapping", StringComparison.Ordinal) <
       mainWindowSource.IndexOf("StandardPluginTabs.DrawStandardTrailingTabs(", StringComparison.Ordinal), "固有タブの後に共通末尾タブを描画");
var settingsTabIndex = standardTabsSource.IndexOf("settingsLabel}###{settingsStableId}", StringComparison.Ordinal);
var commandsTabIndex = standardTabsSource.IndexOf("commandsLabel}###PluginCommandReference", StringComparison.Ordinal);
var languageTabIndex = standardTabsSource.IndexOf("languageSettingsLabel}###LanguageSettings", StringComparison.Ordinal);
var supportTabIndex = standardTabsSource.IndexOf("supportLabel}###Support", StringComparison.Ordinal);
var infoTabIndex = standardTabsSource.IndexOf("infoLabel}###DependencyInfo", StringComparison.Ordinal);
Assert(settingsTabIndex >= 0 && settingsTabIndex < commandsTabIndex && commandsTabIndex < infoTabIndex &&
       infoTabIndex < languageTabIndex && languageTabIndex < supportTabIndex,
    "共通末尾タブ順はSettings→Commands→Information→Language settings→Support");
Assert(mainWindowSource.Contains("commandsLabel: StandardPluginCommands.Title(LanguageCode)") &&
       mainWindowSource.Contains("drawCommands: () => commandsTab.Draw(LanguageCode)") &&
       mainWindowSource.Contains("drawInfo: () => dependencyInfo.Draw(Plugin.PluginInterface, LanguageCode)"),
    "コマンドと情報は選択中の言語で描画");
var registration = File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Plugin.cs"));
var archiveCommands = File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Windows", "ArchiveCommands.cs"));
Assert(CountOccurrences(registration, "CommandManager.AddHandler(") == 1 &&
       registration.Contains("CommandManager.AddHandler(ArchiveCommands.Toggle, toggleCommand)") &&
       registration.Contains("CommandManager.RemoveHandler(ArchiveCommands.Toggle)") &&
       registration.Contains("new CommandInfo((_, _) => mainWindow.Toggle())") &&
       archiveCommands.Contains("const string Toggle = \"/chararchive\"") &&
       CountOccurrences(archiveCommands, "new PluginCommand(") == 1 &&
       archiveCommands.Contains("new PluginCommand(Toggle, ToggleHelp)"),
    "唯一の登録・解除・コマンド行は引数なしの /chararchive で画面を開閉");

AssertEqual(DisplayLanguage.Japanese, LanguageResolver.Initialize(null, "Japanese", "en"), "ゲーム日本語優先");
AssertEqual(DisplayLanguage.German, LanguageResolver.Initialize(null, "de-DE", "ja"), "ゲームGerman優先");
AssertEqual(DisplayLanguage.French, LanguageResolver.Initialize(null, null, "fr-FR"), "Dalamud French fallback");
AssertEqual(DisplayLanguage.Korean, LanguageResolver.Initialize(null, null, "ko_KR"), "Dalamud Korean fallback");
AssertEqual(DisplayLanguage.SimplifiedChinese, LanguageResolver.Initialize(null, "zh-CN", "en"), "簡体字地域コード");
AssertEqual(DisplayLanguage.TraditionalChinese, LanguageResolver.Initialize(null, "zh-Hant", "en"), "繁体字明示コード");
AssertEqual(DisplayLanguage.English, LanguageResolver.Initialize(null, "zh", "unknown"), "曖昧zhはEnglish fallback");
AssertEqual(DisplayLanguage.English, LanguageResolver.Initialize(null, null, null), "検出不能はEnglish fallback");
AssertEqual(DisplayLanguage.English, LanguageResolver.Initialize(DisplayLanguage.English, "ja", "ja"), "保存済みEnglish維持");
AssertEqual(DisplayLanguage.Japanese, LanguageResolver.Initialize(DisplayLanguage.Japanese, "en", "en"), "保存済み日本語維持");
AssertEqual(DisplayLanguage.Korean, LanguageResolver.Initialize(DisplayLanguage.Korean, "en", "en"), "保存済み韓国語維持");
AssertEqual(DisplayLanguage.Japanese, LanguageResolver.Initialize((DisplayLanguage)0, "ja", "en"), "旧Auto値は再解決");
foreach (var savedLanguage in Enum.GetValues<DisplayLanguage>())
    AssertEqual(savedLanguage, LanguageResolver.Initialize(savedLanguage, "en", "ja"), $"保存済み言語維持:{savedLanguage}");
AssertEqual(1, (int)DisplayLanguage.English, "旧English enum番号維持");
AssertEqual(2, (int)DisplayLanguage.Japanese, "旧日本語enum番号維持");
AssertEqual(0, LocalizationCatalog.Validate().Count, "7言語リソースの空値・書式引数整合");
foreach (var source in new[] { mainWindowSource, File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Plugin.cs")),
    File.ReadAllText(Path.Combine(projectRoot, "CharacterArchive", "Services", "OverviewTextCache.cs")) })
{
    foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(source,
        "(?:\\bT|\\bF|[Ll]ocalizer\\.(?:Text|Format))\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
    {
        var key = System.Text.Json.JsonSerializer.Deserialize<string>("\"" + match.Groups[1].Value + "\"")!;
        foreach (var language in Enum.GetValues<ResolvedLanguage>())
            Assert(LocalizationCatalog.TryGet(key, language, out var value) && !string.IsNullOrWhiteSpace(value),
                $"UIの翻訳キー網羅:{language}:{key}");
    }
}

AssertEqual("FFXIV_CHR0123456789ABCDEF", CharacterFileLocator.GetFolderName(0x0123456789ABCDEF),
    "設定フォルダ名");

var profileHtml = """
    <meta property="og:image" content="https://lds-img.finalfantasyxiv.com/h/site.png">
    <div class="frame__chara__face">
      <img src="https://img2.finalfantasyxiv.com/f/character-face-fc0.jpg?123" width="40" height="40">
    </div>
    """;
AssertEqual(
    "https://img2.finalfantasyxiv.com/f/character-face-fc0.jpg?123",
    LodestoneLookupService.ExtractProfileImageUrl(profileHtml) ?? string.Empty,
    "Lodestone顔画像をOG画像より優先");

AssertEqual("12日 3時間 45分", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.GameStyle), "ptime元表示");
AssertEqual("12d 3h 45m", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.GameStyle, ResolvedLanguage.English), "ptime英語表示");
AssertEqual("12 T 3 Std. 45 Min.", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.GameStyle, ResolvedLanguage.German), "ptimeドイツ語表示");
AssertEqual("12일 3시간 45분", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.GameStyle, ResolvedLanguage.Korean), "ptime韓国語表示");
AssertEqual("12天 3小时 45分钟", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.GameStyle, ResolvedLanguage.SimplifiedChinese), "ptime簡体字表示");
AssertEqual("00291:45:00", PlayTimeFormatter.Format(17_505, PlayTimeDisplayMode.TotalHours), "ptime時間表示");
AssertEqual("未取得", PlayTimeFormatter.Format(null, PlayTimeDisplayMode.TotalHours), "ptime未取得");

var testDirectory = Path.Combine(Path.GetTempPath(), "CharacterArchiveTests", Guid.NewGuid().ToString("N"));
try
{
    var output = CsvExporter.Export([
        new CharacterRecord
        {
            CharacterName = "Example, \"Character\"",
            HomeWorld = "ExampleWorld",
            LodestoneId = "TEST-ID",
            ConfigFolderName = "FFXIV_CHR0123456789ABCDEF",
        },
    ], testDirectory);

    var bytes = File.ReadAllBytes(output);
    Assert(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "CSVがUTF-8 BOM付き");
    var csv = File.ReadAllText(output, Encoding.UTF8);
    Assert(csv.StartsWith("キャラクター名,サーバー名,ロドストID,設定ファイル名", StringComparison.Ordinal), "CSV列順");
    Assert(csv.Contains("\"Example, \"\"Character\"\"\"", StringComparison.Ordinal), "CSVエスケープ");

    var chosenPath = Path.Combine(testDirectory, "任意の場所", "mapping.csv");
    CsvExporter.ExportToPath([], chosenPath);
    Assert(File.Exists(chosenPath), "任意パスへのCSV出力");

    foreach (var language in Enum.GetValues<ResolvedLanguage>())
    {
        var localizedPath = Path.Combine(testDirectory, $"schema-{language}.csv");
        CsvExporter.ExportToPath([], localizedPath, language);
        Assert(File.ReadAllText(localizedPath, Encoding.UTF8)
            .StartsWith("キャラクター名,サーバー名,ロドストID,設定ファイル名", StringComparison.Ordinal),
            $"CSVスキーマは言語非依存:{language}");
    }
}
finally
{
    if (Directory.Exists(testDirectory))
        Directory.Delete(testDirectory, recursive: true);
}

await PersistenceTests.Run(failures);
await ReviewTests.Run(failures);

if (failures.Count > 0)
{
    foreach (var failure in failures)
        Console.Error.WriteLine($"FAIL: {failure}");
    return 1;
}

Console.WriteLine("All CharacterArchive core tests passed.");
return 0;

void Assert(bool condition, string name)
{
    if (!condition)
        failures.Add(name);
}

void AssertEqual<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        failures.Add($"{name}: expected={expected}, actual={actual}");
}

int CountOccurrences(string text, string value)
{
    var count = 0;
    var offset = 0;
    while ((offset = text.IndexOf(value, offset, StringComparison.Ordinal)) >= 0)
    {
        count++;
        offset += value.Length;
    }
    return count;
}
