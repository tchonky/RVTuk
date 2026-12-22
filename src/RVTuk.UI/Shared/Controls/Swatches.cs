using System.Linq;
using System.Windows;
using System.Windows.Media;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.UI.Shared.Controls
{
    /// <summary>What a swatch draws: a foreground pattern over a background one, on white.</summary>
    public sealed class SwatchLook
    {
        public FillPatternInfo? Foreground { get; set; }
        public Rgb? ForegroundColour { get; set; }
        public FillPatternInfo? Background { get; set; }
        public Rgb? BackgroundColour { get; set; }
    }

    /// <summary>A material's cut or surface look drawn from its patterns' grids: background, then foreground, on white, as Revit draws it.</summary>
    public sealed class PatternSwatch : FrameworkElement
    {
        // How much of the pattern the square shows, in feet: paper for drafting patterns, model for model ones.
        private const double DraftingWindow = 0.05; // about 15 mm on paper
        private const double ModelWindow = 3.0;     // about 900 mm in the model

        public static readonly DependencyProperty LookProperty = DependencyProperty.Register(
            nameof(Look), typeof(SwatchLook), typeof(PatternSwatch),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public SwatchLook? Look
        {
            get => (SwatchLook?)GetValue(LookProperty);
            set => SetValue(LookProperty, value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.White, new Pen(Brushes.Gray, 1), new Rect(0, 0, w, h));
            var look = Look;
            if (look == null) return;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
            Draw(dc, look.Background, look.BackgroundColour, w, h);
            Draw(dc, look.Foreground, look.ForegroundColour, w, h);
            dc.Pop();
        }

        private static void Draw(DrawingContext dc, FillPatternInfo? pattern, Rgb? colour, double w, double h)
        {
            if (pattern == null || pattern.Id < 0) return;
            var brush = new SolidColorBrush(ToWpf(colour));
            if (pattern.IsSolid)
            {
                dc.DrawRectangle(brush, null, new Rect(1, 1, w - 2, h - 2));
                return;
            }
            double window = pattern.IsDrafting ? DraftingWindow : ModelWindow;
            double scale = w / window;
            var pen = new Pen(brush, 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            foreach (var l in PatternGeometry.Lines(pattern.Grids, window))
                dc.DrawLine(pen, new Point(l.X1 * scale, h - l.Y1 * scale), new Point(l.X2 * scale, h - l.Y2 * scale));
        }

        internal static Color ToWpf(Rgb? c) => c == null ? Colors.Black : Color.FromRgb(c.R, c.G, c.B);
    }

    /// <summary>A short horizontal sample of a line pattern, on a white strip as Revit draws it.</summary>
    public sealed class LineSample : FrameworkElement
    {
        private const double PixelsPerFoot = 800; // a 3 mm dash is about 8 px
        private const double Thickness = 2;

        public static readonly DependencyProperty PatternProperty = DependencyProperty.Register(
            nameof(Pattern), typeof(LinePatternInfo), typeof(LineSample),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ColourProperty = DependencyProperty.Register(
            nameof(Colour), typeof(Rgb), typeof(LineSample),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public LinePatternInfo? Pattern
        {
            get => (LinePatternInfo?)GetValue(PatternProperty);
            set => SetValue(PatternProperty, value);
        }

        public Rgb? Colour
        {
            get => (Rgb?)GetValue(ColourProperty);
            set => SetValue(ColourProperty, value);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            var pen = new Pen(new SolidColorBrush(PatternSwatch.ToWpf(Colour)), Thickness);
            var segments = Pattern?.Segments;
            if (segments != null && segments.Length > 0)
            {
                // A dot is a zero-length mark: the round cap draws it.
                pen.DashStyle = new DashStyle(segments.Select(s => s * PixelsPerFoot / Thickness), 0);
                pen.DashCap = PenLineCap.Round;
            }
            dc.DrawLine(pen, new Point(6, h / 2), new Point(w - 6, h / 2));
        }
    }
}
