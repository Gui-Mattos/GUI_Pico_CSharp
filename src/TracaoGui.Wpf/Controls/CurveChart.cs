using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TracaoGui.Wpf.Controls;

/// <summary>Uma série do gráfico. A lista de pontos pode crescer durante o ensaio: incremente Version para redesenhar.</summary>
public sealed class ChartSeries
{
    public ChartSeries(IReadOnlyList<Point> points, Brush stroke, double thickness = 2, Brush? fill = null)
    {
        Points = points;
        Stroke = stroke;
        Thickness = thickness;
        Fill = fill;
    }

    public IReadOnlyList<Point> Points { get; }
    public Brush Stroke { get; }
    public double Thickness { get; }
    public Brush? Fill { get; }

    /// <summary>Ponto destacado (por exemplo, a força máxima) e o texto ao lado dele.</summary>
    public Point? Marker { get; set; }
    public string? MarkerLabel { get; set; }
}

/// <summary>
/// Gráfico de linhas leve, desenhado direto em OnRender (sem biblioteca externa): eixos com valores "redondos",
/// grade discreta, preenchimento suave sob a curva principal e marcador de máximo. Feito para 80 pontos/s ao vivo.
/// </summary>
public sealed class CurveChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
        nameof(Series), typeof(IEnumerable), typeof(CurveChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(
        nameof(Version), typeof(int), typeof(CurveChart),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty XTitleProperty = DependencyProperty.Register(
        nameof(XTitle), typeof(string), typeof(CurveChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty YTitleProperty = DependencyProperty.Register(
        nameof(YTitle), typeof(string), typeof(CurveChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(CurveChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Escala mínima dos eixos, para a curva não "explodir" no começo do ensaio.</summary>
    public static readonly DependencyProperty MinXProperty = DependencyProperty.Register(
        nameof(MinX), typeof(double), typeof(CurveChart),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinYProperty = DependencyProperty.Register(
        nameof(MinY), typeof(double), typeof(CurveChart),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush GridBrush = Frozen(Color.FromRgb(0xE3, 0xE5, 0xE9));
    private static readonly Brush AxisTextBrush = Frozen(Color.FromRgb(0x8A, 0x8F, 0x99));
    private static readonly Brush TitleBrush = Frozen(Color.FromRgb(0x5F, 0x64, 0x70));
    private static readonly Brush MarkerTextBrush = Frozen(Color.FromRgb(0x16, 0x18, 0x1D));
    private static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal,
        FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface FaceBold = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal,
        FontWeights.SemiBold, FontStretches.Normal);

    private const double PadLeft = 56;
    private const double PadBottom = 44;
    private const double PadTop = 14;
    private const double PadRight = 18;

    public IEnumerable? Series
    {
        get => (IEnumerable?)GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public int Version
    {
        get => (int)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    public string XTitle
    {
        get => (string)GetValue(XTitleProperty);
        set => SetValue(XTitleProperty, value);
    }

    public string YTitle
    {
        get => (string)GetValue(YTitleProperty);
        set => SetValue(YTitleProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public double MinX
    {
        get => (double)GetValue(MinXProperty);
        set => SetValue(MinXProperty, value);
    }

    public double MinY
    {
        get => (double)GetValue(MinYProperty);
        set => SetValue(MinYProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < PadLeft + PadRight + 20 || h < PadTop + PadBottom + 20)
        {
            return;
        }

        // fundo transparente "clicável" (o controle ocupa a área toda)
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        var series = Series?.OfType<ChartSeries>().ToList() ?? new List<ChartSeries>();
        double xMax = MinX, yMax = MinY, yMin = 0;
        var any = false;
        foreach (var s in series)
        {
            foreach (var p in s.Points)
            {
                any = true;
                if (p.X > xMax) xMax = p.X;
                if (p.Y > yMax) yMax = p.Y;
                if (p.Y < yMin) yMin = p.Y;
            }
        }

        // ruído de poucos décimos de newton abaixo de zero não deve abrir uma faixa negativa no eixo
        if (yMin > -0.03 * yMax)
        {
            yMin = 0;
        }

        var xTicks = NiceTicks(0, xMax * 1.05);
        var yTicks = NiceTicks(yMin, yMax * 1.1);
        double x0 = xTicks[0], x1 = xTicks[^1], y0 = yTicks[0], y1 = yTicks[^1];
        var plot = new Rect(PadLeft, PadTop, w - PadLeft - PadRight, h - PadTop - PadBottom);
        double Sx(double x) => plot.Left + (x - x0) / (x1 - x0) * plot.Width;
        double Sy(double y) => plot.Bottom - (y - y0) / (y1 - y0) * plot.Height;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var gridPen = new Pen(GridBrush, 1);
        gridPen.Freeze();

        // grade e valores dos eixos
        var xStep = xTicks.Length > 1 ? xTicks[1] - xTicks[0] : 1;
        var yStep = yTicks.Length > 1 ? yTicks[1] - yTicks[0] : 1;
        foreach (var t in yTicks)
        {
            var y = Math.Round(Sy(t)) + 0.5;
            dc.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var ft = Text(Format(t, yStep), 11, AxisTextBrush, Face, dpi);
            dc.DrawText(ft, new Point(plot.Left - 10 - ft.Width, y - ft.Height / 2));
        }

        foreach (var t in xTicks)
        {
            var x = Math.Round(Sx(t)) + 0.5;
            dc.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var ft = Text(Format(t, xStep), 11, AxisTextBrush, Face, dpi);
            dc.DrawText(ft, new Point(x - ft.Width / 2, plot.Bottom + 8));
        }

        if (!string.IsNullOrEmpty(XTitle))
        {
            var ft = Text(XTitle, 12, TitleBrush, FaceBold, dpi);
            dc.DrawText(ft, new Point(plot.Left + (plot.Width - ft.Width) / 2, h - ft.Height - 2));
        }

        if (!string.IsNullOrEmpty(YTitle))
        {
            var ft = Text(YTitle, 12, TitleBrush, FaceBold, dpi);
            dc.PushTransform(new RotateTransform(-90, 0, 0));
            dc.DrawText(ft, new Point(-(plot.Top + (plot.Height + ft.Width) / 2), 2));
            dc.Pop();
        }

        if (!any)
        {
            if (!string.IsNullOrEmpty(EmptyText))
            {
                var ft = Text(EmptyText, 13, AxisTextBrush, Face, dpi);
                dc.DrawText(ft, new Point(plot.Left + (plot.Width - ft.Width) / 2, plot.Top + (plot.Height - ft.Height) / 2));
            }

            return;
        }

        dc.PushClip(new RectangleGeometry(new Rect(plot.Left, plot.Top - 6, plot.Width + 6, plot.Height + 6)));
        foreach (var s in series)
        {
            if (s.Points.Count < 2)
            {
                continue;
            }

            // reduz para ~2 pontos por pixel (curvas longas continuam leves)
            var stride = Math.Max(1, s.Points.Count / Math.Max(1, (int)(plot.Width * 2)));
            if (s.Fill != null)
            {
                var area = new StreamGeometry();
                using (var g = area.Open())
                {
                    g.BeginFigure(new Point(Sx(s.Points[0].X), Sy(Math.Max(0, y0))), true, true);
                    for (var i = 0; i < s.Points.Count; i += stride)
                    {
                        g.LineTo(new Point(Sx(s.Points[i].X), Sy(s.Points[i].Y)), false, false);
                    }

                    g.LineTo(new Point(Sx(s.Points[^1].X), Sy(s.Points[^1].Y)), false, false);
                    g.LineTo(new Point(Sx(s.Points[^1].X), Sy(Math.Max(0, y0))), false, false);
                }

                area.Freeze();
                dc.DrawGeometry(s.Fill, null, area);
            }

            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(new Point(Sx(s.Points[0].X), Sy(s.Points[0].Y)), false, false);
                for (var i = stride; i < s.Points.Count; i += stride)
                {
                    g.LineTo(new Point(Sx(s.Points[i].X), Sy(s.Points[i].Y)), true, true);
                }

                g.LineTo(new Point(Sx(s.Points[^1].X), Sy(s.Points[^1].Y)), true, true);
            }

            line.Freeze();
            var pen = new Pen(s.Stroke, s.Thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, line);
        }

        dc.Pop();

        foreach (var s in series)
        {
            if (s.Marker is not Point m)
            {
                continue;
            }

            var c = new Point(Sx(m.X), Sy(m.Y));
            dc.DrawEllipse(Brushes.White, new Pen(s.Stroke, 2), c, 5, 5);
            if (!string.IsNullOrEmpty(s.MarkerLabel))
            {
                var ft = Text(s.MarkerLabel!, 12, MarkerTextBrush, FaceBold, dpi);
                var tx = c.X + 10 + ft.Width > plot.Right ? c.X - 10 - ft.Width : c.X + 10;
                var ty = Math.Max(plot.Top, c.Y - ft.Height - 4);
                dc.DrawText(ft, new Point(tx, ty));
            }
        }
    }

    private static FormattedText Text(string s, double size, Brush brush, Typeface face, double dpi) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, dpi);

    private static string Format(double v, double step)
    {
        var dec = step >= 1 ? 0 : Math.Min(4, (int)Math.Ceiling(-Math.Log10(step)));
        return v.ToString("F" + dec, CultureInfo.CurrentCulture);
    }

    /// <summary>Marcas "redondas" (1, 2, 2,5 ou 5 × 10ⁿ), de 4 a 7 divisões, cobrindo [min, max].</summary>
    internal static double[] NiceTicks(double min, double max)
    {
        if (!(max > min))
        {
            max = min + 1;
        }

        var raw = (max - min) / 5;
        var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var norm = raw / mag;
        var step = (norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 2.5 ? 2.5 : norm <= 5 ? 5 : 10) * mag;
        var start = Math.Floor(min / step) * step;
        var end = Math.Ceiling(max / step) * step;
        var n = (int)Math.Round((end - start) / step);
        var ticks = new double[n + 1];
        for (var i = 0; i <= n; i++)
        {
            ticks[i] = start + i * step;
        }

        return ticks;
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
