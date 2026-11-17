using System.Numerics;
using LiquidC.Windows.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace LiquidC.Windows.Controls;

/// <summary>
/// Renderizador GPU de la grilla de actividad (40 semanas x 7 días) mediante Microsoft.UI.Composition
/// ShapeVisual + CompositionRoundedRectangleGeometry para lograr esquinas perfectamente suavizadas sin
/// dientes de sierra, tamaño automático exacto en MeasureOverride (cero desbordamiento de fila 7 y cero
/// doble pase de layout en Resize) y hit-testing O(1).
/// </summary>
public sealed class ActivityMatrixPanel : Panel
{
    private const int Cols = DashboardViewModel.DesktopGridWeeks; // 40
    private const int Rows = DashboardViewModel.DaysPerWeek;      // 7
    private const double Gap = 4.5;
    private const double OuterPad = 2.5;

    private static readonly Color NeonLime = Color.FromArgb(255, 184, 245, 0);
    private static readonly Color DarkGap = Color.FromArgb(245, 13, 14, 18);
    private static readonly Color FutureBase = Color.FromArgb(105, 30, 33, 41);
    private static readonly Color EmptyPastBase = Color.FromArgb(255, 44, 48, 61);
    private static readonly Color Level1Base = Color.FromArgb(90, 184, 245, 0);
    private static readonly Color Level2Base = Color.FromArgb(148, 184, 245, 0);
    private static readonly Color Level3Base = Color.FromArgb(204, 184, 245, 0);
    private static readonly Color Level4Base = Color.FromArgb(255, 184, 245, 0);

    private readonly Border _surfaceHost;
    private readonly TextBlock[] _dayLetters = new TextBlock[Rows];

    private Compositor? _compositor;
    private ShapeVisual? _shapeVisual;
    private readonly CompositionRoundedRectangleGeometry[] _cellGeos = new CompositionRoundedRectangleGeometry[Cols * Rows];
    private readonly CompositionSpriteShape[] _cellShapes = new CompositionSpriteShape[Cols * Rows];

    private CompositionRoundedRectangleGeometry? _todayGeo;
    private CompositionSpriteShape? _todayShape;

    private CompositionRoundedRectangleGeometry? _hoverGeo;
    private CompositionSpriteShape? _hoverShape;

    private CompositionRoundedRectangleGeometry? _selContrastGeo;
    private CompositionSpriteShape? _selContrastShape;
    private CompositionRoundedRectangleGeometry? _selRingGeo;
    private CompositionSpriteShape? _selRingShape;

    private readonly Dictionary<uint, CompositionColorBrush> _brushCache = new();
    private CompositionColorBrush? _todayBrush;
    private CompositionColorBrush? _hoverBrush;
    private CompositionColorBrush? _selRingBrush;
    private CompositionColorBrush? _selContrastBrush;

    private GridCellViewModel[]? _cells;
    private double _lastCellSize = 22.0;
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private int _lastTooltipIndex = -1;

    public event Action<GridCellViewModel>? CellTapped;

    public ActivityMatrixPanel()
    {
        Background = new SolidColorBrush(Colors.Transparent);
        UseLayoutRounding = true;

        _surfaceHost = new Border
        {
            IsHitTestVisible = false,
            Background = new SolidColorBrush(Colors.Transparent)
        };
        Children.Add(_surfaceHost);

        for (int r = 0; r < Rows; r++)
        {
            var tb = new TextBlock
            {
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                IsHitTestVisible = false,
                UseLayoutRounding = true
            };
            _dayLetters[r] = tb;
            Children.Add(tb);
        }

        Loaded += (_, _) =>
        {
            EnsureCompositionInitialized();
            UpdateShapesAppearance();
            InvalidateArrange();
        };

        PointerMoved += OnPanelPointerMoved;
        PointerExited += OnPanelPointerExited;
        PointerPressed += OnPanelPointerPressed;
        PointerReleased += OnPanelPointerReleased;
    }

    public void UpdateCells(GridCellViewModel[] cells)
    {
        _cells = cells;
        UpdateShapesAppearance();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) || availableSize.Width <= 0
            ? 1036.0
            : availableSize.Width;

