using VehicleVision.PleasanterTools.Core.Cli;
using VehicleVision.PleasanterTools.Core.Contracts;

namespace VehicleVision.PleasanterTools.CalendarStyleCreator;

/// <summary>
/// コマンドの定義と実行（CLI の共通仕様。部品は Core.Cli）。
/// 結果（<c>[OK]</c>・<c>--json</c> の枠）は stdout、進行・警告・エラーは stderr へ出す。
/// </summary>
public static class CalendarStyleCli
{
    private const string ToolName = "VehicleVision.PleasanterTools.CalendarStyleCreator";

    /// <summary>ツールの定義。ヘルプと補完はここから作る。</summary>
    public static ToolSpec Tool { get; } = CreateTool();

    /// <summary>コマンド名から実行への対応。</summary>
    public static IReadOnlyDictionary<string, CommandHandler> Handlers { get; } = new Dictionary<string, CommandHandler>(StringComparer.Ordinal)
    {
        ["generate"] = (context, cancel) => ExecuteAsync("generate", context, cancel),
        ["register"] = (context, cancel) => ExecuteAsync("register", context, cancel),
        [CompletionCommand.Name] = CompletionCommand.CreateHandler(Tool),
    };

    private static ToolSpec CreateTool()
    {
        // generate と register は同じオプションを受ける（片方にだけ効くものは説明に書き、Options が検査する）
        OptionSpec[] options =
        [
            Path("pleasanter-path", "generate: Pleasanter folder (default: Implem.Pleasanter beside this tool).") with { ShortName = "p" },
            Path("output", "generate: ExtendedStyles folder (overrides /p)."),
            Value("url", "register: Pleasanter base URL. API key: env VVPT_PLEASANTER_API_KEY or VVPT_PLEASANTER_API_KEY_FILE."),
            Value("site-id", "register: apply to these site IDs only (comma separated)."),
            Value("tenant-id", "register: tenant of the extensions (default: the tenant of the API key's user)."),
            Value("calendar-id", "Google Calendar IDs, comma separated (default: Japanese holidays; none = no Google calendar)."),
            Value("ical-url", $"iCal URLs, comma separated. Auth: env {Options.IcalBearerTokenVariable}, or {Options.IcalBasicUserVariable} + {Options.IcalBasicPasswordVariable}."),
            Path("csv", "Extra holidays from a CSV file (date,name[,type])."),
            Value("from", "First year of the output range (default: this year)."),
            Value("to", "Last year of the output range (default: next year)."),
            Value("first-day-of-week", "First day of the week, 0 (Sunday) to 6 (default: 1)."),
            Value("prefix", $"Name prefix of the generated styles (default: {Options.DefaultPrefix})."),
            Flag("prune", "Delete managed styles that are no longer generated."),
            Path("parameters", "Use another Parameters folder (default: App_Data/Parameters beside this tool)."),
            Value("holiday-bg", "Holiday background color (#rrggbb or name)."),
            Value("saturday-bg", "Saturday background color."),
            Value("weekday-bg", "Weekday background color."),
            Value("holiday-text", "Holiday text color."),
            Value("saturday-text", "Saturday text color."),
            Value("weekday-text", "Weekday text color."),
        ];
        return new(ToolName, "Pleasanter calendar holiday style generator.", typeof(CalendarStyleCli).Assembly.GetName().Version!.ToString(3),
        [
            new CommandSpec("generate", "Write the extended style files (all sites).", options),
            new CommandSpec("register", "Register the extended styles through the Extensions API.", options),
            CompletionCommand.Spec,
        ],
        [StandardOptions.Json]);
    }

