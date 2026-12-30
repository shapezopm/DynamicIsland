using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace DynamicIsland;

public sealed class KaraokeLyric : FrameworkElement
{
    readonly bool _karaoke;
    double FontSize => _karaoke ? 19 : 14;
    internal const double KaraokeLineHeight = 24;
    internal const double ActiveUnsungOpacity = 0.64;
    double LineHeight => _karaoke ? KaraokeLineHeight : 18;
    int MaxLines => _karaoke ? int.MaxValue : 2;
    const double RowEdgeSlack = 0.5;
    const double PartedRowSlack = 4;
    const char FirstJoinedLetter = '֐', LastJoinedLetter = 'ࣿ';

    const int DotCount = 3;
    const double DotSize = 6, DotGap = 5, DotInset = 1;
    const double SpentDimming = 1.75;
    const double FadeShare = 0.3;
    const double BreathSwell = 0.24;
    const double BreathSeconds = 1.8;

    static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(KaraokeLyric), new FrameworkPropertyMetadata(0.0, (d, _) => ((KaraokeLyric)d).UpdateFill()));

    public static readonly DependencyProperty UnsungProperty = DependencyProperty.Register(
        nameof(Unsung), typeof(double), typeof(KaraokeLyric),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((KaraokeLyric)d).UpdateFill()));

    readonly string _words;
    Color _sungColor;
    readonly bool _wordless;
    readonly SolidColorBrush[] _dots = [];
    readonly ScaleTransform _breath = new(1, 1);
    FormattedText? _text;
    int _rowCount;
    LyricSweep? _sweep;
    Parting? _parting;
    FormattedText[] _letters = [];
    Point[] _letterOrigins = [];
    int[] _letterRows = [];
    bool _partMoving, _partPrepared;
    Typeface Face => new((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public KaraokeLyric(string words, bool karaoke = false, Brush? textBrush = null)
    {
        _karaoke = karaoke;
        _sungColor = (textBrush as SolidColorBrush)?.Color ?? Colors.White;
        _words = words;
        _wordless = karaoke ? string.IsNullOrWhiteSpace(words) : IsWordless(words);
        if (_wordless) _dots = Enumerable.Range(0, DotCount).Select(_ => new SolidColorBrush(Colors.White)).ToArray();
    }

    public static bool IsWordless(string words) => !words.Any(char.IsLetterOrDigit);

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public double Unsung
    {
        get => (double)GetValue(UnsungProperty);
        set => SetValue(UnsungProperty, value);
    }

    static FormattedText Format(string words, Typeface face, double width, double pixelsPerDip, bool karaoke, Brush? textBrush = null) =>
        new(words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, karaoke ? 19 : 14, textBrush ?? Brushes.White, pixelsPerDip)
        {
            MaxTextWidth = Math.Max(width, 1),
            MaxLineCount = karaoke ? int.MaxValue : 2,
            Trimming = karaoke ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            LineHeight = karaoke ? KaraokeLineHeight : 18,
        };

    internal static double MeasureHeight(string words, Typeface face, double width, double pixelsPerDip)
    {
        if (string.IsNullOrWhiteSpace(words)) return KaraokeLineHeight;
        double height = Format(words, face, width, pixelsPerDip, true).Height;
        return Math.Max(1, Math.Round(height / KaraokeLineHeight)) * KaraokeLineHeight;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 0 : available.Width;
        if (_wordless)
        {
            UpdateFill();
            return new Size(width, LineHeight);
        }

        ReleaseParting();
        _text = Format(_words, Face, width, VisualTreeHelper.GetDpi(this).PixelsPerDip, _karaoke);
        int rows = Math.Clamp((int)Math.Round(_text.Height / LineHeight), 1, MaxLines);
        _rowCount = rows;
        _sweep = null;
        UpdateFill();
        return new Size(width, rows * LineHeight);
    }

    public bool Part(Point? pointer, double dt)
    {
        if (!_partPrepared && !_karaoke && _text != null && pointer is { } at &&
            at.Y >= -2 * LineHeight && at.Y <= _rowCount * LineHeight + 2 * LineHeight)
        {
            _partPrepared = true;
            PrepareParting(Face, _text.MaxTextWidth, _rowCount);
        }
        if (_parting == null) return false;
        bool moving = _parting.Advance(pointer, dt);
        if (moving || _partMoving) InvalidateVisual();
        _partMoving = moving;
        return moving;
    }

    internal void ReleaseParting()
    {
        if (!_partPrepared) return;
        _partPrepared = _partMoving = false;
        _parting = null;
        _letters = [];
        _letterOrigins = [];
        _letterRows = [];
        InvalidateVisual();
    }

    void PrepareParting(Typeface face, double width, int rows)
    {
        if (_words.Any(letter => letter is >= FirstJoinedLetter and <= LastJoinedLetter)) return;

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var whole = new FormattedText(_words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, FontSize, Brushes.White, pixelsPerDip)
        {
            MaxTextWidth = Math.Max(width, 1),
            LineHeight = LineHeight,
        };
        if (whole.Height > rows * LineHeight + RowEdgeSlack) return;

        int[] starts = StringInfo.ParseCombiningCharacters(_words);
        var letters = new List<FormattedText>();
        var origins = new List<Point>();
        var rowsOf = new List<int>();
        var middles = new List<Point>();
        for (int i = 0; i < starts.Length; i++)
        {
            int start = starts[i], length = (i + 1 < starts.Length ? starts[i + 1] : _words.Length) - start;
            if (char.IsWhiteSpace(_words[start]) || whole.BuildHighlightGeometry(new Point(), start, length) is not { } shape) continue;

            Rect box = shape.Bounds;
            int row = Math.Clamp((int)((box.Top + box.Height / 2) / LineHeight), 0, rows - 1);
            letters.Add(new FormattedText(_words.Substring(start, length), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                face, FontSize, Brushes.White, pixelsPerDip) { LineHeight = LineHeight });
            origins.Add(new Point(box.Left, row * LineHeight));
            rowsOf.Add(row);
            middles.Add(new Point(box.Left + box.Width / 2, (row + 0.5) * LineHeight));
        }
        _letters = [.. letters];
        _letterOrigins = [.. origins];
        _letterRows = [.. rowsOf];
        _parting = new Parting([.. middles]);
        _partMoving = false;
    }

    void UpdateFill()
    {
        if (_wordless)
        {
            UpdateDots();
            return;
        }

        if (_text == null || Unsung >= 1)
        {
            _sweep = null;
            return;
        }

        _sweep ??= new LyricSweep(_text, _rowCount, _karaoke);
        _sweep.Update(Progress, Unsung, _karaoke ? _sungColor : null);
    }

    internal void SetSungColor(Color color)
    {
        if (_sungColor == color) return;
        _sungColor = color;
        if (_sweep != null) UpdateFill();
    }

    void UpdateDots()
    {
        double spent = Math.Clamp(1 - SpentDimming * (1 - Unsung), 0, 1);
        double left = (1 - Math.Clamp(Progress, 0, 1)) * DotCount;
        for (int i = 0; i < DotCount; i++)
            _dots[i].Opacity = spent + (1 - spent) * Math.Clamp((left - i) / FadeShare, 0, 1);

        double breath = (1 - Math.Cos(Clock.Elapsed.TotalSeconds * 2 * Math.PI / BreathSeconds)) / 2;
        _breath.ScaleX = _breath.ScaleY = 1 + BreathSwell * (1 - spent) * breath;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_wordless) DrawDots(dc);
        else if (_text != null) DrawWords(dc, _text);
    }

    void DrawDots(DrawingContext dc)
    {
        for (int i = 0; i < DotCount; i++)
        {
            dc.PushTransform(new TranslateTransform(DotInset + DotSize / 2 + i * (DotSize + DotGap), LineHeight / 2));
            dc.PushTransform(_breath);
            dc.DrawEllipse(_dots[i], null, new Point(), DotSize / 2, DotSize / 2);
            dc.Pop();
            dc.Pop();
        }
    }

    void DrawWords(DrawingContext dc, FormattedText text)
    {
        if (_sweep is null)
        {
            if (_karaoke) text.SetForegroundBrush(Brushes.White);
            DrawRow(dc, text, null);
            return;
        }

        double slack = _parting == null ? 0 : PartedRowSlack;
        for (int i = 0; i < _sweep.Masks.Length; i++)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, i * LineHeight - slack, ActualWidth, LineHeight + 2 * slack)));
            if (_karaoke)
            {
                // Use the existing moving fill front as ink, not as a tint on the entire phrase.
                text.SetForegroundBrush(_sweep.Masks[i]);
                DrawRow(dc, text, i);
            }
            else
            {
                dc.PushOpacityMask(_sweep.Masks[i]);
                DrawRow(dc, text, i);
                dc.Pop();
            }
            dc.Pop();
        }
    }

    void DrawRow(DrawingContext dc, FormattedText text, int? row)
    {
        if (_parting == null)
        {
            dc.DrawText(text, new Point());
            return;
        }

        for (int i = 0; i < _letters.Length; i++)
            if (row == null || _letterRows[i] == row) dc.DrawText(_letters[i], _letterOrigins[i] + _parting[i]);
    }
}
