using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicIsland;

public partial class KaraokeView
{
    // Keep the real RowButton template, click mapping and spring motion. For a
    // long song only the viewport and a margin on either side need buttons.
    const int DirectRows = 24;
    const double RowMargin = 7;
    const double ButtonPadding = 12; // RowButton in MainWindow.xaml
    // Recycle only inactive buttons within this song. A new label owns the
    // new text, so an outgoing highlight can never animate a different line.
    readonly Stack<Row> _spareRows = new();
    readonly SolidColorBrush _synchronizedTextBrush = new(Colors.White);

    internal Color SynchronizedTextColor => _synchronizedTextBrush.Color;

    internal void SetSynchronizedTextColor(Color color)
    {
        if (_synchronizedTextBrush.Color == color) return;
        _synchronizedTextBrush.Color = color;
        foreach (var row in Rows.Children.OfType<Row>())
            if (row.Content is KaraokeLyric label) label.SetSungColor(color);
    }

    double[] _tops = [];
    double _lineProgress;
    int _firstRow, _endRow;

    internal Button? RowAt(int index) => index < _firstRow || index >= _endRow
        ? null : (Button)Rows.Children[index - _firstRow + (_tops.Length > 0 ? 1 : 0)];

    void ClearRows()
    {
        Rows.Children.Clear();
        _spareRows.Clear();
        _tops = [];
        _firstRow = _endRow = 0;
        _lineProgress = 0;
    }

    void BuildRows()
    {
        if (_lines.Length <= DirectRows)
        {
            for (int i = 0; i < _lines.Length; i++) Rows.Children.Add(CreateRow(i));
            _endRow = _lines.Length;
            return;
        }

        // Measure wrapped lines with exactly the same font and width as the
        // live label. Repeated choruses only need measuring once per layout.
        var face = new Typeface((FontFamily)Rows.GetValue(TextElement.FontFamilyProperty),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(Rows);
        double width = Rows.Width - 2 * ButtonPadding;
        _tops = new double[_lines.Length + 1];
        var heights = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int i = 0; i < _lines.Length; i++)
        {
            string text = _lines[i].Text;
            if (!heights.TryGetValue(text, out double height))
            {
                height = KaraokeLyric.MeasureHeight(text, face, width, dpi.PixelsPerDip) + 2 * RowMargin;
                if (Rows.UseLayoutRounding) height = Math.Round(height * dpi.DpiScaleY) / dpi.DpiScaleY;
                heights.Add(text, height);
            }
            _tops[i + 1] = _tops[i] + height;
        }

        // Spacers keep absolute row positions stable for hover and scrollbar.
        Rows.Children.Add(new FrameworkElement { Height = 0, IsHitTestVisible = false });
        Rows.Children.Add(new FrameworkElement { Height = ContentHeight, IsHitTestVisible = false });
    }

    Row CreateRow(int index)
    {
        var line = _lines[index];
        double scale = LyricMotion.RestScale;
        var label = new KaraokeLyric(line.Text, karaoke: true, textBrush: _synchronizedTextBrush)
        {
            Opacity = InactiveOpacity,
            RenderTransformOrigin = new Point(0, 0.5),
            RenderTransform = new ScaleTransform(scale, scale),
            Margin = new Thickness(0, RowMargin, 0, RowMargin)
        };
        if (!_spareRows.TryPop(out var button))
        {
            button = new Row(index) { Style = (Style)FindResource("RowButton") };
            button.RenderTransform = button.Shift;
            button.Click += Line_Click;
        }
        button.Index = index;
        button.Height = _tops.Length > 0 ? _tops[index + 1] - _tops[index] : double.NaN;
        button.Tag = line.Time;
        button.Content = label;
        button.Cursor = _canSeek ? Cursors.Hand : Cursors.Arrow;
        if (index == _current)
        {
            LyricMotion.Highlight(label, (ScaleTransform)label.RenderTransform, true, TimeSpan.Zero, InactiveOpacity, KaraokeLyric.ActiveUnsungOpacity);
            label.Progress = _lineProgress;
        }
        return button;
    }

    int RowAtOffset(double y)
    {
        int index = Array.BinarySearch(_tops, y);
        return Math.Clamp(index >= 0 ? index : ~index - 1, 0, _lines.Length - 1);
    }

    void RealizeRows(double offset)
    {
        if (_tops.Length == 0) return;
        double height = Scroll.ActualHeight > 0 ? Scroll.ActualHeight : 300;
        double margin = height * 0.75;
        int first = RowAtOffset(offset - margin);
        int end = RowAtOffset(offset + height + margin) + 1;
        if (_firstRow == first && _endRow == end) return;

        while (_firstRow < _endRow && _firstRow < first)
        {
            DropRow(1);
            _firstRow++;
        }
        while (_firstRow < _endRow && _endRow > end)
        {
            DropRow(_endRow - _firstRow);
            _endRow--;
        }
        if (_firstRow == _endRow) _firstRow = _endRow = first;
        while (_firstRow > first) Rows.Children.Insert(1, CreateRow(--_firstRow));
        while (_endRow < end) Rows.Children.Insert(Rows.Children.Count - 1, CreateRow(_endRow++));
        ((FrameworkElement)Rows.Children[0]).Height = _tops[first];
        ((FrameworkElement)Rows.Children[Rows.Children.Count - 1]).Height = ContentHeight - _tops[end];
    }

    void DropRow(int child)
    {
        var row = (Row)Rows.Children[child];
        _wave.Remove(row);
        bool reuse = _spareRows.Count < 18 && !row.IsMouseCaptureWithin &&
            !row.IsPressed && !row.IsMouseOver && !row.IsKeyboardFocusWithin;
        if (row.IsMouseCaptured) row.ReleaseMouseCapture();
        Rows.Children.RemoveAt(child);
        if (!reuse) return;
        row.Content = null;
        row.Shift.Y = row.Delay = 0;
        _spareRows.Push(row);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_tops.Length == 0) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (_tops.Length == 0) return;
            double fraction = Limit > 0 ? _offset.Value / Limit : 0;
            double progress = _lineProgress;
            ResetWave();
            ClearRows();
            BuildRows();
            _lineProgress = progress;
            _offset.Snap(fraction * Limit);
            if (_manualUntil == 0) { _snapScroll = true; FollowCurrent(); }
            else PlaceRows();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
