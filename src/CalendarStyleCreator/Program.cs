using System.Globalization;
using VehicleVision.PleasanterTools.Core.Cli;

namespace VehicleVision.PleasanterTools.CalendarStyleCreator;

public static class Program
{
    public static Task<int> Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        // 解析・ヘルプ・版・使い方の誤り・想定外の例外（1）・Ctrl+C（1 回目は安全に止め、2 回目は即終了。130）は Core.Cli が扱う
        return CliApplication.RunWithConsoleAsync(CalendarStyleCli.Tool, CalendarStyleCli.Handlers, args);
    }
}
