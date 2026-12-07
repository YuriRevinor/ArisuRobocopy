using System.Windows;
using System.Windows.Controls;

namespace ArisuRobocopy.App.Views;

/// <summary>
/// 自适应多列面板：宽度足够时按行排成多列（同一行等高），不够时退回单列。
/// 用于复制页的卡片与高级参数页的参数行。
/// </summary>
public sealed class AdaptiveGrid : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(360d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(
        nameof(MaxColumns), typeof(int), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ColumnSpacingProperty = DependencyProperty.Register(
        nameof(ColumnSpacing), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>每列的最小宽度；可用宽度放不下两列时退回单列。</summary>
    public double MinColumnWidth
    {
        get => (double)GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    public int MaxColumns
    {
        get => (int)GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    public double ColumnSpacing
    {
        get => (double)GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    private int _columns = 1;
    private double _columnWidth;
    private double[] _rowHeights = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = InternalChildren;
        var width = availableSize.Width;
        var spacing = ColumnSpacing;

        if (double.IsInfinity(width))
        {
            _columns = 1;
        }
        else
        {
            var fit = (int)Math.Floor((width + spacing) / (MinColumnWidth + spacing));
            _columns = Math.Clamp(fit, 1, Math.Max(1, MaxColumns));
        }

        _columnWidth = double.IsInfinity(width) ? double.PositiveInfinity : Math.Max(0, (width - spacing * (_columns - 1)) / _columns);

        var visible = 0;
        foreach (UIElement child in children)
        {
            if (child.Visibility != Visibility.Collapsed)
            {
                visible++;
            }
        }

        var rows = (visible + _columns - 1) / _columns;
        _rowHeights = new double[rows];
        var maxWidth = 0d;
        var index = 0;
        foreach (UIElement child in children)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                child.Measure(new Size(0, 0));
                continue;
            }

            child.Measure(new Size(_columnWidth, double.PositiveInfinity));
            var row = index / _columns;
            _rowHeights[row] = Math.Max(_rowHeights[row], child.DesiredSize.Height);
            maxWidth = Math.Max(maxWidth, child.DesiredSize.Width);
            index++;
        }

        var totalWidth = double.IsInfinity(width) ? maxWidth : width;
        return new Size(totalWidth, _rowHeights.Sum());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var spacing = ColumnSpacing;
        var columnWidth = Math.Max(0, (finalSize.Width - spacing * (_columns - 1)) / _columns);
        var index = 0;
        var y = 0d;

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            var row = index / _columns;
            var column = index % _columns;
            if (column == 0 && row > 0)
            {
                y += _rowHeights[row - 1];
            }

            var height = row < _rowHeights.Length ? _rowHeights[row] : child.DesiredSize.Height;
            child.Arrange(new Rect(column * (columnWidth + spacing), y, columnWidth, height));
            index++;
        }

        return finalSize;
    }
}
