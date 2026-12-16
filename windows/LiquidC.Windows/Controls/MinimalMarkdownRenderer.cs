using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Text;
using MdBlock = Markdig.Syntax.Block;
using XamlInline = Microsoft.UI.Xaml.Documents.Inline;

namespace LiquidC.Windows.Controls;

/// <summary>
/// Renderizador minimalista de Markdown (CommonMark + listas de tareas interactivas) sobre un único RichTextBlock de WinUI 3,
/// permitiendo selección continua de todo el documento y checkboxes interactivos con índice de línea exacto.
/// </summary>
public static class MinimalMarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseTaskLists()
        .UseAutoLinks()
        .UsePreciseSourceLocation()
        .Build();

    private static readonly Regex TaskLineRegex = new(
        @"^(\s*(?:[-*+]|\d+\.)\s+)\[([ xX])\](\s*.*)$",
        RegexOptions.Compiled);

    private static readonly SolidColorBrush TextPrimaryBrush = new(Color.FromArgb(255, 232, 236, 244));
    private static readonly SolidColorBrush TextHeadingBrush = new(Color.FromArgb(255, 245, 247, 250));
    private static readonly SolidColorBrush TextMutedBrush = new(Color.FromArgb(255, 148, 153, 166));
    private static readonly SolidColorBrush NeonAccentBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush DarkInkBrush = new(Color.FromArgb(255, 13, 14, 18));
    private static readonly SolidColorBrush TaskUncheckedBgBrush = new(Color.FromArgb(28, 255, 255, 255));
    private static readonly SolidColorBrush TaskUncheckedBorderBrush = new(Color.FromArgb(95, 255, 255, 255));
    private static readonly SolidColorBrush InlineCodeBrush = new(Color.FromArgb(255, 214, 255, 112));
    private static readonly SolidColorBrush DividerBrush = new(Color.FromArgb(64, 255, 255, 255));
    private static readonly FontFamily MonoFont = new("Consolas");

    public static string NormalizeLineEndings(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        return raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    public static string ToggleTaskAtLine(string? rawMarkdown, int lineIndex)
    {
        string normalized = NormalizeLineEndings(rawMarkdown);
        string[] lines = normalized.Split('\n');
        if (lineIndex < 0 || lineIndex >= lines.Length)
        {
            return normalized;
        }

        Match m = TaskLineRegex.Match(lines[lineIndex]);
        if (!m.Success)
        {
            return normalized;
        }

        string nextMark = m.Groups[2].Value == " " ? "x" : " ";
        lines[lineIndex] = $"{m.Groups[1].Value}[{nextMark}]{m.Groups[3].Value}";
        return string.Join('\n', lines);
    }

    public static FrameworkElement Build(
        string? rawMarkdown,
        Action<int>? onToggleTaskLine = null,
        Thickness? containerPadding = null,
        double minHeight = 0)
    {
        string normalized = NormalizeLineEndings(rawMarkdown);
        var rtb = new RichTextBlock
        {
            FontSize = 13,
            LineHeight = 20,
            Foreground = TextPrimaryBrush,
            SelectionHighlightColor = new SolidColorBrush(Color.FromArgb(115, 184, 245, 0)),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            UseSystemFocusVisuals = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = containerPadding ?? new Thickness(0)
        };

        var checkButtons = new List<Button>();

        if (string.IsNullOrWhiteSpace(normalized) || normalized.Trim() == "—")
        {
            var emptyParagraph = new Paragraph();
            emptyParagraph.Inlines.Add(new Run
            {
                Text = "Sin notas en Markdown para esta actividad.",
                FontSize = 12.5,
                Foreground = TextMutedBrush
            });
            rtb.Blocks.Add(emptyParagraph);
            return new MarkdownSelectionSurface(rtb, checkButtons, CollectLinkRuns(rtb.Blocks), minHeight);
        }

        // Parseamos sin recortar líneas iniciales para que los índices de línea de Markdig coincidan con Split('\n').
        MarkdownDocument doc = Markdown.Parse(normalized, Pipeline);
        RenderContainerBlocks(doc, rtb, listDepth: 0, quoteDepth: 0, listMarker: null, isTaskItem: false, isTaskChecked: false, onToggleTaskLine, checkButtons);
        return new MarkdownSelectionSurface(rtb, checkButtons, CollectLinkRuns(rtb.Blocks), minHeight);
    }

    private static Dictionary<Run, Uri> CollectLinkRuns(BlockCollection blocks)
    {
        var map = new Dictionary<Run, Uri>();
        foreach (Microsoft.UI.Xaml.Documents.Block block in blocks)
        {
            if (block is Paragraph p)
            {
                CollectLinksInInlines(p.Inlines, currentUri: null, map);
            }
        }
        return map;
    }

    private static void CollectLinksInInlines(InlineCollection inlines, Uri? currentUri, Dictionary<Run, Uri> map)
    {
        foreach (XamlInline inline in inlines)
        {
            if (inline is Hyperlink link && link.NavigateUri is Uri uri)
            {
                CollectLinksInInlines(link.Inlines, uri, map);
            }
            else if (inline is Span span)
            {
                CollectLinksInInlines(span.Inlines, currentUri, map);
            }
            else if (inline is Run run && currentUri is not null)
            {
                map[run] = currentUri;
            }
        }
    }

    private static void RenderContainerBlocks(
        ContainerBlock container,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        XamlInline? listMarker,
        bool isTaskItem,
        bool isTaskChecked,
        Action<int>? onToggleTaskLine,
        List<Button> checkButtons)
    {
        XamlInline? pendingMarker = listMarker;
        bool pendingTaskItem = isTaskItem;
        bool pendingChecked = isTaskChecked;

        foreach (MdBlock block in container)
        {
            RenderBlock(block, rtb, listDepth, quoteDepth, ref pendingMarker, ref pendingTaskItem, ref pendingChecked, onToggleTaskLine, checkButtons);
        }
    }

    private static void RenderBlock(
        MdBlock block,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref XamlInline? pendingMarker,
        ref bool pendingTaskItem,
        ref bool pendingChecked,
        Action<int>? onToggleTaskLine,
        List<Button> checkButtons)
    {
        switch (block)
        {
            case HeadingBlock heading:
                RenderHeading(heading, rtb, quoteDepth, ref pendingMarker);
                pendingTaskItem = false;
                pendingChecked = false;
                break;

            case ParagraphBlock paragraph:
                RenderParagraph(paragraph, rtb, listDepth, quoteDepth, ref pendingMarker, ref pendingTaskItem, ref pendingChecked);
                break;

            case ListBlock list:
                RenderList(list, rtb, listDepth, quoteDepth, onToggleTaskLine, checkButtons);
                pendingMarker = null;
                pendingTaskItem = false;
                pendingChecked = false;
                break;

            case QuoteBlock quote:
                RenderContainerBlocks(quote, rtb, listDepth, quoteDepth + 1, pendingMarker, pendingTaskItem, pendingChecked, onToggleTaskLine, checkButtons);
                pendingMarker = null;
                pendingTaskItem = false;
                pendingChecked = false;
                break;

            case CodeBlock codeBlock:
                RenderCodeBlock(codeBlock, rtb, listDepth, quoteDepth, ref pendingMarker);
                pendingTaskItem = false;
                pendingChecked = false;
                break;

            case ThematicBreakBlock:
            {
                var divider = new Paragraph
                {
                    Margin = new Thickness(ComputeLeftIndent(listDepth, quoteDepth, isTaskItem: false), 4, 0, 8)
                };
                divider.Inlines.Add(new Run
                {
                    Text = "────────────────────────",
                    Foreground = DividerBrush
                });
                rtb.Blocks.Add(divider);
                pendingMarker = null;
                pendingTaskItem = false;
                pendingChecked = false;
                break;
            }

            case ContainerBlock nestedContainer:
                RenderContainerBlocks(nestedContainer, rtb, listDepth, quoteDepth, pendingMarker, pendingTaskItem, pendingChecked, onToggleTaskLine, checkButtons);
                pendingMarker = null;
                pendingTaskItem = false;
                pendingChecked = false;
                break;
        }
    }

    private static void RenderHeading(
        HeadingBlock heading,
        RichTextBlock rtb,
        int quoteDepth,
        ref XamlInline? pendingMarker)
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
            Margin = new Thickness(ComputeLeftIndent(0, quoteDepth, isTaskItem: false), rtb.Blocks.Count == 0 ? 0 : 10, 0, 4)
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
            AppendInlines(paragraph.Inlines, heading.Inline, isBold: true, isItalic: false, isCheckedTask: false);
        }

        rtb.Blocks.Add(paragraph);
    }

    private static void RenderParagraph(
        ParagraphBlock paragraphBlock,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref XamlInline? pendingMarker,
        ref bool pendingTaskItem,
        ref bool pendingChecked)
    {
        bool taskItem = pendingTaskItem;
        bool checkedTask = pendingChecked;
        pendingTaskItem = false;
        pendingChecked = false;

        double leftIndent = ComputeLeftIndent(listDepth, quoteDepth, isTaskItem: taskItem);
        var paragraph = new Paragraph
        {
            Margin = new Thickness(leftIndent, 0, 0, listDepth > 0 ? 5 : 6)
        };

        if (pendingMarker is not null)
        {
            paragraph.TextIndent = taskItem ? -24 : -14;
            paragraph.Inlines.Add(pendingMarker);
            pendingMarker = null;
        }

        if (quoteDepth > 0)
        {
            paragraph.Inlines.Add(CreateQuoteBarRun());
        }

        if (paragraphBlock.Inline is not null)
        {
            AppendInlines(paragraph.Inlines, paragraphBlock.Inline, isBold: false, isItalic: quoteDepth > 0, isCheckedTask: checkedTask);
        }

        rtb.Blocks.Add(paragraph);
    }

    private static void RenderList(
        ListBlock list,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        Action<int>? onToggleTaskLine,
        List<Button> checkButtons)
    {
        int index = 1;
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out int startNum) && startNum > 0)
        {
            index = startNum;
        }

        foreach (MdBlock child in list)
        {
            if (child is not ListItemBlock item) continue;

            (TaskList Task, int Line)? foundTask = FindLeadingTaskList(item);
            XamlInline marker;
            bool isTaskItem = false;
            bool isChecked = false;

            if (foundTask is { } taskInfo)
            {
                isTaskItem = true;
                isChecked = taskInfo.Task.Checked;
                int taskLine = taskInfo.Line;

                var checkGrid = new Grid
                {
                    Width = 16,
                    Height = 16,
                    UseLayoutRounding = false
                };
                checkGrid.Children.Add(new Rectangle
                {
                    Margin = new Thickness(0.5),
                    RadiusX = 4.5,
                    RadiusY = 4.5,
                    Fill = isChecked ? NeonAccentBrush : TaskUncheckedBgBrush,
                    Stroke = isChecked ? NeonAccentBrush : TaskUncheckedBorderBrush,
                    StrokeThickness = 1.25,
                    UseLayoutRounding = false
                });
                if (isChecked)
                {
                    checkGrid.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
                    {
                        Width = 10,
                        Height = 10,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), "M1.5 5.2L4.0 7.7L8.6 2.3"),
                        Stroke = DarkInkBrush,
                        StrokeThickness = 1.75,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round,
                        UseLayoutRounding = true
                    });
                }

                var checkButton = new Button
                {
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(0, 0, 7, -3),
                    Style = (Style)Application.Current.Resources["TransparentFlatButtonStyle"],
                    IsEnabled = onToggleTaskLine is not null,
                    VerticalAlignment = VerticalAlignment.Center,
                    Content = checkGrid
                };
                if (onToggleTaskLine is not null)
                {
                    checkButton.Click += (_, _) => onToggleTaskLine(taskLine);
                }
                checkButtons.Add(checkButton);
                marker = new InlineUIContainer { Child = checkButton };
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

            RenderContainerBlocks(item, rtb, listDepth + 1, quoteDepth, marker, isTaskItem, isChecked, onToggleTaskLine, checkButtons);
            index++;
        }
    }

    private static void RenderCodeBlock(
        CodeBlock codeBlock,
        RichTextBlock rtb,
        int listDepth,
        int quoteDepth,
        ref XamlInline? pendingMarker)
    {
        var paragraph = new Paragraph
        {
            FontFamily = MonoFont,
            FontSize = 12,
            LineHeight = 18,
            Foreground = InlineCodeBrush,
            Margin = new Thickness(ComputeLeftIndent(listDepth, quoteDepth, isTaskItem: false) + 10, 2, 0, 8)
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

    private static double ComputeLeftIndent(int listDepth, int quoteDepth, bool isTaskItem)
    {
        double baseListIndent = isTaskItem ? 24 : 16;
        double listIndent = listDepth > 0 ? baseListIndent + (listDepth - 1) * 14 : 0;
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

    private static (TaskList Task, int Line)? FindLeadingTaskList(ListItemBlock item)
    {
        if (item.FirstOrDefault() is ParagraphBlock p && p.Inline?.FirstChild is TaskList tl)
        {
            return (tl, p.Line);
        }
        return null;
    }

    private static void AppendInlines(
        InlineCollection target,
        ContainerInline container,
        bool isBold,
        bool isItalic,
        bool isCheckedTask)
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
                        target.Add(CreateRun(text, isBold, isItalic, isCheckedTask));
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
                        target.Add(CreateRun(" ", isBold, isItalic, isCheckedTask));
                    }
                    break;

                case EmphasisInline emphasis:
                {
                    skipNextLeadingSpace = false;
                    bool bold = isBold || emphasis.DelimiterCount >= 2;
                    bool italic = isItalic || emphasis.DelimiterCount == 1;
                    AppendInlines(target, emphasis, bold, italic, isCheckedTask);
                    break;
                }

                case CodeInline code:
                    skipNextLeadingSpace = false;
                    target.Add(new Run
                    {
                        Text = code.Content,
                        FontFamily = MonoFont,
                        Foreground = isCheckedTask ? TextMutedBrush : InlineCodeBrush,
                        TextDecorations = isCheckedTask
                            ? global::Windows.UI.Text.TextDecorations.Strikethrough
                            : global::Windows.UI.Text.TextDecorations.None
                    });
                    break;

                case LinkInline link:
                    skipNextLeadingSpace = false;
                    AppendLink(target, link, isBold, isItalic, isCheckedTask);
                    break;

                case AutolinkInline autolink:
                    skipNextLeadingSpace = false;
                    AddHyperlinkOrRun(target, autolink.Url, autolink.Url, isBold, isItalic, isCheckedTask);
                    break;

                case HtmlEntityInline entity:
                    skipNextLeadingSpace = false;
                    string decoded = WebUtility.HtmlDecode(entity.Transcoded.ToString());
                    if (!string.IsNullOrEmpty(decoded))
                    {
                        target.Add(CreateRun(decoded, isBold, isItalic, isCheckedTask));
                    }
                    break;

                case ContainerInline nested:
                    skipNextLeadingSpace = false;
                    AppendInlines(target, nested, isBold, isItalic, isCheckedTask);
                    break;
            }
        }
    }

    private static void AppendLink(InlineCollection target, LinkInline link, bool isBold, bool isItalic, bool isCheckedTask)
    {
        string label = CollectPlainText(link);
        if (string.IsNullOrWhiteSpace(label))
        {
            label = link.Url ?? string.Empty;
        }
        AddHyperlinkOrRun(target, label, link.Url, isBold, isItalic, isCheckedTask);
    }

    private static void AddHyperlinkOrRun(
        InlineCollection target,
        string label,
        string? url,
        bool isBold,
        bool isItalic,
        bool isCheckedTask)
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
            hyperlink.Inlines.Add(CreateRun(label, isBold, isItalic, isCheckedTask));
            target.Add(hyperlink);
            return;
        }

        target.Add(CreateRun(label, isBold, isItalic, isCheckedTask));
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

    private static Run CreateRun(string text, bool isBold, bool isItalic, bool isCheckedTask)
    {
        var run = new Run { Text = text };
        if (isCheckedTask)
        {
            run.Foreground = TextMutedBrush;
            run.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
        }
        else if (isBold)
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

/// <summary>
/// Contenedor completo para Markdown con selección continua estilo terminal desde cualquier punto del panel
/// manteniendo el cursor de flecha en espacios vacíos y mostrando el cursor I (IBeam) únicamente sobre glifos de texto.
/// </summary>
public sealed class MarkdownSelectionSurface : Grid
{
    private enum CursorKind
    {
        Arrow,
        IBeam,
        Hand
    }

    private sealed class ArrowHitPanel : Grid
    {
        private readonly InputSystemCursor _arrowCursor = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
        private readonly InputSystemCursor _iBeamCursor = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
        private readonly InputSystemCursor _handCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
        private CursorKind _currentCursor = CursorKind.Arrow;

        public ArrowHitPanel()
        {
            Background = new SolidColorBrush(Colors.Transparent);
            ProtectedCursor = _arrowCursor;
        }

        public void SetCursorKind(CursorKind kind)
        {
            if (_currentCursor == kind) return;
            _currentCursor = kind;
            ProtectedCursor = kind switch
            {
                CursorKind.IBeam => _iBeamCursor,
                CursorKind.Hand => _handCursor,
                _ => _arrowCursor
            };
        }
    }

    private readonly RichTextBlock _rtb;
    private readonly IReadOnlyList<Button> _checkButtons;
    private readonly IReadOnlyDictionary<Run, Uri> _linkRuns;
    private readonly ArrowHitPanel _arrowOverlay;
    private TextPointer? _dragAnchor;
    private Point _pressPointInSurface;
    private Uri? _pressedLinkUri;
    private bool _isDragging;
    private bool _hasDragged;

    public MarkdownSelectionSurface(
        RichTextBlock rtb,
        IReadOnlyList<Button> checkButtons,
        IReadOnlyDictionary<Run, Uri> linkRuns,
        double minHeight)
    {
        _rtb = rtb;
        _checkButtons = checkButtons;
        _linkRuns = linkRuns;

        Background = new SolidColorBrush(Colors.Transparent);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        MinHeight = minHeight;
        IsTabStop = false;
        UseSystemFocusVisuals = false;

        _arrowOverlay = new ArrowHitPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = true
        };

        Children.Add(_rtb);
        Children.Add(_arrowOverlay);

        // Si el puntero entra/sale de un checkbox interactivo, restauramos la capa unificada al salir.
        AddHandler(PointerMovedEvent, new PointerEventHandler(OnSurfacePointerMovedMonitor), handledEventsToo: true);
        _arrowOverlay.PointerPressed += OnOverlayPointerPressed;
        _arrowOverlay.PointerMoved += OnOverlayPointerMoved;
        _arrowOverlay.PointerReleased += OnOverlayPointerEnded;
        _arrowOverlay.PointerCanceled += OnOverlayPointerEnded;
        _arrowOverlay.PointerCaptureLost += OnOverlayPointerEnded;
        _arrowOverlay.PointerExited += OnOverlayPointerExited;
        _arrowOverlay.RightTapped += OnOverlayRightTapped;
        AddHandler(KeyDownEvent, new KeyEventHandler(OnSurfaceKeyDown), handledEventsToo: true);
    }

    private void OnSurfacePointerMovedMonitor(object sender, PointerRoutedEventArgs e)
    {
        if (!IsLoaded || _isDragging) return;

        try
        {
            bool overCheckbox = IsOverAnyCheckButton(e);
            bool wasHiddenForCheckbox = !_arrowOverlay.IsHitTestVisible;
            if (_arrowOverlay.IsHitTestVisible == overCheckbox)
            {
                _arrowOverlay.IsHitTestVisible = !overCheckbox;
            }
            if (overCheckbox)
            {
                _arrowOverlay.SetCursorKind(CursorKind.Arrow);
            }
            else if (wasHiddenForCheckbox)
            {
                UpdateHoverCursor(e);
            }
        }
        catch
        {
            _arrowOverlay.IsHitTestVisible = true;
        }
    }

    private bool IsOverAnyCheckButton(PointerRoutedEventArgs e)
    {
        foreach (Button btn in _checkButtons)
        {
            if (!btn.IsLoaded) continue;
            Point pBtn = e.GetCurrentPoint(btn).Position;
            if (pBtn.X >= 0 && pBtn.X <= btn.ActualWidth &&
                pBtn.Y >= 0 && pBtn.Y <= btn.ActualHeight)
            {
                return true;
            }
        }
        return false;
    }

    private void OnOverlayPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            _arrowOverlay.SetCursorKind(CursorKind.Arrow);
        }
    }

    private void OnOverlayPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        try
        {
            if (IsOverAnyCheckButton(e))
            {
                _arrowOverlay.IsHitTestVisible = false;
                return;
            }

            var props = e.GetCurrentPoint(_arrowOverlay).Properties;
            if (!props.IsLeftButtonPressed) return;

            _isDragging = true;
            _hasDragged = false;
            _pressPointInSurface = e.GetCurrentPoint(this).Position;
            Point ptInRtb = e.GetCurrentPoint(_rtb).Position;

            _rtb.Focus(FocusState.Programmatic);
            _arrowOverlay.CapturePointer(e.Pointer);

            _pressedLinkUri = TryResolveHyperlinkUri(_rtb, ptInRtb);
            _dragAnchor = ResolveNearestTextPointer(_rtb, ptInRtb);
            if (_dragAnchor is not null)
            {
                _rtb.Select(_dragAnchor, _dragAnchor);
            }
            e.Handled = true;
        }
        catch
        {
            _isDragging = false;
            _hasDragged = false;
            _pressedLinkUri = null;
            _dragAnchor = null;
            try { _arrowOverlay.ReleasePointerCaptures(); } catch { }
        }
    }

    private void OnOverlayPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            UpdateHoverCursor(e);
            return;
        }

        if (_dragAnchor is null) return;

        try
        {
            Point ptSurface = e.GetCurrentPoint(this).Position;
            if (!_hasDragged &&
                (Math.Abs(ptSurface.X - _pressPointInSurface.X) >= 3.0 ||
                 Math.Abs(ptSurface.Y - _pressPointInSurface.Y) >= 3.0))
            {
                _hasDragged = true;
                _arrowOverlay.SetCursorKind(CursorKind.IBeam);
            }

            AutoScrollIfNeeded(e);

            TextPointer? current = ResolveNearestTextPointer(_rtb, e.GetCurrentPoint(_rtb).Position);
            if (current is not null)
            {
                SelectOrdered(_rtb, _dragAnchor, current);
            }
            e.Handled = true;
        }
        catch
        {
            // Ignorar posiciones transitorias durante re-layout o arrastre rápido
        }
    }

    private void OnOverlayPointerEnded(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging) return;

        bool wasClickOnly = !_hasDragged;
        Uri? pendingLink = _pressedLinkUri;

        _isDragging = false;
        _hasDragged = false;
        _pressedLinkUri = null;
        _dragAnchor = null;
        try { _arrowOverlay.ReleasePointerCaptures(); } catch { }

        if (wasClickOnly && pendingLink is not null)
        {
            _ = Launcher.LaunchUriAsync(pendingLink);
        }

        UpdateHoverCursor(e);
    }

    private void UpdateHoverCursor(PointerRoutedEventArgs e)
    {
        if (!IsLoaded) return;

        try
        {
            if (IsOverAnyCheckButton(e))
            {
                _arrowOverlay.SetCursorKind(CursorKind.Arrow);
                return;
            }

            Point pRtb = e.GetCurrentPoint(_rtb).Position;
            if (!IsPointDirectlyOverTextGlyph(_rtb, pRtb))
            {
                _arrowOverlay.SetCursorKind(CursorKind.Arrow);
                return;
            }

            _arrowOverlay.SetCursorKind(TryResolveHyperlinkUri(_rtb, pRtb) is not null
                ? CursorKind.Hand
                : CursorKind.IBeam);
        }
        catch
        {
            _arrowOverlay.SetCursorKind(CursorKind.Arrow);
        }
    }

    private Uri? TryResolveHyperlinkUri(RichTextBlock rtb, Point ptInRtb)
    {
        if (_linkRuns.Count == 0 || !IsPointDirectlyOverTextGlyph(rtb, ptInRtb))
        {
            return null;
        }

        try
        {
            TextPointer? tp = rtb.GetPositionFromPoint(ptInRtb);
            if (tp?.Parent is Run run && _linkRuns.TryGetValue(run, out Uri? uri))
            {
                return uri;
            }
        }
        catch
        {
        }

        return null;
    }

    private void AutoScrollIfNeeded(PointerRoutedEventArgs e)
    {
        ScrollViewer? sv = FindParentScrollViewer();
        if (sv is null || sv.ScrollableHeight <= 1.0) return;

        Point pSv = e.GetCurrentPoint(sv).Position;
        const double topZone = 68.0;
        const double bottomZonePadding = 16.0;

        if (pSv.Y < topZone && sv.VerticalOffset > 0)
        {
            double delta = Math.Clamp((topZone - pSv.Y) * 0.35, 4.0, 26.0);
            sv.ChangeView(null, Math.Max(0.0, sv.VerticalOffset - delta), null, disableAnimation: true);
        }
        else if (pSv.Y > sv.ViewportHeight - bottomZonePadding && sv.VerticalOffset < sv.ScrollableHeight)
        {
            double delta = Math.Clamp((pSv.Y - (sv.ViewportHeight - bottomZonePadding)) * 0.35, 4.0, 26.0);
            sv.ChangeView(null, Math.Min(sv.ScrollableHeight, sv.VerticalOffset + delta), null, disableAnimation: true);
        }
    }

    private ScrollViewer? FindParentScrollViewer()
    {
        DependencyObject? cur = VisualTreeHelper.GetParent(this);
        while (cur is not null)
        {
            if (cur is ScrollViewer sv)
            {
                return sv;
            }
            cur = VisualTreeHelper.GetParent(cur);
        }
        return null;
    }

    private void OnOverlayRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var flyout = new MenuFlyout();
        if (!string.IsNullOrEmpty(_rtb.SelectedText))
        {
            var copyItem = new MenuFlyoutItem { Text = "Copiar" };
            copyItem.Click += (_, _) => CopySelectionToClipboard();
            flyout.Items.Add(copyItem);
        }

        var selectAllItem = new MenuFlyoutItem { Text = "Seleccionar todo" };
        selectAllItem.Click += (_, _) =>
        {
            try
            {
                _rtb.Focus(FocusState.Programmatic);
                SelectOrdered(_rtb, _rtb.ContentStart, _rtb.ContentEnd);
            }
            catch
            {
            }
        };
        flyout.Items.Add(selectAllItem);
        flyout.ShowAt(_arrowOverlay, e.GetPosition(_arrowOverlay));
        e.Handled = true;
    }

    private void OnSurfaceKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        if (!ctrl) return;

        if (e.Key == VirtualKey.C && !string.IsNullOrEmpty(_rtb.SelectedText))
        {
            CopySelectionToClipboard();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.A)
        {
            try
            {
                _rtb.Focus(FocusState.Programmatic);
                SelectOrdered(_rtb, _rtb.ContentStart, _rtb.ContentEnd);
                e.Handled = true;
            }
            catch
            {
            }
        }
    }

    private void CopySelectionToClipboard()
    {
        if (string.IsNullOrEmpty(_rtb.SelectedText)) return;
        var pkg = new DataPackage();
        pkg.SetText(_rtb.SelectedText);
        Clipboard.SetContent(pkg);
    }

    private static void SelectOrdered(RichTextBlock rtb, TextPointer anchor, TextPointer current)
    {
        TextPointer first = anchor;
        TextPointer second = current;

        try
        {
            Rect rA = anchor.GetCharacterRect(LogicalDirection.Forward);
            Rect rB = current.GetCharacterRect(LogicalDirection.Forward);

            if (Math.Abs(rA.Top - rB.Top) > 2.5)
            {
                if (rA.Top > rB.Top)
                {
                    first = current;
                    second = anchor;
                }
            }
            else if (Math.Abs(rA.Left - rB.Left) > 0.5)
            {
                if (rA.Left > rB.Left)
                {
                    first = current;
                    second = anchor;
                }
            }
            else if (anchor.Offset > current.Offset)
            {
                first = current;
                second = anchor;
            }
        }
        catch
        {
        }

        try
        {
            rtb.Select(first, second);
        }
        catch
        {
            try
            {
                rtb.Select(second, first);
            }
            catch
            {
            }
        }
    }

    private static TextPointer? ResolveNearestTextPointer(RichTextBlock rtb, Point ptInRtb)
    {
        if (!rtb.IsLoaded || rtb.Blocks.Count == 0 || rtb.ActualWidth <= 2 || rtb.ActualHeight <= 2)
        {
            return null;
        }

        try
        {
            if (ptInRtb.Y < 0)
            {
                return GetSafeBoundaryPointer(rtb, atStart: true) ?? rtb.GetPositionFromPoint(new Point(1.0, 1.0));
            }
            if (ptInRtb.Y > rtb.ActualHeight)
            {
                return GetSafeBoundaryPointer(rtb, atStart: false)
                    ?? rtb.GetPositionFromPoint(new Point(Math.Max(1.0, rtb.ActualWidth - 2.0), Math.Max(1.0, rtb.ActualHeight - 2.0)));
            }

            double clampedX = Math.Clamp(ptInRtb.X, 1.0, Math.Max(1.0, rtb.ActualWidth - 2.0));
            double clampedY = Math.Clamp(ptInRtb.Y, 1.0, Math.Max(1.0, rtb.ActualHeight - 2.0));
            return rtb.GetPositionFromPoint(new Point(clampedX, clampedY));
        }
        catch
        {
            return null;
        }
    }

    private static TextPointer? GetSafeBoundaryPointer(RichTextBlock rtb, bool atStart)
    {
        try
        {
            if (rtb.Blocks.Count == 0) return atStart ? rtb.ContentStart : rtb.ContentEnd;
            Microsoft.UI.Xaml.Documents.Block targetBlock = atStart ? rtb.Blocks[0] : rtb.Blocks[rtb.Blocks.Count - 1];
            if (targetBlock is Paragraph p)
            {
                return atStart ? p.ContentStart : p.ContentEnd;
            }
            return atStart ? rtb.ContentStart : rtb.ContentEnd;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPointDirectlyOverTextGlyph(RichTextBlock rtb, Point ptInRtb)
    {
        if (rtb.Blocks.Count == 0 ||
            ptInRtb.X < 0 || ptInRtb.Y < 0 ||
            ptInRtb.X > rtb.ActualWidth || ptInRtb.Y > rtb.ActualHeight)
        {
            return false;
        }

        try
        {
            TextPointer? tp = rtb.GetPositionFromPoint(ptInRtb);
            if (tp is null) return false;

            Rect fwd = tp.GetCharacterRect(LogicalDirection.Forward);
            double fwdTop = fwd.Height > 4.0 ? fwd.Top + 1.0 : fwd.Top;
            double fwdBottom = fwd.Height > 4.0 ? fwd.Bottom - 1.0 : fwd.Bottom;
            for (int step = 1; step <= 4; step++)
            {
                TextPointer? next = tp.GetPositionAtOffset(step, LogicalDirection.Forward);
                if (next is null) break;
                Rect nextRect = next.GetCharacterRect(LogicalDirection.Forward);
                if (Math.Abs(nextRect.Top - fwd.Top) < 5.0 && nextRect.Left > fwd.Left + 0.5)
                {
                    if (ptInRtb.Y >= fwdTop && ptInRtb.Y <= fwdBottom &&
                        ptInRtb.X >= fwd.Left - 0.5 && ptInRtb.X <= nextRect.Left + 0.5)
                    {
                        return true;
                    }
                    break;
                }
            }

            Rect bwd = tp.GetCharacterRect(LogicalDirection.Backward);
            double bwdTop = bwd.Height > 4.0 ? bwd.Top + 1.0 : bwd.Top;
            double bwdBottom = bwd.Height > 4.0 ? bwd.Bottom - 1.0 : bwd.Bottom;
            for (int step = -1; step >= -4; step--)
            {
                TextPointer? prev = tp.GetPositionAtOffset(step, LogicalDirection.Backward);
                if (prev is null) break;
                Rect prevRect = prev.GetCharacterRect(LogicalDirection.Backward);
                if (Math.Abs(prevRect.Top - bwd.Top) < 5.0 && prevRect.Left < bwd.Left - 0.5)
                {
                    if (ptInRtb.Y >= bwdTop && ptInRtb.Y <= bwdBottom &&
                        ptInRtb.X >= prevRect.Left - 0.5 && ptInRtb.X <= bwd.Left + 0.5)
                    {
                        return true;
                    }
                    break;
                }
            }
        }
        catch
        {
            // Ignorar posiciones fuera de rango durante re-layout rápido
        }

        return false;
    }
}
