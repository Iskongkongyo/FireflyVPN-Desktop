using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using v2rayN.Desktop.Common;
using Xunit;

namespace Firefly.Desktop.Tests;

public class FireflyRichTextTests
{
    private const string BrokenImage = "data:image/png;base64,!";

    [AvaloniaFact]
    public void OrderedLists_ShouldKeepIndependentCountersAndIndentNestedItems()
    {
        var root = FireflyRichText.Create("<ol start='3'><li>新增<ol start='7'><li>子项一</li><li>子项二</li></ol></li><li>修复</li></ol>");
        var rows = Controls(root).OfType<Grid>().ToList();

        Assert.Equal(new[] { "3.", "7.", "8.", "4." }, rows.Select(Marker));
        root.Measure(new Size(310, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        Assert.True(rows[1].TranslatePoint(default, root)!.Value.X > rows[0].TranslatePoint(default, root)!.Value.X);
    }

    [AvaloniaTheory]
    [InlineData("0", "0.", "1.")]
    [InlineData("-2", "-2.", "-1.")]
    [InlineData("invalid", "1.", "2.")]
    [InlineData("2147483647", "2147483647.", "2147483648.")]
    public void OrderedLists_ShouldHandleStartWithoutOverflow(string start, string first, string second)
    {
        var root = FireflyRichText.Create($"<ol start='{start}'><li>A</li><li>B</li></ol>");
        Assert.Equal(new[] { first, second }, Controls(root).OfType<Grid>().Select(Marker));
    }

    [AvaloniaFact]
    public void Lists_ShouldHandleMixedNestingAndOmittedItemClosingTags()
    {
        var root = FireflyRichText.Create("<ol start=4><li>A<ul><li>nested</ul><li>B</ol>");
        Assert.Equal(new[] { "4.", "•", "5." }, Controls(root).OfType<Grid>().Select(Marker));
        Assert.Equal(new[] { "A", "nested", "B" }, Runs(root).Select(run => run.Text).Where(text => text is "A" or "nested" or "B"));
    }

    [AvaloniaFact]
    public void Separator_ShouldUseACompactRuleBetweenParagraphs()
    {
        var root = Assert.IsType<StackPanel>(FireflyRichText.Create("<p>新增</p><hr><p>修复</p>"));
        Assert.Equal(3, root.Children.Count);
        var rule = Assert.IsType<Border>(root.Children[1]);
        Assert.Equal(1, rule.Height);
        Assert.Equal(new Thickness(0, 3), rule.Margin);
    }

    [AvaloniaFact]
    public void Span_ShouldParseCompactDeclarationsAndKeepTextInOneParagraph()
    {
        var root = FireflyRichText.Create("前<span style='font-size:18px;font-weight:700;text-decoration:underline line-through;color:#ff0000'>中</span>后");
        var runs = Runs(root).ToList();
        Assert.Single(Controls(root).OfType<TextBlock>());
        Assert.Equal("前中后", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal(18, runs[1].FontSize);
        Assert.Equal(FontWeight.Bold, runs[1].FontWeight);
        Assert.Equal(2, runs[1].TextDecorations!.Count);
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(runs[1].Foreground).Color);
        Assert.Equal(FontWeight.Normal, runs[2].FontWeight);
        Assert.Empty(runs[2].TextDecorations!);
    }

    [AvaloniaTheory]
    [InlineData("1px", 10)]
    [InlineData("999px", 32)]
    [InlineData("12pt", 16)]
    [InlineData("1.5em", 21)]
    [InlineData("150%", 21)]
    public void FontSize_ShouldConvertUnitsAndClampTheResult(string size, double expected)
    {
        var root = FireflyRichText.Create($"<span style='font-size:{size}'>text</span>");
        Assert.Equal(expected, Assert.Single(Runs(root)).FontSize);
    }

    [AvaloniaTheory]
    [InlineData("-1px")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("calc(100px)")]
    public void FontSize_ShouldIgnoreInvalidValues(string size)
    {
        var root = FireflyRichText.Create($"<span style='font-size:{size}'>text</span>");
        Assert.False(Assert.Single(Runs(root)).IsSet(TextElement.FontSizeProperty));
    }

    [AvaloniaFact]
    public void NestedStyles_ShouldRestoreWeightAndUnderlineAfterClosing()
    {
        var root = FireflyRichText.Create("<b>A<span style='font-weight:normal;text-decoration:underline'>B</span>C</b>D");
        var runs = Runs(root).ToList();
        Assert.Equal(new[] { FontWeight.Bold, FontWeight.Normal, FontWeight.Bold, FontWeight.Normal }, runs.Select(run => run.FontWeight));
        Assert.Single(runs[1].TextDecorations!);
        Assert.Empty(runs[2].TextDecorations!);
    }

    [AvaloniaFact]
    public void MarkAndRule_ShouldFollowTheActualThemeAndThemeChanges()
    {
        var root = FireflyRichText.Create("<mark>重要变化</mark><hr>");
        var scope = new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Light, Child = root };
        var window = new Window { Content = scope };
        window.Show();
        try
        {
            var run = Assert.Single(Runs(root));
            var rule = Assert.Single(Controls(root).OfType<Border>());
            var light = Assert.IsAssignableFrom<ISolidColorBrush>(run.Background).Color;
            var lightRule = Assert.IsAssignableFrom<ISolidColorBrush>(rule.Background).Color;
            scope.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(light, Assert.IsAssignableFrom<ISolidColorBrush>(run.Background).Color);
            Assert.NotEqual(lightRule, Assert.IsAssignableFrom<ISolidColorBrush>(rule.Background).Color);
            scope.RequestedThemeVariant = ThemeVariant.Light;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(light, Assert.IsAssignableFrom<ISolidColorBrush>(run.Background).Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("/releases/notes", "https://api.example/releases/notes")]
    [InlineData("../notes?x=1&amp;y=2", "https://api.example/announcements/notes?x=1&y=2")]
    [InlineData("//downloads.example/setup", "https://downloads.example/setup")]
    [InlineData("https://downloads.example/setup", "https://downloads.example/setup")]
    [InlineData("mailto:help@example.com", "mailto:help@example.com")]
    public void Links_ShouldResolveRelativeAddressesAndPreserveInlineStyles(string href, string expected)
    {
        var root = FireflyRichText.Create($"<span style='font-size:20px;font-weight:600'><a href='{href}'>详情</a></span>",
            new Uri("https://api.example/announcements/current/"));
        var button = Assert.Single(Controls(root).OfType<Button>());
        Assert.Equal(expected, ToolTip.GetTip(button));
        var run = Assert.Single(Runs(root));
        Assert.Equal(20, run.FontSize);
        Assert.Equal(FontWeight.SemiBold, run.FontWeight);
        Assert.Single(run.TextDecorations!);
    }

    [AvaloniaTheory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hello")]
    [InlineData("file:///C:/Windows/test.txt")]
    public void Links_ShouldIgnoreUnsupportedSchemes(string href)
    {
        var root = FireflyRichText.Create($"<a href='{href}'>plain text</a>", new Uri("https://api.example/"));
        Assert.Empty(Controls(root).OfType<Button>());
        Assert.Equal("plain text", Assert.Single(Runs(root)).Text);
    }

    [AvaloniaFact]
    public void AttributeParsing_ShouldNotMistakeDataAttributesOrQuotedTextForHref()
    {
        var root = FireflyRichText.Create("<a data-href='https://wrong.example' title='href=https://wrong.example'>plain</a>");
        Assert.Empty(Controls(root).OfType<Button>());
    }

    [AvaloniaTheory]
    [InlineData("file:///tmp/a.png")]
    [InlineData("data:image/svg+xml;base64,PHN2Zz4=")]
    [InlineData("")]
    public void Images_ShouldShowAltTextWhenTheSourceCannotBeUsed(string src)
    {
        var root = FireflyRichText.Create($"<img src='{src}' alt='图示 &amp; 说明'>");
        Assert.Empty(Controls(root).OfType<Image>());
        Assert.Equal("图示 & 说明", Assert.Single(Controls(root).OfType<TextBlock>()).Text);
    }

    [AvaloniaFact]
    public void Images_ShouldRespectBoundedDimensionsAndKeepAltOnDecodeFailure()
    {
        var root = FireflyRichText.Create($"<img src='{BrokenImage}' alt='更新图示' width=9999 height=9999 style='width:120px;height:80px'>");
        var image = Assert.Single(Controls(root).OfType<Image>());
        Assert.Equal(120, image.MaxWidth);
        Assert.Equal(80, image.MaxHeight);
        Assert.Equal(Stretch.Uniform, image.Stretch);
        Assert.Equal("更新图示", Avalonia.Automation.AutomationProperties.GetName(image));
        Assert.Equal("更新图示", Assert.Single(Controls(root).OfType<TextBlock>()).Text);
    }

    [AvaloniaFact]
    public void Images_ShouldClampOversizedAttributesAndSupportPercentWidths()
    {
        var root = FireflyRichText.Create($"<img src='{BrokenImage}' width=99999 height=99999><img src='{BrokenImage}' style='width:50%;height:auto'>");
        var images = Controls(root).OfType<Image>().ToList();
        Assert.Equal(300, images[0].MaxWidth);
        Assert.Equal(220, images[0].MaxHeight);
        Assert.Equal(150, images[1].MaxWidth);
        Assert.True(double.IsNaN(images[1].Height));
    }

    [AvaloniaFact]
    public void Images_ShouldDecodeDataImagesAndPreserveTheAspectRatio()
    {
        var src = CreateDataImage();
        var root = FireflyRichText.Create($"<img src='{src}' alt='color sample' width=120>");
        var window = new Window { Width = 342, Height = 200, Content = root };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Dispose();
            var image = Assert.Single(Controls(root).OfType<Image>());
            Assert.True(image.IsVisible);
            Assert.NotNull(image.Source);
            Assert.False(Assert.Single(Controls(root).OfType<TextBlock>()).IsVisible);
            Assert.Equal(120, image.Bounds.Width);
            Assert.Equal(60, image.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Images_ShouldFitListContentEvenWithWideNumericMarkers()
    {
        var root = FireflyRichText.Create($"<ol start='2147483647'><li><img src='{CreateDataImage()}' width='9999'></li></ol>");
        var window = new Window { Width = 342, Height = 240, Content = root };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Dispose();
            var image = Assert.Single(Controls(root).OfType<Image>());
            Assert.True(image.TranslatePoint(new Point(image.Bounds.Width, 0), root)!.Value.X <= 310.5);
        }
        finally { window.Close(); }
    }

    private static string CreateDataImage()
    {
        using var bitmap = new WriteableBitmap(new PixelSize(2, 1), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var buffer = bitmap.Lock())
            System.Runtime.InteropServices.Marshal.Copy(new byte[] { 64, 160, 255, 255, 255, 160, 64, 255 }, 0, buffer.Address, 8);
        using var output = new System.IO.MemoryStream();
        bitmap.Save(output, new PngBitmapEncoderOptions());
        return "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
    }

    [AvaloniaFact]
    public void Attributes_ShouldAllowQuotedAngleBracketsAndDecodeEntities()
    {
        var root = FireflyRichText.Create("<img src='' alt='A > B &amp; C'><span style='font-size:18px'>后续内容</span>");
        Assert.Equal("A > B & C", Controls(root).OfType<TextBlock>().First().Text);
        Assert.Equal("后续内容", Assert.Single(Runs(root)).Text);
        Assert.Equal(18, Assert.Single(Runs(root)).FontSize);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Showcase_ShouldStayWithinTheNotificationWidthInEitherTheme(bool dark)
    {
        var html = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "notice-showcase.html"));
        var content = FireflyRichText.Create(html, new Uri("https://api.example/"));
        var scope = new ThemeVariantScope
        {
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            Child = new Border
            {
                Background = new SolidColorBrush(Color.Parse(dark ? "#181B20" : "#FFFFFF")),
                Padding = new Thickness(16),
                Child = content,
            },
        };
        var window = new Window { Width = 342, Height = 900, Content = scope };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var highlight = Runs(content).First(run => run.Background is not null);
            Assert.Equal(Color.Parse(dark ? "#665214" : "#FFF0A3"), Assert.IsAssignableFrom<ISolidColorBrush>(highlight.Background).Color);
            foreach (var control in Controls(content).Where(control => control.IsEffectivelyVisible))
            {
                var edge = control.TranslatePoint(new Point(control.Bounds.Width, 0), content);
                Assert.True(edge is null || edge.Value.X <= 310.5, $"{control.GetType().Name} overflows the notification: {edge}");
            }
            using var preview = window.CaptureRenderedFrame();
            Assert.NotNull(preview);
            var previewDirectory = Environment.GetEnvironmentVariable("FIREFLY_RICH_TEXT_PREVIEW_DIRECTORY");
            if (!string.IsNullOrEmpty(previewDirectory))
            {
                System.IO.Directory.CreateDirectory(previewDirectory);
                preview.Save(System.IO.Path.Combine(previewDirectory, dark ? "rich-text-dark.png" : "rich-text-light.png"), new PngBitmapEncoderOptions());
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void UnsupportedBlocksAndMismatchedClosings_ShouldNotBreakSafeFormatting()
    {
        var root = FireflyRichText.Create("<script>alert(1)</script><style>body{color:red}</style><strong>A</unknown>B</strong>C");
        var runs = Runs(root).ToList();
        Assert.Equal("ABC", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal(new[] { FontWeight.Bold, FontWeight.Bold, FontWeight.Normal }, runs.Select(run => run.FontWeight));
    }

    private static string Marker(Grid row) => Assert.Single(Assert.IsType<TextBlock>(row.Children[0]).Inlines!.OfType<Run>()).Text!;

    private static IEnumerable<Run> Runs(Control root) => Controls(root).OfType<TextBlock>()
        .SelectMany(block => block.Inlines?.OfType<Run>() ?? []);

    private static IEnumerable<Control> Controls(Control root)
    {
        yield return root;
        IEnumerable<Control> children = root switch
        {
            Panel panel => panel.Children,
            Decorator decorator => decorator.Child is { } child ? [child] : [],
            ContentControl control => control.Content is Control content ? [content] : [],
            TextBlock block => block.Inlines?.OfType<InlineUIContainer>().Select(inline => inline.Child).OfType<Control>() ?? [],
            _ => [],
        };
        foreach (var child in children)
            foreach (var descendant in Controls(child)) yield return descendant;
    }
}
