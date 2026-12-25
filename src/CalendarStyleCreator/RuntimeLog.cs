using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.CalendarStyleCreator;

/// <summary>
/// 実行中の診断（進行と警告）の出力先。どちらも stderr へ出す。コンソール出力は英語・ASCII で、例外の詳細や資格情報は出さない。
/// 警告と削除したスタイルは、<c>--json</c> の結果に入れるために控える。
/// </summary>
public sealed class RuntimeLog(CliOutput output)
{
    private readonly List<CliIssue> warnings = [];
    private readonly List<string> deletedStyles = [];

    /// <summary>コンソールへ出すもの（取得元・配置先を単体で使うときの既定）。</summary>
    public static RuntimeLog ForConsole() => new(CliOutput.ForConsole());

    public IReadOnlyList<CliIssue> Warnings => warnings;

    public IReadOnlyList<string> DeletedStyles => deletedStyles;

    public void Progress(string message) => output.Progress(message);

    public void Deleted(string styleName, string message)
    {
        if (!deletedStyles.Contains(styleName))
        {
            deletedStyles.Add(styleName);
        }

        output.Progress(message);
    }

    public void Warn(string code, string message)
    {
        output.Warn(message);
        warnings.Add(new CliIssue(code, CliOutput.ToAscii(message)));
    }
}
