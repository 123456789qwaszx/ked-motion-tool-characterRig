using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Mt.Authoring.Settings;

namespace Mt.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // 데스크톱 수명주기일 때만 주 창을 만든다 — 헤드리스 테스트에서는 주 창이 뜨지 않고,
        // 테스트가 직접 MainWindow를 만든다.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 켤 때 받은 경로가 있으면 그 저작본을 연 채 뜬다(런처가 프로젝트의 저작본을 골라 열 때 — docs/PLAN-cleanup.md G5).
            string? Option(string prefix) => desktop.Args?.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
            var window = new MainWindow(ToolSettings.DefaultPath(), StartPath(desktop.Args),
                Option("--motion="), Option("--project="), Option("--preview=")) { AsksBeforeDiscard = true };
            window.EnableDocumentRelay();
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>명령줄에서 열 것을 고른다 — 이름 없는 첫 인자(<c>Mt.App.exe &lt;저작본&gt;</c>). 없으면 null. <c>--</c>로 시작하는 것은 건너뛴다.</summary>
    internal static string? StartPath(IReadOnlyList<string>? arguments)
        => arguments?.FirstOrDefault(argument => !string.IsNullOrWhiteSpace(argument) && !argument.StartsWith("--", StringComparison.Ordinal));
}
