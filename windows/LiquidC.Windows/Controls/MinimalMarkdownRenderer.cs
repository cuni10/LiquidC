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
/// Renderizador minimalista de Markdown (CommonMark + listas de tareas) sobre un único RichTextBlock de WinUI 3,
/// permitiendo selección continua de todo el documento a través de títulos, listas, citas y saltos de línea.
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
    private static readonly SolidColorBrush DividerBrush = new(Color.FromArgb(64, 255, 255, 255));
    private static readonly FontFamily MonoFont = new("Consolas");

    public static string NormalizeLineEndings(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        return raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    public static FrameworkElement Build(string? rawMarkdown)
    {
        string normalized = NormalizeLineEndings(rawMarkdown).Trim();
        var rtb = new RichTextBlock
        {
            FontSize = 13,
            LineHeight = 20,
            Foreground = TextPrimaryBrush,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (string.IsNullOrEmpty(normalized) || normalized == "—")
        {
            var emptyParagraph = new Paragraph();
            emptyParagraph.Inlines.Add(new Run
            {
                Text = "Sin notas en Markdown para esta actividad.",
                FontSize = 12.5,
                Foreground = TextMutedBrush
            });
            rtb.Blocks.Add(emptyParagraph);
            return rtb;
        }

        MarkdownDocument doc = Markdown.Parse(normalized, Pipeline);
        RenderContainerBlocks(doc, rtb, listDepth: 0, quoteDepth: 0, listMarker: null);
        return rtb;
    }

    private static void RenderContainerBlocks(
        ContainerBlock container,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        Run? listMarker)
    {
        Run? pendingMarker = listMarker;

        foreach (MdBlock block in container)
        {
            RenderBlock(block, rtb, listDepth, quoteDepth, ref pendingMarker);
        }
    }

    private static void RenderBlock(
        MdBlock block,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref Run? pendingMarker)
    {
        switch (block)
        {
            case HeadingBlock heading:
                RenderHeading(heading, rtb, quoteDepth, ref pendingMarker);
                break;

            case ParagraphBlock paragraph:
                RenderParagraph(paragraph, rtb, listDepth, quoteDepth, ref pendingMarker);
                break;

            case ListBlock list:
                RenderList(list, rtb, listDepth, quoteDepth);
                pendingMarker = null;
                break;

            case QuoteBlock quote:
                RenderContainerBlocks(quote, rtb, listDepth, quoteDepth + 1, pendingMarker);
                pendingMarker = null;
                break;

            case CodeBlock codeBlock:
                RenderCodeBlock(codeBlock, rtb, listDepth, quoteDepth, ref pendingMarker);
                break;

            case ThematicBreakBlock:
            {
                var divider = new Paragraph
                {
                    Margin = new Thickness(ComputeLeftIndent(listDepth, quoteDepth), 4, 0, 8)
                };
                divider.Inlines.Add(new Run
                {
                    Text = "────────────────────────",
                    Foreground = DividerBrush
                });
                rtb.Blocks.Add(divider);
                pendingMarker = null;
                break;
            }

            case ContainerBlock nestedContainer:
                RenderContainerBlocks(nestedContainer, rtb, listDepth, quoteDepth, pendingMarker);
                pendingMarker = null;
                break;
        }
    }

    private static void RenderHeading(
        HeadingBlock heading,
        RichTextBlock rtb,
        int quoteDepth,
        ref Run? pendingMarker)
    {
        double fontSize = heading.Level switch
        {
            1 => 16.5,
            2 => 14.5,
            3 => 13.5,
            _ => 13.0
        };
        SolidColorBrush color = heading.Level == 2 ? NeonAccentBrush : TextHeadingBrush;

        var paragraph = new Paragraph
        {
            FontSize = fontSize,
            LineHeight = fontSize + 6.5,
            FontWeight = FontWeights.Bold,
            Foreground = color,
            Margin = new Thickness(ComputeLeftIndent(0, quoteDepth), rtb.Blocks.Count == 0 ? 0 : 10, 0, 4)
        };

        if (pendingMarker is not null)
        {
            paragraph.TextIndent = -14;
            paragraph.Inlines.Add(pendingMarker);
            pendingMarker = null;
        }

        if (quoteDepth > 0)
        {
            paragraph.Inlines.Add(CreateQuoteBarRun());
        }

        if (heading.Inline is not null)
        {
            AppendInlines(paragraph.Inlines, heading.Inline, isBold: true, isItalic: false);
        }

        rtb.Blocks.Add(paragraph);
    }

    private static void RenderParagraph(
        ParagraphBlock paragraphBlock,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref Run? pendingMarker)
    {
        double leftIndent = ComputeLeftIndent(listDepth, quoteDepth);
        var paragraph = new Paragraph
        {
            Margin = new Thickness(leftIndent, 0, 0, listDepth > 0 ? 4 : 6)
        };

        if (pendingMarker is not null)
        {
            paragraph.TextIndent = -14;
            paragraph.Inlines.Add(pendingMarker);
            pendingMarker = null;
        }

        if (quoteDepth > 0)
        {
            paragraph.Inlines.Add(CreateQuoteBarRun());
        }

        if (paragraphBlock.Inline is not null)
        {
            AppendInlines(paragraph.Inlines, paragraphBlock.Inline, isBold: false, isItalic: quoteDepth > 0);
        }

        rtb.Blocks.Add(paragraph);
    }

    private static void RenderList(ListBlock list, RichTextBlock rtb, int listDepth, int quoteDepth)
    {
        int index = 1;
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out int startNum) && startNum > 0)
        {
            index = startNum;
        }

        foreach (MdBlock child in list)
        {
            if (child is not ListItemBlock item) continue;

            TaskList? taskMark = FindLeadingTaskList(item);
            Run marker;
            if (taskMark is not null)
            {
                marker = new Run
                {
                    Text = taskMark.Checked ? "☑  " : "☐  ",
                    FontWeight = FontWeights.SemiBold,
                    Foreground = taskMark.Checked ? NeonAccentBrush : TextMutedBrush
                };
            }
            else
            {
                marker = new Run
                {
                    Text = list.IsOrdered ? $"{index}. " : "•  ",
                    FontWeight = list.IsOrdered ? FontWeights.SemiBold : FontWeights.Bold,
                    Foreground = NeonAccentBrush
                };
            }

            RenderContainerBlocks(item, rtb, listDepth + 1, quoteDepth, marker);
            index++;
        }
    }

    private static void RenderCodeBlock(
        CodeBlock codeBlock,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref Run? pendingMarker)
    {
        var paragraph = new Paragraph
        {
            FontFamily = MonoFont,
            FontSize = 12,
            LineHeight = 18,
            Foreground = InlineCodeBrush,
            Margin = new Thickness(ComputeLeftIndent(listDepth, quoteDepth) + 10, 2, 0, 8)
        };

        if (pendingMarker is not null)
        {
            paragraph.TextIndent = -14;
            paragraph.Inlines.Add(pendingMarker);
            pendingMarker = null;
        }

        var lines = codeBlock.Lines;
        int lineCount = lines.Count;
        while (lineCount > 0 && string.IsNullOrEmpty(lines.Lines[lineCount - 1].Slice.ToString()))
        {
            lineCount--;
        }

        for (int i = 0; i < lineCount; i++)
        {
            if (i > 0) paragraph.Inlines.Add(new LineBreak());
            paragraph.Inlines.Add(new Run { Text = lines.Lines[i].Slice.ToString() });
        }

        rtb.Blocks.Add(paragraph);
    }

    private static double ComputeLeftIndent(int listDepth, int quoteDepth)
    {
        double listIndent = listDepth > 0 ? 16 + (listDepth - 1) * 14 : 0;
        double quoteIndent = quoteDepth * 12;
        return listIndent + quoteIndent;
    }

    private static Run CreateQuoteBarRun()
        => new()
        {
            Text = "▎ ",
            FontWeight = FontWeights.Bold,
            Foreground = NeonAccentBrush
        };

    private static TaskList? FindLeadingTaskList(ListItemBlock item)
    {
        if (item.FirstOrDefault() is ParagraphBlock p && p.Inline?.FirstChild is TaskList tl)
        {
            return tl;
        }
        return null;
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
