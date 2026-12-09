using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Firefly.Desktop.Tests.TestAppBuilder))]

namespace Firefly.Desktop.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class TestApp : Application
{
    public override void Initialize() => Styles.Add(new Semi.Avalonia.SemiTheme());
}
