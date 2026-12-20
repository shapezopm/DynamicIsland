using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace DynamicIsland;

public sealed class Lyric : FrameworkElement
{
    const double FontSize = 14, LineHeight = 18;
    const int MaxLines = 2;
    const double RowEdgeSlack = 0.5;
    const double PartedRowSlack = 4;
    const double PartingPointerMargin = 28;
    const char FirstJoinedLetter = '֐', LastJoinedLetter = 'ࣿ';

    const int DotCount = 3;
    const double DotSize = 6, DotGap = 5, DotInset = 1;
    const double SpentDimming = 1.75;
    const double FadeShare = 0.3;
    const double BreathSwell = 0.24;
    const double BreathSeconds = 1.8;

    static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(Lyric), new FrameworkPropertyMetadata(0.0, (d, _) => ((Lyric)d).UpdateProgress()));

    public static readonly DependencyProperty UnsungProperty = DependencyProperty.Register(
        nameof(Unsung), typeof(double), typeof(Lyric),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Lyric)d).UpdateFill()));

    readonly string _words;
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
    double[] _letterCenters = [];
    // Keep glyphs only for the current animation. Brush and position can
    // change without formatting text or allocating a Transform on every tick.
    sealed class LetterInk
    {
        internal readonly SolidColorBrush Fill = new(Colors.White);
        internal readonly TranslateTransform Shift = new();
        internal readonly DrawingGroup Text;
        internal DrawingGroup? Halo;
        internal int Shade;

        internal LetterInk(FormattedText letter) => Text = PaintLetter(letter, Fill);
    }

    LetterInk?[] _ink = [];

    static DrawingGroup PaintLetter(FormattedText letter, Brush brush)
    {
        letter.SetForegroundBrush(brush);
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) context.DrawText(letter, new Point());
        if (brush.IsFrozen) drawing.Freeze();
        return drawing;
    }

    void ClearInk() => _ink = [];

    void ReleaseParting()
    {
        _parting = null;
        _partingReady = _partMoving = false;
        _letters = [];
        _letterOrigins = [];
        _letterRows = [];
        _letterCenters = [];
        ClearInk();
    }

    bool _partMoving;
    bool _partingQueued, _partingReady;
    bool _current, _active;
    Color? _paintAccent;
    Color _textAccent;
    SolidColorBrush? _glowBrush;
    const int ShadeSteps = 32;

    const double SparkRadius = 1.1, GlowOpacity = 0.35;

    // Эффект «живого текста». Off — строка рисуется как раньше.
    internal LyricFx TextEffect { get; set; }

    public int EffectStrength { get; set; } = 1;

    // Плавность перехода: во сколько раз медленнее (больше) или быстрее идёт появление эффекта.
    public double Tempo { get; set; } = 1;

    internal void SetPlaybackState(bool current, bool active)
    {
        if (_current == current && _active == active) return;
        _current = current;
        _active = active;
        if (!EffectVisible) ClearInk();
        InvalidateVisual();
    }

    bool EffectVisible => _hold || (TextEffect == LyricFx.Shimmer ? _current : _active);

    // Уровень подсветки уходящей строки: 1 — как есть, 0 — базовый цвет. Анимируется за время ухода в серый,
    // поэтому подсветка гаснет вместе с прозрачностью и не вспыхивает белым.
    public static readonly System.Windows.DependencyProperty HoldLevelProperty = System.Windows.DependencyProperty.Register(
        nameof(HoldLevel), typeof(double), typeof(Lyric),
        new System.Windows.FrameworkPropertyMetadata(1.0, System.Windows.FrameworkPropertyMetadataOptions.AffectsRender));

    public double HoldLevel => (double)GetValue(HoldLevelProperty);

    bool _hold;

    public void Hold(System.Windows.Duration time)
    {
        _hold = true;
        var fade = new System.Windows.Media.Animation.DoubleAnimation(0, time);
        fade.Completed += (_, _) => Release();
        BeginAnimation(HoldLevelProperty, fade);
    }

    public void Release()
    {
        BeginAnimation(HoldLevelProperty, null);
        _hold = false;
        if (!_current && !_partMoving && _parting?.SettledAt(null) == true) ReleaseParting();
        else if (!EffectVisible) ClearInk();
        InvalidateVisual();
    }

    LyricFxFrame Fade(LyricFxFrame frame) => HoldLevel >= 1 ? frame
        : frame with { Shade = frame.Shade * HoldLevel, Glow = frame.Glow * HoldLevel };

    public Lyric(string words)
    {
        _words = words;
        _wordless = IsWordless(words);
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

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 0 : available.Width;
        if (_wordless)
        {
            UpdateFill();
            return new Size(width, LineHeight);
        }

        var face = new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        _text = new FormattedText(_words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, FontSize, Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(width, 1),
            MaxLineCount = MaxLines,
            Trimming = TextTrimming.CharacterEllipsis,
            LineHeight = LineHeight,
        };

        int rows = Math.Clamp((int)Math.Round(_text.Height / LineHeight), 1, MaxLines);
        _rowCount = rows;
        _sweep = null;
        ReleaseParting();
        UpdateFill();
        return new Size(width, rows * LineHeight);
    }

    public bool Part(Point? pointer, double dt)
    {
        if (_parting == null)
        {
            if (pointer is { } at && at.Y >= -PartingPointerMargin && at.Y <= ActualHeight + PartingPointerMargin
                && at.X >= -PartingPointerMargin && at.X <= ActualWidth + PartingPointerMargin)
                QueuePartingPreparation();
            return _partingQueued && pointer.HasValue;
        }

        bool moving = _parting.Advance(pointer, dt);
        if (moving || _partMoving) InvalidateVisual();
        _partMoving = moving;
        if (!moving && pointer == null && !_current && !_hold)
        {
            ReleaseParting();
            InvalidateVisual();
        }
        return moving;
    }

    internal void StopParting()
    {
        if (_parting?.Reset() == true) InvalidateVisual();
        if (!EffectVisible) ClearInk();
        _partMoving = false;
    }

    void QueuePartingPreparation()
    {
        if (_partingReady || _partingQueued || _text is null) return;
        _partingQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _partingQueued = false;
            if (_partingReady || !IsVisible || _text is not { } text) return;
            _partingReady = true;
            var face = new Typeface((FontFamily)GetValue(TextElement.FontFamilyProperty), FontStyles.Normal,
                FontWeights.SemiBold, FontStretches.Normal);
            PrepareParting(face, text.MaxTextWidth, _rowCount);
            if (_parting is not null) InvalidateVisual();
        });
    }

    void PrepareParting(Typeface face, double width, int rows)
    {
        ClearInk();
        _parting = null;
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
        var centers = new List<double>();
        // Центры букв — в тех же единицах, что и фронт заливки (UpdateFill), то есть по всей ширине строк.
        double[] widths = _sweep?.Widths ?? LyricSweep.MeasureWidths(_text!, rows, false);
        var rowStarts = new double[rows];
        double advance = 0;
        for (int r = 0; r < rows; r++)
        {
            rowStarts[r] = advance;
            advance += widths[r] + LyricSweep.Edge;
        }
        double sweep = Math.Max(1e-6, advance);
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
            centers.Add((rowStarts[row] + box.Left + box.Width / 2) / sweep);
        }
        _letters = [.. letters];
        _letterOrigins = [.. origins];
        _letterRows = [.. rowsOf];
        _letterCenters = [.. centers];
        _parting = new Parting([.. middles]);
        _partMoving = false;
    }

    void UpdateProgress()
    {
        UpdateFill();
        // Both effects depend on the sung fraction. The seek loop already
        // advances it, so stationary text needs no second per-frame callback.
        if (TextEffect != LyricFx.Off && EffectVisible) InvalidateVisual();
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

        _sweep ??= new LyricSweep(_text, _rowCount, false);
        _sweep.Update(Progress, Unsung);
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
        else if (_text != null)
        {
            if (TextEffect != LyricFx.Off && EffectVisible) QueuePartingPreparation();
            DrawWords(dc, _text);
        }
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
        if (TextEffect is LyricFx.Shimmer or LyricFx.Glow)
        {
            Color accent = Accent();
            if (_paintAccent != accent)
            {
                _paintAccent = accent;
                _textAccent = LyricFxPaint.ReadablePlayerAccent(accent);
                _glowBrush = null;
                ClearInk();
            }
        }
        if (_sweep is null)
        {
            DrawRow(dc, text, null);
            return;
        }

        double slack = _parting == null ? 0 : PartedRowSlack;
        for (int i = 0; i < _sweep.Masks.Length; i++)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, i * LineHeight - slack, ActualWidth, LineHeight + 2 * slack)));
            dc.PushOpacityMask(_sweep.Masks[i]);
            DrawRow(dc, text, i);
            dc.Pop();
            dc.Pop();
        }
    }

    void DrawRow(DrawingContext dc, FormattedText text, int? row)
    {
        if (_parting == null)
        {
            DrawLine(dc, text);
            return;
        }

        for (int i = 0; i < _letters.Length; i++)
        {
            if (row != null && _letterRows[i] != row) continue;
            LyricFxFrame frame = Frame(i);
            Point at = _letterOrigins[i] + _parting[i] + new Vector(frame.X, frame.Y);
            if (!EffectVisible && !_partMoving)
            {
                _letters[i].SetForegroundBrush(Brushes.White);
                dc.DrawText(_letters[i], at);
                continue;
            }

            if (_ink.Length == 0) _ink = new LetterInk?[_letters.Length];
            var ink = _ink[i] ??= new LetterInk(_letters[i]);
            if (ink.Shift.X != at.X) ink.Shift.X = at.X;
            if (ink.Shift.Y != at.Y) ink.Shift.Y = at.Y;
            if (frame.Glow > 0)
            {
                ink.Halo ??= PaintLetter(_letters[i], _glowBrush ??= Frozen(Accent()));
                dc.PushOpacity(frame.Glow * GlowOpacity);
                dc.PushTransform(ink.Shift);
                dc.DrawDrawing(ink.Halo);
                dc.Pop();
                dc.Pop();
            }
            int step = (int)Math.Round(frame.Shade * ShadeSteps);
            if (step != ink.Shade)
            {
                ink.Shade = step;
                ink.Fill.Color = LyricFxPaint.LetterColor(_textAccent, step / (double)ShadeSteps);
            }
            dc.PushTransform(ink.Shift);
            dc.DrawDrawing(ink.Text);
            dc.Pop();
            if (frame.Spark > 0) DrawSpark(dc, at + new Vector(_letters[i].Width / 2, -frame.SparkRise - 2), frame.Spark);
        }
    }

    // Строка, которую нельзя разбить на буквы (несколько строк или связанное письмо): эффект на всю строку.
    void DrawLine(DrawingContext dc, FormattedText text)
    {
        if (TextEffect == LyricFx.Off)
        {
            dc.DrawText(text, new Point());
            return;
        }

        LyricFxFrame frame = LyricFxPlan.Sample(TextEffect, EffectStrength, Clock.Elapsed.TotalSeconds,
            LyricFxPlan.Letter(Math.Clamp(Progress, 0, 1), 0.5, 1, Tempo, 0), EffectVisible);
        dc.PushTransform(new TranslateTransform(frame.X, frame.Y));
        text.SetForegroundBrush(LetterBrush(frame.Shade * HoldLevel));
        dc.DrawText(text, new Point());
        dc.Pop();
    }

    LyricFxFrame Frame(int index)
    {
        bool live = EffectVisible;
        if (TextEffect == LyricFx.Off || !live || index >= _letterCenters.Length) return default;
        LyricFxLetter letter = LyricFxPlan.Letter(Math.Clamp(Progress, 0, 1), _letterCenters[index], _letterCenters.Length, Tempo, index);
        return Fade(LyricFxPlan.Sample(TextEffect, EffectStrength, Clock.Elapsed.TotalSeconds, letter, live));
    }

    static void DrawSpark(DrawingContext dc, Point at, double alpha)
    {
        dc.PushOpacity(alpha);
        dc.DrawEllipse(Brushes.White, null, at, SparkRadius, SparkRadius);
        dc.Pop();
    }

    Brush LetterBrush(double shade) => LyricFxPaint.LetterBrush(_textAccent, shade);

    static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    Color Accent() => LyricFxPaint.Accent(this);
}
