using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.CalendarStyleCreator;

/// <summary>
/// 製品群で共通の書式（<c>--名前</c>・<c>-名前</c>・<c>名前=値</c> など）と補完を、<see cref="Options"/> の前段に足す。
/// 今の書式（<c>/名前 値</c>）で受け付ける引数は、そのまま渡る。
/// </summary>
public static class CommonSyntax
{
    private const string ToolName = "VehicleVision.PleasanterTools.CalendarStyleCreator";

    // /p は長い名前が未定なので、解析の中だけの名前を置く（利用者の指定と補完には出さない）
    private const string HiddenPrefix = "opt-";

    /// <summary>引数を、<see cref="Options.Parse"/> が受け付ける形にする。</summary>
    public static string[] Normalize(string[] args)
    {
        // 解析の中だけの名前を利用者が指定したときは、何もしない（今の誤りにする）
        if (args.Any(a => a.Contains(HiddenPrefix, StringComparison.OrdinalIgnoreCase)))
        {
            return args;
        }

        return CliCompat.Normalize(
            Tool("0", completion: false),
            args,
            Accepts,
            option => "/" + (option.ShortName ?? option.Name),
            ["help"],
            ["--version"]);
    }

    /// <summary><c>completion</c> コマンドの指定か。</summary>
    public static bool IsCompletion(string[] args) => CliCompat.IsCompletion(args);

    /// <summary>シェル補完のスクリプトを出し、終了コードを返す。</summary>
    public static Task<int> RunCompletionAsync(string[] args, TextWriter stdout, TextWriter stderr) =>
        CliCompat.RunCompletionAsync(Tool("0", completion: true), args, stdout, stderr);

    private static bool Accepts(string[] args)
    {
        try
        {
            Options.Parse(args);
            return true;
        }
        catch (UserError)
        {
            return false;
        }
    }

    private static ToolSpec Tool(string version, bool completion)
    {
        OptionSpec[] options =
        [
            Path(HiddenPrefix + "p", "generate: Pleasanter folder.") with { ShortName = "p" },
            Path("parameters", "Use another Parameters folder."),
            Path("csv", "Extra holidays from a CSV file."),
            Path("output", "generate: ExtendedStyles folder."),
            Flag("prune", "Delete managed styles that are no longer generated."),
            Value("calendar-id", "Google Calendar IDs."),
            Value("ical-url", "iCal URLs."),
            Value("from", "First year of the output range."),
            Value("to", "Last year of the output range."),
            Value("prefix", "Name prefix of the generated styles."),
            Value("first-day-of-week", "First day of the week (0-6)."),
            Value("site-id", "register: apply to these sites only."),
            Value("tenant-id", "register: tenant of the extensions."),
            Value("url", "register: Pleasanter base URL."),
            Value("holiday-bg", "Holiday background color."),
            Value("saturday-bg", "Saturday background color."),
            Value("weekday-bg", "Weekday background color."),
            Value("holiday-text", "Holiday text color."),
            Value("saturday-text", "Saturday text color."),
            Value("weekday-text", "Weekday text color."),
        ];
        if (completion)
        {
            options = [.. options.Where(o => !o.Name.StartsWith(HiddenPrefix, StringComparison.Ordinal))];
        }

        return new(ToolName, "Pleasanter calendar holiday style generator.", version,
        [
            new CommandSpec("generate", "Write the extended style file.", options),
            new CommandSpec("register", "Register the extended style through the Extensions API.", options),
        ]);
    }

    private static OptionSpec Flag(string name, string description) => new() { Name = name, Description = description };

    private static OptionSpec Value(string name, string description) =>
        new() { Name = name, Description = description, Kind = OptionKind.Value };

    private static OptionSpec Path(string name, string description) =>
        Value(name, description) with { ValueCompletion = OptionValueCompletion.File };
}