        double usableW = Math.Max(160.0, w - OuterPad * 2.0);
        double cellSize = Math.Max(4.0, (usableW - (Cols - 1) * Gap) / Cols);
        double totalHeight = OuterPad * 2.0 + cellSize * Rows + (Rows - 1) * Gap;

        _surfaceHost.Measure(new Size(w, totalHeight));

        double letterFont = Math.Clamp(cellSize * 0.40, 7.5, 11.0);
        for (int r = 0; r < Rows; r++)
        {
            if (Math.Abs(_dayLetters[r].FontSize - letterFont) > 0.25)
            {
                _dayLetters[r].FontSize = letterFont;
            }
            _dayLetters[r].Measure(new Size(cellSize, cellSize));
        }

        return new Size(w, Math.Ceiling(totalHeight));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        EnsureCompositionInitialized();

        double w = finalSize.Width > 0 ? finalSize.Width : 1036.0;
        double usableW = Math.Max(160.0, w - OuterPad * 2.0);
        double cellSize = Math.Max(4.0, (usableW - (Cols - 1) * Gap) / Cols);
        double pitch = cellSize + Gap;
        double totalHeight = OuterPad * 2.0 + cellSize * Rows + (Rows - 1) * Gap;
        _lastCellSize = cellSize;

        _surfaceHost.Arrange(new Rect(0, 0, w, totalHeight));

        if (_shapeVisual is not null)
        {
            _shapeVisual.Size = new Vector2((float)w, (float)totalHeight);

            float fCell = (float)cellSize;
            float fCorner = Math.Clamp(fCell * 0.24f, 3.5f, 7.0f);
            Vector2 sizeVec = new(fCell, fCell);
            Vector2 cornerVec = new(fCorner, fCorner);

            for (int col = 0; col < Cols; col++)
            {
                float x = (float)(OuterPad + col * pitch);
                for (int row = 0; row < Rows; row++)
                {
                    int idx = col * Rows + row;
                    float y = (float)(OuterPad + row * pitch);
                    CompositionRoundedRectangleGeometry geo = _cellGeos[idx];
                    geo.Offset = new Vector2(x, y);
                    geo.Size = sizeVec;
                    geo.CornerRadius = cornerVec;
                }
            }

            UpdateSpecialOverlayGeometries(cellSize, pitch, fCorner);
        }

        int lastCol = Cols - 1;
        double letterX = OuterPad + lastCol * pitch;
        for (int row = 0; row < Rows; row++)
        {
            TextBlock tb = _dayLetters[row];
            double letterY = OuterPad + row * pitch;
            double topOffset = Math.Max(0, (cellSize - tb.DesiredSize.Height) * 0.5);
            tb.Arrange(new Rect(letterX, letterY + topOffset, cellSize, tb.DesiredSize.Height));
        }

