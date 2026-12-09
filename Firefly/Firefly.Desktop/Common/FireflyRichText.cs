using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Avalonia.Controls.Documents;

namespace v2rayN.Desktop.Common;

/// <summary>
/// Renders a deliberately small, safe HTML subset as Avalonia controls. It
/// never creates a browser surface or executes scripts. Images are decoded
/// from bounded HTTPS/data-image payloads instead of browser content.
/// </summary>
internal static class FireflyRichText
{
    private const int MaxImageBytes = 5 * 1024 * 1024;
    private const int MaxDecodedImageWidth = 600;
    private const double DefaultFontSize = 14;
    private const double MinFontSize = 10;
    private const double MaxFontSize = 32;
    private static readonly HttpClient ImageClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    private static readonly Regex UnsafeBlockRegex = new(
        @"<(script|style|iframe|object|embed)\b[^>]*>.*?</\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex TokenRegex = new(
        """<!--.*?-->|<(?:"[^"]*"|'[^']*'|[^'"<>])*>|[^<]+|<""",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex TagRegex = new(
        @"^<\s*(/?)\s*([a-zA-Z][a-zA-Z0-9]*)\b(.*)>$",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex AttributeRegex = new(
        """(?:^|\s)(?<name>[a-z_:][a-z0-9_.:-]*)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\s"'=<>`]+))""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex LengthRegex = new(
        @"^([+]?(?:\d+(?:\.\d*)?|\.\d+))(px|pt|em|rem|%)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DataImageRegex = new(
        @"^data:image/(?:png|jpe?g|gif|webp|bmp);base64,(.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex WhitespaceRegex = new(
        @"\s+",
        RegexOptions.CultureInvariant);

    private readonly record struct TextStyle(
        FontWeight Weight = FontWeight.Normal,
        bool Italic = false,
        bool Underline = false,
        bool Strikethrough = false,
        bool Code = false,
        bool Preformatted = false,
        bool Marked = false,
        double FontSize = 0,
        IBrush? Foreground = null,
        string? Link = null);

    private sealed class RichFlow(double width)
    {
        private TextBlock? _currentLine;

        public double Width { get; } = width;
        public bool AtLineStart { get; private set; } = true;

        public StackPanel Root { get; } = new()
        {
            MaxWidth = width,
            Spacing = 4,
        };

        public void AddRun(Run run)
        {
            _currentLine ??= CreateLine();
            _currentLine.Inlines!.Add(run);
            AtLineStart = false;
        }

        public void AddInline(Control control)
        {
            _currentLine ??= CreateLine();
            _currentLine.Inlines!.Add(new InlineUIContainer(control));
            AtLineStart = false;
        }

        public void AddBlock(Control control)
        {
            NewLine();
            Root.Children.Add(control);
        }

        public void NewLine()
        {
            _currentLine = null;
            AtLineStart = true;
        }

        private TextBlock CreateLine()
        {
            var line = new TextBlock
            {
                MaxWidth = Width,
                TextWrapping = TextWrapping.Wrap,
                Inlines = new InlineCollection(),
            };
            Root.Children.Add(line);
            return line;
        }
    }

    private sealed class ListState(RichFlow flow, bool ordered, long next)
    {
        public RichFlow Flow { get; } = flow;
        public bool Ordered { get; } = ordered;
        public long Next { get; set; } = next;
        public bool InItem { get; set; }
    }

    private sealed record Frame(
        string Tag,
        TextStyle PreviousStyle,
        RichFlow PreviousFlow,
        ListState? List = null,
        ListState? ItemOwner = null);

    public static Control Create(string? html, Uri? baseUri = null, double width = 310)
    {
        var flow = new RichFlow(width);
        flow.Root.Width = width;
        Render(flow, html ?? string.Empty, baseUri);
        return flow.Root;
    }

    private static void Render(RichFlow flow, string html, Uri? baseUri)
    {
        html = UnsafeBlockRegex.Replace(html, string.Empty);
        var frames = new Stack<Frame>();
        var lists = new Stack<ListState>();
        var style = new TextStyle(Weight: FontWeight.Normal);

        foreach (Match tokenMatch in TokenRegex.Matches(html))
        {
            var token = tokenMatch.Value;
            if (!token.StartsWith('<'))
            {
                var text = WebUtility.HtmlDecode(token);
                if (!style.Preformatted)
                {
                    text = WhitespaceRegex.Replace(text, " ");
                    if (flow.AtLineStart)
                    {
                        text = text.TrimStart();
                    }
                }

                if (text.Length > 0)
                {
                    AddText(flow, text, style);
                }
                continue;
            }

            if (token.StartsWith("<!--", StringComparison.Ordinal))
            {
                continue;
            }

            var tagMatch = TagRegex.Match(token);
            if (!tagMatch.Success)
            {
                continue;
            }

            // The optional capture participates even when it matched an empty
            // string, so Group.Success cannot distinguish <tag> from </tag>.
            var closing = tagMatch.Groups[1].Value.Length > 0;
            var tag = tagMatch.Groups[2].Value.ToLowerInvariant();
            var attributes = tagMatch.Groups[3].Value;
            var selfClosing = token.TrimEnd().EndsWith("/>", StringComparison.Ordinal);

            if (closing)
            {
                CloseTag(tag, frames, lists, ref style, ref flow);
                continue;
            }

            if (tag is "br")
            {
                flow.NewLine();
                continue;
            }
            if (tag is "hr")
            {
                flow.AddBlock(CreateSeparator());
                continue;
            }
            if (tag == "img")
            {
                flow.AddBlock(CreateImage(attributes, style.Link, baseUri, flow.Width));
                continue;
            }
            if (tag is "source" or "video" or "audio")
            {
                continue;
            }

            if (tag == "li" && lists.TryPeek(out var activeList) && activeList.InItem)
            {
                // HTML permits </li> to be omitted before the next list item.
                CloseTag("li", frames, lists, ref style, ref flow);
            }

            var frame = new Frame(tag, style, flow);
            if (tag is "ul" or "ol")
            {
                var listFlow = new RichFlow(flow.Width);
                listFlow.Root.Spacing = 3;
                flow.AddBlock(listFlow.Root);
                var start = int.TryParse(GetAttribute("start", attributes), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var number) ? number : 1;
                var list = new ListState(listFlow, tag == "ol", start);
                lists.Push(list);
                frame = frame with { List = list };
                flow = listFlow;
            }
            else if (tag == "li")
            {
                if (lists.TryPeek(out var list))
                {
                    if (int.TryParse(GetAttribute("value", attributes), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var value))
                    {
                        list.Next = value;
                    }
                    var marker = list.Ordered ? $"{list.Next++}." : "•";
                    var itemFlow = new RichFlow(Math.Max(0, list.Flow.Width - 26));
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                    var label = new TextBlock
                    {
                        MinWidth = 20,
                        Margin = new Thickness(0, 0, 6, 0),
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Inlines = new InlineCollection { CreateRun(marker, style with { Link = null }) },
                    };
                    row.Children.Add(label);
                    Grid.SetColumn(itemFlow.Root, 1);
                    row.Children.Add(itemFlow.Root);
                    list.Flow.AddBlock(row);
                    list.InItem = true;
                    frame = frame with { PreviousFlow = list.Flow, ItemOwner = list };
                    flow = itemFlow;
                }
                else
                {
                    flow.NewLine();
                    AddText(flow, "• ", style);
                }
            }
            else if (IsBlock(tag))
            {
                flow.NewLine();
                if (tag == "blockquote")
                {
                    AddText(flow, "❯ ", style with { Weight = FontWeight.Bold });
                }
            }

            frames.Push(frame);
            style = ApplyTag(style, tag, attributes, baseUri);

            if (selfClosing)
            {
                CloseTag(tag, frames, lists, ref style, ref flow);
            }
        }
    }

    private static TextStyle ApplyTag(TextStyle style, string tag, string attributes, Uri? baseUri)
    {
        style = tag switch
        {
            "b" or "strong" => style with { Weight = FontWeight.Bold },
            "i" or "em" => style with { Italic = true },
            "u" or "ins" => style with { Underline = true },
            "s" or "strike" or "del" => style with { Strikethrough = true },
            "code" or "kbd" => style with { Code = true },
            "pre" => style with { Code = true, Preformatted = true },
            "mark" => style with { Marked = true },
            "h1" => style with { Weight = FontWeight.Bold, FontSize = 22 },
            "h2" => style with { Weight = FontWeight.Bold, FontSize = 20 },
            "h3" => style with { Weight = FontWeight.Bold, FontSize = 18 },
            "h4" or "h5" or "h6" => style with { Weight = FontWeight.Bold, FontSize = 16 },
            "a" => style with { Underline = true, Link = GetSafeLink(attributes, baseUri) },
            _ => style,
        };
        return ApplyStyles(style, GetStyles(attributes));
    }

    private static void CloseTag(
        string tag,
        Stack<Frame> frames,
        Stack<ListState> lists,
        ref TextStyle style,
        ref RichFlow flow)
    {
        // An unmatched closing tag must not discard the active style/list stack.
        if (!frames.Any(frame => frame.Tag == tag)) return;
        while (frames.Count > 0)
        {
            var frame = frames.Pop();
            if (frame.List is not null)
            {
                lists.Pop();
            }
            if (frame.ItemOwner is not null)
            {
                frame.ItemOwner.InItem = false;
            }
            style = frame.PreviousStyle;
            flow = frame.PreviousFlow;
            if (IsBlock(frame.Tag) || frame.Tag is "ul" or "ol" or "li") flow.NewLine();
            if (frame.Tag == tag) break;
        }
    }

    private static void AddText(RichFlow flow, string text, TextStyle style)
    {
        if (style.Link is not null)
        {
            var uri = style.Link;
            var label = new TextBlock
            {
                MaxWidth = flow.Width,
                TextWrapping = TextWrapping.Wrap,
                Inlines = new InlineCollection { CreateRun(text, style) },
            };
            var button = new Button
            {
                MinWidth = 0,
                MinHeight = 0,
                MaxWidth = flow.Width,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Content = label,
            };
            ToolTip.SetTip(button, uri);
            button.Click += (_, _) => ProcUtils.ProcessStart(uri);
            flow.AddInline(button);
            return;
        }

        flow.AddRun(CreateRun(text, style));
    }

    private static Run CreateRun(string text, TextStyle style)
    {
        var run = new Run(text)
        {
            FontStyle = style.Italic ? FontStyle.Italic : FontStyle.Normal,
            FontWeight = style.Weight,
        };
        if (style.FontSize > 0)
        {
            run.FontSize = style.FontSize;
        }
        if (style.Code)
        {
            run.FontFamily = new FontFamily("Consolas");
            run.Background = new SolidColorBrush(Color.FromArgb(32, 100, 116, 139));
        }
        if (style.Foreground is not null) run.Foreground = style.Foreground;
        else if (style.Link is not null) run.Foreground = Brushes.DodgerBlue;
        if (style.Marked)
        {
            void UpdateHighlight()
            {
                var dark = run.ActualThemeVariant == ThemeVariant.Dark;
                run.Background = new SolidColorBrush(Color.Parse(dark ? "#665214" : "#FFF0A3"));
                if (style.Foreground is null)
                    run.Foreground = new SolidColorBrush(Color.Parse(dark ? "#FFF2B3" : "#5C4400"));
            }
            UpdateHighlight();
            run.ActualThemeVariantChanged += (_, _) => UpdateHighlight();
        }
        var decorations = new TextDecorationCollection();
        if (style.Strikethrough)
        {
            foreach (var decoration in TextDecorations.Strikethrough) decorations.Add(decoration);
        }
        if (style.Underline)
        {
            foreach (var decoration in TextDecorations.Underline) decorations.Add(decoration);
        }
        run.TextDecorations = decorations;
        return run;
    }

    private static Border CreateSeparator()
    {
        var separator = new Border { Height = 1, Margin = new Thickness(0, 3) };
        void UpdateBrush()
        {
            separator.Background = new SolidColorBrush(Color.Parse(
                separator.ActualThemeVariant == ThemeVariant.Dark ? "#59616D" : "#D1D5DB"));
        }
        UpdateBrush();
        separator.ActualThemeVariantChanged += (_, _) => UpdateBrush();
        return separator;
    }

    private static bool IsBlock(string tag)
    {
        return tag is "p" or "div" or "section" or "article" or "header" or "footer"
            or "h1" or "h2" or "h3" or "h4" or "h5" or "h6"
            or "blockquote" or "pre";
    }

    private static Dictionary<string, string> GetStyles(string attributes)
    {
        var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in GetAttribute("style", attributes).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = declaration.IndexOf(':');
            if (separator <= 0) continue;
            var name = declaration[..separator].Trim();
            var value = declaration[(separator + 1)..].Trim();
            if (value.Length > 0) styles[name] = value;
        }
        return styles;
    }

    private static TextStyle ApplyStyles(TextStyle style, Dictionary<string, string> styles)
    {
        foreach (var (name, value) in styles)
        {
            switch (name.ToLowerInvariant())
            {
                case "font-size":
                    var inheritedSize = style.FontSize > 0 ? style.FontSize : DefaultFontSize;
                    if (TryGetLength(value, inheritedSize, out var size))
                        style = style with { FontSize = Math.Clamp(size, MinFontSize, MaxFontSize) };
                    break;
                case "font-weight":
                    var weight = value.ToLowerInvariant() switch
                    {
                        "normal" => 400,
                        "bold" => 700,
                        "bolder" => Math.Min((int)style.Weight + 300, 900),
                        "lighter" => Math.Max((int)style.Weight - 300, 100),
                        _ => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                            ? Math.Clamp(number, 100, 900) : 0,
                    };
                    if (weight > 0) style = style with { Weight = (FontWeight)weight };
                    break;
                case "font-style":
                    if (value.Equals("normal", StringComparison.OrdinalIgnoreCase))
                        style = style with { Italic = false };
                    else if (value.Equals("italic", StringComparison.OrdinalIgnoreCase)
                             || value.Equals("oblique", StringComparison.OrdinalIgnoreCase))
                        style = style with { Italic = true };
                    break;
                case "text-decoration":
                case "text-decoration-line":
                    var decorations = WhitespaceRegex.Split(value.ToLowerInvariant());
                    style = style with
                    {
                        Underline = decorations.Contains("underline"),
                        Strikethrough = decorations.Contains("line-through"),
                    };
                    break;
                case "color":
                    if (Color.TryParse(value, out var color))
                        style = style with { Foreground = new SolidColorBrush(color) };
                    break;
            }
        }
        return style;
    }

    private static bool TryGetLength(string value, double relativeTo, out double length)
    {
        length = 0;
        var match = LengthRegex.Match(value.Trim());
        if (!match.Success || !double.TryParse(match.Groups[1].Value,
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) return false;

        length = match.Groups[2].Value.ToLowerInvariant() switch
        {
            "pt" => number * 96 / 72,
            "em" => number * relativeTo,
            "rem" => number * DefaultFontSize,
            "%" => number * relativeTo / 100,
            _ => number,
        };
        return double.IsFinite(length);
    }

    private static string? GetSafeLink(string attributes, Uri? baseUri)
    {
        var uri = ResolveUri(GetAttribute("href", attributes), baseUri);
        return uri is not null && (uri.Scheme == Uri.UriSchemeHttps
                                   || uri.Scheme == Uri.UriSchemeHttp
                                   || uri.Scheme == Uri.UriSchemeMailto)
            ? uri.AbsoluteUri : null;
    }

    private static Uri? ResolveUri(string value, Uri? baseUri)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        // Resolve against the origin first: .NET can otherwise interpret /path
        // and //host/path as absolute file URIs instead of web-relative URLs.
        if (baseUri?.IsAbsoluteUri == true && baseUri.Scheme is "https" or "http"
            && Uri.TryCreate(baseUri, value, out var resolved)) return resolved;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : null;
    }

    private static Control CreateImage(string attributes, string? link, Uri? baseUri, double availableWidth)
    {
        var source = GetAttribute("src", attributes);
        var alt = GetAttribute("alt", attributes);
        var maxWidth = Math.Min(300, availableWidth);
        if (!TryGetSafeImageSource(source, baseUri, out var imageSource))
        {
            return new TextBlock
            {
                Text = alt.IsNotEmpty() ? alt : "图片无法显示",
                MaxWidth = maxWidth,
                FontStyle = FontStyle.Italic,
                TextWrapping = TextWrapping.Wrap,
            };
        }

        var placeholder = new TextBlock
        {
            Text = alt.IsNotEmpty() ? alt : "图片加载中…",
            MaxWidth = maxWidth,
            FontStyle = FontStyle.Italic,
            Foreground = Brushes.Gray,
            TextWrapping = TextWrapping.Wrap,
        };
        var image = new Image
        {
            IsVisible = false,
            MaxWidth = maxWidth,
            MaxHeight = 220,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
        };
        var styles = GetStyles(attributes);
        ApplyImageDimension(image, "width", attributes, styles, maxWidth);
        ApplyImageDimension(image, "height", attributes, styles, 220);
        if (alt.IsNotEmpty())
        {
            Avalonia.Automation.AutomationProperties.SetName(image, alt);
            ToolTip.SetTip(image, alt);
        }
        var panel = new StackPanel
        {
            MaxWidth = maxWidth,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Children =
            {
                placeholder,
                image,
            },
        };

        _ = LoadImageAsync(imageSource!, alt, image, placeholder);

        if (link is null)
        {
            return panel;
        }

        var linkedImage = new Button
        {
            MinWidth = 0,
            MinHeight = 0,
            MaxWidth = maxWidth,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = panel,
        };
        ToolTip.SetTip(linkedImage, link);
        linkedImage.Click += (_, _) => ProcUtils.ProcessStart(link);
        return linkedImage;
    }

    private static void ApplyImageDimension(
        Image image, string name, string attributes, Dictionary<string, string> styles, double maximum)
    {
        var value = styles.GetValueOrDefault(name, GetAttribute(name, attributes));
        if (!TryGetLength(value, maximum, out var length) || length <= 0) return;
        // Treat dimensions as bounds so a narrow list column can still shrink
        // the image without distortion or overflowing a wide list marker.
        if (name == "width") image.MaxWidth = Math.Min(length, maximum);
        else image.MaxHeight = Math.Min(length, maximum);
    }

    private static async Task LoadImageAsync(
        string source,
        string alt,
        Image image,
        TextBlock placeholder)
    {
        try
        {
            var bytes = source.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                ? DecodeDataImage(source)
                : await DownloadImageAsync(new Uri(source, UriKind.Absolute));
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = Bitmap.DecodeToWidth(stream, MaxDecodedImageWidth);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                image.Source = bitmap;
                image.IsVisible = true;
                placeholder.IsVisible = false;
            });
        }
        catch (Exception exception) when (exception is HttpRequestException
                                           or TaskCanceledException
                                           or IOException
                                           or FormatException
                                           or ArgumentException
                                           or InvalidOperationException
                                           or NotSupportedException)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                placeholder.Text = alt.IsNotEmpty() ? alt : "图片加载失败";
                placeholder.IsVisible = true;
            });
        }
    }

    private static async Task<byte[]> DownloadImageAsync(Uri uri)
    {
        using var response = await ImageClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps
            || response.Content.Headers.ContentLength > MaxImageBytes
            || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
        {
            throw new InvalidDataException("The remote image response is not allowed.");
        }

        await using var input = await response.Content.ReadAsStreamAsync();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await input.ReadAsync(buffer);
            if (read == 0)
            {
                break;
            }
            if (output.Length + read > MaxImageBytes)
            {
                throw new InvalidDataException("The remote image is too large.");
            }
            await output.WriteAsync(buffer.AsMemory(0, read));
        }
        return output.ToArray();
    }

    private static byte[] DecodeDataImage(string source)
    {
        var match = DataImageRegex.Match(source);
        if (!match.Success || match.Groups[1].Value.Length > MaxImageBytes * 2)
        {
            throw new InvalidDataException("The embedded image is invalid or too large.");
        }

        var bytes = Convert.FromBase64String(WhitespaceRegex.Replace(match.Groups[1].Value, string.Empty));
        return bytes.Length <= MaxImageBytes
            ? bytes
            : throw new InvalidDataException("The embedded image is too large.");
    }

    private static bool TryGetSafeImageSource(string value, Uri? baseUri, out string? source)
    {
        source = null;
        if (DataImageRegex.IsMatch(value))
        {
            source = value;
            return true;
        }
        var uri = ResolveUri(value, baseUri);
        if (uri?.Scheme == Uri.UriSchemeHttps)
        {
            source = uri.AbsoluteUri;
            return true;
        }
        return false;
    }

    private static string GetAttribute(string name, string attributes)
    {
        foreach (Match match in AttributeRegex.Matches(attributes))
        {
            if (match.Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase))
                return WebUtility.HtmlDecode(match.Groups["value"].Value).Trim();
        }
        return string.Empty;
    }
}
