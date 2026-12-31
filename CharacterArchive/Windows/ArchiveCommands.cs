using Roxyz0501.Dalamud.CommonUi;

namespace CharacterArchive.Windows;

internal static class ArchiveCommands
{
    internal const string Toggle = "/chararchive";
    internal static readonly InfoText ToggleHelp = new(
        "Open or close the Character Archive window.",
        "Character Archiveのメイン画面を開閉します。",
        "Öffnet oder schließt das Fenster von Character Archive.",
        "Ouvre ou ferme la fenêtre de Character Archive.",
        "Character Archive 창을 열거나 닫습니다.",
        "打开或关闭 Character Archive 窗口。",
        "開啟或關閉 Character Archive 視窗。");

    internal static StandardPluginCommands CreateTab() => new(new PluginCommand(Toggle, ToggleHelp));
}