    private static async Task<int> ExecuteAsync(string action, CommandContext context, CancellationToken cancel)
    {
        var log = new RuntimeLog(context.Output);
        var json = context.Options.Flag(StandardOptions.Json.Name);
        try
        {
            var options = Options.From(action, context.Options);
            cancel.ThrowIfCancellationRequested();
            // API キーは、休日を取得する前に確かめる（両方の指定・読めないファイルは、Core.Cli が使い方の誤りにする）
            var apiKey = action == "register"
                ? PleasanterApiKey.Resolve(context.GetEnvironmentVariable) ?? throw new UserError(ApiStyleSink.MissingApiKeyMessage)
                : null;
            // 出力する年の範囲。取得元（Google・CSV）の休日と、標準カレンダー用の土日の指定範囲を同じにする。
            var thisYear = DateTime.Now.Year;
            var fromYear = options.FromYear ?? thisYear;
            var toYear = options.ToYear ?? thisYear + 1;
            var holidays = (await LoadHolidays(options, fromYear, toYear, context.GetEnvironmentVariable, log, cancel)).Where(h => h.Date.Year >= fromYear && h.Date.Year <= toYear).ToList();
            var set = StyleSet.Create(options.Prefix, CssGenerator.Generate(holidays, options.Theme, fromYear, toYear, options.FirstDayOfWeek), options.SiteIds, options.Prune);
            IStyleSink sink = action == "generate"
                ? new FileStyleSink(options.Output!, log)
                : new ApiStyleSink(options.PleasanterUrl!, apiKey!, options.TenantId, allowInsecureHttp: options.AllowInsecureHttp, log: log);
            await sink.WriteAsync(set, cancel);
            var count = holidays.Select(h => h.Date).Distinct().Count();
            if (json)
            {
                context.Output.WriteJson(action, true, ExitCodeValues.Success, [], log.Warnings, writer =>
                {
                    writer.WriteNumber("holidayCount", count);
                    writer.WriteStartArray("styles");
                    foreach (var style in set.Styles)
                    {
                        writer.WriteStringValue(style.Name);
                    }

                    writer.WriteEndArray();
                    writer.WriteStartArray("deletedStyles");
                    foreach (var name in log.DeletedStyles)
                    {
                        writer.WriteStringValue(name);
                    }

                    writer.WriteEndArray();
                });
            }
            else
            {
                context.Output.Ok($"Done. {count} holiday(s).");
            }

            return ExitCodeValues.Success;
        }
        catch (UserError e)
        {
            return Fail(ExitCodeValues.UsageError, "Failed", e.Message);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Fail(ExitCodeValues.Interrupted, "Interrupted", "Canceled.");
        }

        int Fail(int exitCode, string code, string message)
        {
            context.Output.Error(message);
            if (json)
            {
                context.Output.WriteJson(action, false, exitCode, [new CliIssue(code, CliOutput.ToAscii(message))], log.Warnings);
            }

            return exitCode;
        }
    }

    private static async Task<IReadOnlyList<Holiday>> LoadHolidays(Options options, int fromYear, int toYear, Func<string, string?> getEnvironmentVariable, RuntimeLog log, CancellationToken cancel)
    {
        var sources = new List<IHolidaySource>();
        foreach (var calendarId in options.CalendarIds)
        {
            sources.Add(new GoogleCalendarHolidaySource(calendarId, fromYear, toYear, log: log));
        }

        foreach (var endpoint in options.IcalUrls)
        {
            var auth = IcalAuth.FromEnvironment(getEnvironmentVariable, endpoint);
            sources.Add(new IcalHolidaySource(endpoint.Url, auth.IsEmpty ? null : auth, fromYear, toYear, allowInsecureHttp: options.AllowInsecureHttp, log: log));
        }
        // 同じ日付が複数の取得元にある場合は後勝ち（CSV で Google の名称や追加休日を上書きできる）。
        foreach (var csv in options.CsvPaths)
        {
            sources.Add(new CsvHolidaySource(csv));
        }

        var holidays = new List<Holiday>();
        foreach (var source in sources)
        {
            holidays.AddRange(await source.GetHolidaysAsync(cancel));
        }

        return holidays;
    }

    private static OptionSpec Flag(string name, string description) => new() { Name = name, Description = description };

    private static OptionSpec Value(string name, string description) =>
        new() { Name = name, Description = description, Kind = OptionKind.Value };

    private static OptionSpec Path(string name, string description) =>
        Value(name, description) with { ValueCompletion = OptionValueCompletion.File };
}