        return new Size(w, Math.Ceiling(totalHeight));
    }

    private void EnsureCompositionInitialized()
    {
        if (_shapeVisual is not null) return;

        Visual hostVisual = ElementCompositionPreview.GetElementVisual(_surfaceHost);
        _compositor = hostVisual.Compositor;
        _shapeVisual = _compositor.CreateShapeVisual();

        _todayBrush = _compositor.CreateColorBrush(Color.FromArgb(145, 184, 245, 0));
        _hoverBrush = _compositor.CreateColorBrush(Color.FromArgb(170, 242, 244, 247));
        _selRingBrush = _compositor.CreateColorBrush(NeonLime);
        _selContrastBrush = _compositor.CreateColorBrush(DarkGap);

        for (int i = 0; i < _cellShapes.Length; i++)
        {
            var geo = _compositor.CreateRoundedRectangleGeometry();
            var shape = _compositor.CreateSpriteShape(geo);
            _cellGeos[i] = geo;
            _cellShapes[i] = shape;
            _shapeVisual.Shapes.Add(shape);
        }

        _todayGeo = _compositor.CreateRoundedRectangleGeometry();
        _todayShape = _compositor.CreateSpriteShape(_todayGeo);
        _todayShape.StrokeBrush = _todayBrush;
        _todayShape.StrokeThickness = 1.4f;
        _shapeVisual.Shapes.Add(_todayShape);

        _hoverGeo = _compositor.CreateRoundedRectangleGeometry();
        _hoverShape = _compositor.CreateSpriteShape(_hoverGeo);
        _hoverShape.StrokeBrush = _hoverBrush;
        _hoverShape.StrokeThickness = 1.4f;
        _shapeVisual.Shapes.Add(_hoverShape);

        _selContrastGeo = _compositor.CreateRoundedRectangleGeometry();
        _selContrastShape = _compositor.CreateSpriteShape(_selContrastGeo);
        _selContrastShape.StrokeBrush = _selContrastBrush;
        _selContrastShape.StrokeThickness = 3.2f;
        _shapeVisual.Shapes.Add(_selContrastShape);

        _selRingGeo = _compositor.CreateRoundedRectangleGeometry();
        _selRingShape = _compositor.CreateSpriteShape(_selRingGeo);
        _selRingShape.StrokeBrush = _selRingBrush;
        _selRingShape.StrokeThickness = 1.9f;
        _shapeVisual.Shapes.Add(_selRingShape);

        ElementCompositionPreview.SetElementChildVisual(_surfaceHost, _shapeVisual);
    }

    private void UpdateShapesAppearance()
    {
        if (_cells is null) return;
        EnsureCompositionInitialized();
        if (_compositor is null) return;

        int count = Math.Min(_cells.Length, _cellShapes.Length);
        for (int i = 0; i < count; i++)
        {
            GridCellViewModel cell = _cells[i];
            Color baseColor = GetBaseFillColor(cell.CompletedCount, cell.IsFuture);
            double effectiveAlpha = Math.Clamp((baseColor.A / 255.0) * cell.CellOpacity, 0.0, 1.0);
            byte finalAlpha = (byte)Math.Round(effectiveAlpha * 255.0);
            Color fillColor = Color.FromArgb(finalAlpha, baseColor.R, baseColor.G, baseColor.B);

            _cellShapes[i].FillBrush = GetCachedBrush(fillColor);
        }

        bool letterChanged = false;
        int lastColStart = (Cols - 1) * Rows;
        for (int r = 0; r < Rows; r++)
        {
            int idx = lastColStart + r;
            if (idx < count)
            {
                GridCellViewModel cell = _cells[idx];
                if (_dayLetters[r].Text != cell.DayLetter)
                {
                    _dayLetters[r].Text = cell.DayLetter;
                    letterChanged = true;
                }
                _dayLetters[r].Foreground = cell.DayLetterForeground;
            }
        }

        if (letterChanged)
        {
            InvalidateMeasure();
        }

        double pitch = _lastCellSize + Gap;
        float fCorner = Math.Clamp((float)_lastCellSize * 0.24f, 3.5f, 7.0f);
        UpdateSpecialOverlayGeometries(_lastCellSize, pitch, fCorner);
    }

    private void UpdateSpecialOverlayGeometries(double cellSize, double pitch, float fCorner)
    {
        if (_todayGeo is null || _hoverGeo is null || _selContrastGeo is null || _selRingGeo is null) return;

        int todayIdx = -1;
        int selectedIdx = -1;
        if (_cells is not null)
        {
            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i].IsToday) todayIdx = i;
                if (_cells[i].IsSelected) selectedIdx = i;
            }
        }

        if (todayIdx >= 0 && todayIdx != selectedIdx && cellSize > 0)
        {
            SetRingGeometry(_todayGeo, todayIdx, cellSize, pitch, fCorner, expand: 0.5f);
        }
        else
        {
            _todayGeo.Size = Vector2.Zero;
        }

        if (_hoveredIndex >= 0 && _cells is not null && _hoveredIndex < _cells.Length && !_cells[_hoveredIndex].IsFuture && cellSize > 0)
        {
            SetRingGeometry(_hoverGeo, _hoveredIndex, cellSize, pitch, fCorner, expand: 1.2f);
        }
        else
        {
            _hoverGeo.Size = Vector2.Zero;
        }

        if (selectedIdx >= 0 && cellSize > 0)
        {
            // Anillo exterior nitido con pequeña separación oscura para que destaque incluso si la casilla está llena en verde neón
            SetRingGeometry(_selContrastGeo, selectedIdx, cellSize, pitch, fCorner, expand: 1.5f);
            SetRingGeometry(_selRingGeo, selectedIdx, cellSize, pitch, fCorner, expand: 1.6f);
        }
        else
        {
            _selContrastGeo.Size = Vector2.Zero;
            _selRingGeo.Size = Vector2.Zero;
        }
    }

    private static void SetRingGeometry(
        CompositionRoundedRectangleGeometry geo,
        int cellIndex,
        double cellSize,
        double pitch,
        float baseCorner,
        float expand)
    {
        int col = cellIndex / Rows;
        int row = cellIndex % Rows;
        float x = (float)(OuterPad + col * pitch) - expand;
        float y = (float)(OuterPad + row * pitch) - expand;
        float size = (float)cellSize + expand * 2f;
        float radius = baseCorner + expand;

        geo.Offset = new Vector2(x, y);
        geo.Size = new Vector2(size, size);
        geo.CornerRadius = new Vector2(radius, radius);
    }

    private CompositionColorBrush GetCachedBrush(Color c)
    {
        uint key = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        if (!_brushCache.TryGetValue(key, out CompositionColorBrush? brush))
        {
            brush = _compositor!.CreateColorBrush(c);
            _brushCache[key] = brush;
        }
        return brush;
    }

    private static Color GetBaseFillColor(int count, bool isFuture)
    {
        if (isFuture) return FutureBase;
        return count switch
        {
            <= 0 => EmptyPastBase,
            1 => Level1Base,
            2 => Level2Base,
            3 => Level3Base,
            _ => Level4Base
        };
    }

    private int HitTestCellIndex(Point pt)
    {
        if (_cells is null || _lastCellSize <= 0) return -1;

        double relX = pt.X - OuterPad;
        double relY = pt.Y - OuterPad;
        if (relX < 0 || relY < 0) return -1;

        double pitch = _lastCellSize + Gap;
        int col = (int)Math.Floor(relX / pitch);
        int row = (int)Math.Floor(relY / pitch);
        if (col < 0 || col >= Cols || row < 0 || row >= Rows) return -1;

        double inCellX = relX - col * pitch;
        double inCellY = relY - row * pitch;
        if (inCellX > _lastCellSize + 1.5 || inCellY > _lastCellSize + 1.5) return -1;

        int idx = col * Rows + row;
        return idx >= 0 && idx < _cells.Length ? idx : -1;
    }

    private void OnPanelPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        Point pt = e.GetCurrentPoint(this).Position;
        int idx = HitTestCellIndex(pt);
        if (idx == _hoveredIndex) return;

        _hoveredIndex = idx;
        if (idx >= 0 && _cells is not null)
        {
            if (_lastTooltipIndex != idx)
            {
                _lastTooltipIndex = idx;
                ToolTipService.SetToolTip(this, _cells[idx].DateFormatted);
            }
        }
        else if (_lastTooltipIndex != -1)
        {
            _lastTooltipIndex = -1;
            ToolTipService.SetToolTip(this, null);
        }

        double pitch = _lastCellSize + Gap;
        float fCorner = Math.Clamp((float)_lastCellSize * 0.24f, 3.5f, 7.0f);
        UpdateSpecialOverlayGeometries(_lastCellSize, pitch, fCorner);
    }

    private void OnPanelPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hoveredIndex = -1;
        _pressedIndex = -1;
        _lastTooltipIndex = -1;
        ToolTipService.SetToolTip(this, null);

        double pitch = _lastCellSize + Gap;
        float fCorner = Math.Clamp((float)_lastCellSize * 0.24f, 3.5f, 7.0f);
        UpdateSpecialOverlayGeometries(_lastCellSize, pitch, fCorner);
    }

    private void OnPanelPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        int idx = HitTestCellIndex(e.GetCurrentPoint(this).Position);
        if (idx >= 0 && _cells is not null && !_cells[idx].IsFuture)
        {
            _pressedIndex = idx;
        }
    }

    private void OnPanelPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        int idx = HitTestCellIndex(e.GetCurrentPoint(this).Position);
        int pressed = _pressedIndex;
        _pressedIndex = -1;

        if (idx >= 0 && idx == pressed && _cells is not null && !_cells[idx].IsFuture)
        {
            CellTapped?.Invoke(_cells[idx]);
        }
    }
}
