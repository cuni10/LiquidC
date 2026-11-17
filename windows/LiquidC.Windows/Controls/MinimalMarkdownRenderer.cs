using System.Net;
using System.Text;
using Markdig;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;
using MdBlock = Markdig.Syntax.Block;

namespace LiquidC.Windows.Controls;

/// <summary>
/// Renderizador minimalista de Markdown (CommonMark + listas de tareas) sobre controles nativos WinUI 3.
/// Diseñado para integrarse limpiamente en superficies Liquid Glass oscuras sin WebView ni sobrecarga visual.
/// </summary>
public static class MinimalMarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseTaskLists()
        .UseAutoLinks()
        .Build();

    private static readonly SolidColorBrush TextPrimaryBrush = new(Color.FromArgb(255, 232, 236, 244));
    private static readonly SolidColorBrush TextHeadingBrush = new(Color.FromArgb(255, 245, 247, 250));
    private static readonly SolidColorBrush TextMutedBrush = new(Color.FromArgb(255, 148, 153, 166));
    private static readonly SolidColorBrush NeonAccentBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush InlineCodeBrush = new(Color.FromArgb(255, 214, 255, 112));
    private static readonly SolidColorBrush QuoteBgBrush = new(Color.FromArgb(44, 255, 255, 255));
    private static readonly SolidColorBrush QuoteBarBrush = new(Color.FromArgb(200, 184, 245, 0));
    private static readonly SolidColorBrush CodeBlockBgBrush = new(Color.FromArgb(72, 10, 12, 17));
    private static readonly SolidColorBrush BorderSubtleBrush = new(Color.FromArgb(30, 255, 255, 255));
    private static readonly SolidColorBrush DividerBrush = new(Color.FromArgb(36, 255, 255, 255));
    private static readonly SolidColorBrush TaskBoxUncheckedBgBrush = new(Color.FromArgb(24, 255, 255, 255));
    private static readonly SolidColorBrush TaskBoxUncheckedBorderBrush = new(Color.FromArgb(90, 255, 255, 255));
    private static readonly SolidColorBrush TaskBoxCheckedBgBrush = new(Color.FromArgb(52, 184, 245, 0));
    private static readonly SolidColorBrush TaskBoxCheckedBorderBrush = new(Color.FromArgb(180, 184, 245, 0));
    private static readonly FontFamily MonoFont = new("Consolas");

    public static string NormalizeLineEndings(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        return raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    public static FrameworkElement Build(string? rawMarkdown)
    {
        string normalized = NormalizeLineEndings(rawMarkdown).Trim();
        var root = new StackPanel
        {
            Spacing = 9,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (string.IsNullOrEmpty(normalized) || normalized == "—")
        {
            root.Children.Add(new TextBlock
            {
                Text = "Sin notas en Markdown para esta actividad.",
                FontSize = 12.5,
                Foreground = TextMutedBrush,
                TextWrapping = TextWrapping.Wrap
            });
            return root;
        }

        MarkdownDocument doc = Markdown.Parse(normalized, Pipeline);
        RenderContainerBlocks(doc, root.Children, isTopLevel: true);
        return root;
    }

    private static void RenderContainerBlocks(ContainerBlock container, UIElementCollection target, bool isTopLevel)
    {
        foreach (MdBlock block in container)
        {
            UIElement? rendered = RenderBlock(block, isTopLevel);
            if (rendered is not null)
            {
                target.Add(rendered);
            }
        }
    }

    private static UIElement? RenderBlock(MdBlock block, bool isTopLevel)
    {
        switch (block)
        {
            case HeadingBlock heading:
                return RenderHeading(heading, isTopLevel);

            case ParagraphBlock paragraph:
                return RenderRichParagraph(paragraph.Inline, fontSize: 13, lineHeight: 20, foreground: TextPrimaryBrush);

            case ListBlock list:
                return RenderList(list);

            case QuoteBlock quote:
                return RenderQuote(quote);

            case CodeBlock codeBlock:
                return RenderCodeBlock(codeBlock);

            case ThematicBreakBlock:
                return new Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 4, 0, 4),
                    Background = DividerBrush
                };

            case ContainerBlock nestedContainer:
            {
                var stack = new StackPanel { Spacing = 6 };
                RenderContainerBlocks(nestedContainer, stack.Children, isTopLevel: false);
                return stack;
            }

            default:
                return null;
        }
    }

    private static UIElement RenderHeading(HeadingBlock heading, bool isTopLevel)
    {
        double fontSize = heading.Level switch
        {
            1 => 16.5,
            2 => 14.5,
            3 => 13.5,
            _ => 13.0
        };
        SolidColorBrush color = heading.Level == 2 ? NeonAccentBrush : TextHeadingBrush;

        RichTextBlock rtb = RenderRichParagraph(heading.Inline, fontSize, lineHeight: fontSize + 6.5, color, FontWeights.Bold);
        rtb.Margin = isTopLevel && heading.Level <= 2
            ? new Thickness(0, 4, 0, 1)
            : new Thickness(0, 2, 0, 0);
        return rtb;
    }

    private static UIElement RenderList(ListBlock list)
    {
        var stack = new StackPanel { Spacing = 6 };
        int index = 1;
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out int startNum) && startNum > 0)
        {
            index = startNum;
        }

        foreach (MdBlock child in list)
        {
            if (child is not ListItemBlock item) continue;

            TaskList? taskMark = FindLeadingTaskList(item);
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement marker;
            if (taskMark is not null)
            {
                marker = CreateTaskMarker(taskMark.Checked);
            }
            else
            {
                marker = new TextBlock
                {
                    Text = list.IsOrdered ? $"{index}." : "•",
                    FontSize = 13,
                    LineHeight = 20,
                    FontWeight = list.IsOrdered ? FontWeights.SemiBold : FontWeights.Bold,
                    Foreground = NeonAccentBrush,
                    MinWidth = list.IsOrdered ? 18 : 10,
                    VerticalAlignment = VerticalAlignment.Top
                };
            }

            var contentStack = new StackPanel { Spacing = 5 };
            RenderContainerBlocks(item, contentStack.Children, isTopLevel: false);

            Grid.SetColumn(marker, 0);
            Grid.SetColumn(contentStack, 1);
            row.Children.Add(marker);
            row.Children.Add(contentStack);
            stack.Children.Add(row);

            index++;
        }

        return stack;
    }

    private static TaskList? FindLeadingTaskList(ListItemBlock item)
    {
        if (item.FirstOrDefault() is ParagraphBlock p && p.Inline?.FirstChild is TaskList tl)
        {
            return tl;
        }
        return null;
    }

    private static Border CreateTaskMarker(bool isChecked)
        => new()
        {
            Width = 15,
            Height = 15,
            Margin = new Thickness(0, 3, 0, 0),
            CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Top,
            Background = isChecked ? TaskBoxCheckedBgBrush : TaskBoxUncheckedBgBrush,
            BorderBrush = isChecked ? TaskBoxCheckedBorderBrush : TaskBoxUncheckedBorderBrush,
            BorderThickness = new Thickness(1),
            Child = isChecked
                ? new TextBlock
                {
                    Text = "✓",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = NeonAccentBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
                : null
        };

    private static UIElement RenderQuote(QuoteBlock quote)
    {
        var inner = new StackPanel { Spacing = 5 };
        RenderContainerBlocks(quote, inner.Children, isTopLevel: false);

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = QuoteBgBrush,
            BorderBrush = QuoteBarBrush,
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(11, 8, 11, 8),
            Child = inner
        };
    }

    private static UIElement RenderCodeBlock(CodeBlock codeBlock)
    {
        var sb = new StringBuilder();
        var lines = codeBlock.Lines;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines.Lines[i].Slice.ToString();
            if (i > 0) sb.Append('\n');
            sb.Append(line);
        }

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = CodeBlockBgBrush,
            BorderBrush = BorderSubtleBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 8, 11, 8),
            Child = new TextBlock
            {
                Text = sb.ToString().TrimEnd('\n'),
                FontFamily = MonoFont,
                FontSize = 12,
                LineHeight = 18,
                Foreground = InlineCodeBrush,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            }
        };
    }

    private static RichTextBlock RenderRichParagraph(
        ContainerInline? containerInline,
        double fontSize,
        double lineHeight,
        SolidColorBrush foreground,
        FontWeight? baseWeight = null)
    {
        var paragraph = new Paragraph();
        if (containerInline is not null)
        {
            AppendInlines(paragraph.Inlines, containerInline, isBold: false, isItalic: false);
        }

        var rtb = new RichTextBlock
        {
            FontSize = fontSize,
            LineHeight = lineHeight,
            Foreground = foreground,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };
        if (baseWeight is not null)
        {
            rtb.FontWeight = baseWeight.Value;
        }
        rtb.Blocks.Add(paragraph);
        return rtb;
    }

    private static void AppendInlines(
        InlineCollection target,
        ContainerInline container,
        bool isBold,
        bool isItalic)
    {
        bool skipNextLeadingSpace = false;

        foreach (Markdig.Syntax.Inlines.Inline inline in container)
        {
            switch (inline)
            {
                case TaskList:
                    skipNextLeadingSpace = true;
                    break;

                case LiteralInline literal:
                {
                    string text = literal.Content.ToString();
                    if (skipNextLeadingSpace)
                    {
                        text = text.TrimStart(' ');
                        skipNextLeadingSpace = false;
                    }
                    if (text.Length > 0)
                    {
                        target.Add(CreateRun(text, isBold, isItalic));
                    }
                    break;
                }

                case LineBreakInline lb:
                    skipNextLeadingSpace = false;
                    if (lb.IsHard)
                    {
                        target.Add(new LineBreak());
                    }
                    else
                    {
                        target.Add(CreateRun(" ", isBold, isItalic));
                    }
                    break;

                case EmphasisInline emphasis:
                {
                    skipNextLeadingSpace = false;
                    bool bold = isBold || emphasis.DelimiterCount >= 2;
                    bool italic = isItalic || emphasis.DelimiterCount == 1;
                    AppendInlines(target, emphasis, bold, italic);
                    break;
                }

                case CodeInline code:
                    skipNextLeadingSpace = false;
                    target.Add(new Run
                    {
                        Text = code.Content,
                        FontFamily = MonoFont,
                        Foreground = InlineCodeBrush
                    });
                    break;

                case LinkInline link:
                    skipNextLeadingSpace = false;
                    AppendLink(target, link, isBold, isItalic);
                    break;

                case AutolinkInline autolink:
                    skipNextLeadingSpace = false;
                    AddHyperlinkOrRun(target, autolink.Url, autolink.Url, isBold, isItalic);
                    break;

                case HtmlEntityInline entity:
                    skipNextLeadingSpace = false;
                    string decoded = WebUtility.HtmlDecode(entity.Transcoded.ToString());
                    if (!string.IsNullOrEmpty(decoded))
                    {
                        target.Add(CreateRun(decoded, isBold, isItalic));
                    }
                    break;

                case ContainerInline nested:
                    skipNextLeadingSpace = false;
                    AppendInlines(target, nested, isBold, isItalic);
                    break;
            }
        }
    }

    private static void AppendLink(InlineCollection target, LinkInline link, bool isBold, bool isItalic)
    {
        string label = CollectPlainText(link);
        if (string.IsNullOrWhiteSpace(label))
        {
            label = link.Url ?? string.Empty;
        }
        AddHyperlinkOrRun(target, label, link.Url, isBold, isItalic);
    }

    private static void AddHyperlinkOrRun(
        InlineCollection target,
        string label,
        string? url,
        bool isBold,
        bool isItalic)
    {
        if (!string.IsNullOrWhiteSpace(url)
            && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto))
        {
            var hyperlink = new Hyperlink
            {
                NavigateUri = uri,
                Foreground = NeonAccentBrush
            };
            hyperlink.Inlines.Add(CreateRun(label, isBold, isItalic));
            target.Add(hyperlink);
            return;
        }

        target.Add(CreateRun(label, isBold, isItalic));
    }

    private static string CollectPlainText(ContainerInline container)
    {
        var sb = new StringBuilder();
        foreach (Markdig.Syntax.Inlines.Inline inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    sb.Append(lit.Content.ToString());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
                case ContainerInline child:
                    sb.Append(CollectPlainText(child));
                    break;
            }
        }
        return sb.ToString();
    }

    private static Run CreateRun(string text, bool isBold, bool isItalic)
    {
        var run = new Run { Text = text };
        if (isBold)
        {
            run.FontWeight = FontWeights.SemiBold;
            run.Foreground = TextHeadingBrush;
        }
        if (isItalic)
        {
            run.FontStyle = global::Windows.UI.Text.FontStyle.Italic;
        }
        return run;
    }
}
