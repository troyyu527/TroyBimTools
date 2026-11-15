using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AutoSheetGenerator.Models;

namespace AutoSheetGenerator.Views;

/// <summary>Draws a SheetSketch scaled to fit: the title block, the drawing area, and the planned view boxes.</summary>
public sealed class SheetSketchView : FrameworkElement
{
    public static readonly DependencyProperty SketchProperty = DependencyProperty.Register(nameof(Sketch), typeof(SheetSketch),
        typeof(SheetSketchView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public SheetSketchView()
    {
        ClipToBounds = true;
    }

    public SheetSketch? Sketch
    {
        get => (SheetSketch?)GetValue(SketchProperty);
        set => SetValue(SketchProperty, value);
    }

    private static readonly Pen OutlinePen = new(new SolidColorBrush(Color.FromRgb(0x1E, 0x23, 0x29)), 1.5);
    private static readonly Pen AreaPen = new(new SolidColorBrush(Color.FromRgb(0x8F, 0x99, 0xA4)), 1) { DashStyle = DashStyles.Dash };
    private static readonly Pen ViewPen = new(new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)), 1.2);
    private static readonly Brush ViewFill = new SolidColorBrush(Color.FromArgb(0x22, 0x2E, 0x7D, 0x32));
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(0x5B, 0x65, 0x70));

    protected override void OnRender(DrawingContext dc)
    {
        if (Sketch is not { } sketch || ActualWidth < 20 || ActualHeight < 20)
        {
            return;
        }

        // Fit the sheet and every view, so a view larger than the sheet is seen overflowing it, not cut off.
        Box sheet = sketch.TitleBlock;
        Box all = sketch.Views.Aggregate(sheet, (u, v) => new Box(Math.Min(u.MinX, v.Box.MinX), Math.Min(u.MinY, v.Box.MinY),
            Math.Max(u.MaxX, v.Box.MaxX), Math.Max(u.MaxY, v.Box.MaxY)));
        double scale = Math.Min((ActualWidth - 10) / all.Width, (ActualHeight - 10) / all.Height);
        double offsetX = (ActualWidth - all.Width * scale) / 2, offsetY = (ActualHeight - all.Height * scale) / 2;
        Rect ToScreen(Box b) => new(offsetX + (b.MinX - all.MinX) * scale, offsetY + (all.MaxY - b.MaxY) * scale, b.Width * scale, b.Height * scale);

        dc.DrawRectangle(Brushes.White, OutlinePen, ToScreen(sheet));
        dc.DrawRectangle(null, AreaPen, ToScreen(sketch.DrawingArea));
        foreach (SketchView view in sketch.Views)
        {
            Rect r = ToScreen(view.Box);
            dc.DrawRectangle(ViewFill, view.SizeIsKnown ? ViewPen : new Pen(ViewPen.Brush, 1) { DashStyle = DashStyles.Dot }, r);
            var text = new FormattedText(view.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, TextBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(10, r.Width - 6), MaxLineCount = 2, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(text, new Point(r.X + 3, r.Y + 3));
        }

        if (!sketch.OutlineIsKnown)
        {
            var note = new FormattedText("Title block size not known yet: D-size shown", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            Rect sheetRect = ToScreen(sheet);
            dc.DrawText(note, new Point(sheetRect.X + 4, sheetRect.Bottom - 16));
        }
    }
}
