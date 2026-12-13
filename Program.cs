using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

class App : Application
{
    // Registers the Fluent theme for the app.
    public override void Initialize() => Styles.Add(new FluentTheme());

    // Creates the main window once Avalonia has started.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

static class Program
{
    // Starts the Avalonia desktop app.
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().UseWaylandWithFallback().StartWithClassicDesktopLifetime(args);
}
