using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace RegistroVoti;

internal sealed partial class RegisterWindow
{
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    private sealed record ChartPoint(string Date, double Mean, IReadOnlyList<Grade> Grades, double? GradeValue = null);

    private static StackPanel Trend(Book book, bool subject = false)
    {
        var panel = Column(8);
        var grades = book.grades.OrderBy(g => g.date, StringComparer.Ordinal).ThenBy(g => g.ts).ToArray();
        if (grades.Length == 0)
        {
            panel.Children.Add(Text("Aggiungi il primo voto.", 14));
            return panel;
        }

        var points = new List<ChartPoint>();
        if (subject)
        {
            double total = 0;
            foreach (var grade in grades)
            {
                total += grade.value;
                points.Add(new(grade.date, total / (points.Count + 1), [grade], grade.value));
            }
            panel.Children.Add(Text("Punti: voti · Linea: media progressiva", 12));
        }
        else
        {
            var cumulative = new List<Grade>();
            foreach (var day in grades.GroupBy(g => g.date))
            {
                cumulative.AddRange(day);
                points.Add(new(day.Key, Core.Average(book with { grades = cumulative }), day.ToArray()));
            }
        }

        var canvas = new Canvas { Height = 160, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var caption = Text("", 14);
        var detail = Text("", 13);
        detail.Foreground = SecondaryInk;
        panel.Children.Add(canvas);
        panel.Children.Add(caption);
        panel.Children.Add(detail);
        var values = points.SelectMany(point => point.GradeValue is double grade ? new[] { point.Mean, grade } : [point.Mean]);
        double low = Math.Floor(values.Min());
        double high = Math.Max(low + 1, Math.Ceiling(values.Max()));
        int selected = points.Count - 1;
        const double left = 42, rightInset = 25, top = 12, bottom = 132;

        double X(int index)
        {
            double width = Math.Max(1, canvas.ActualWidth - left - rightInset);
            return left + width * (points.Count == 1 ? .5 : (double)index / (points.Count - 1));
        }
        double Y(double value) => bottom - (value - low) / (high - low) * (bottom - top);

        void Draw()
        {
            canvas.Children.Clear();
            if (canvas.ActualWidth <= left + rightInset) return;
            var accent = Accent.Color;
            var gridBrush = new SolidColorBrush(Color.FromArgb(64, accent.R, accent.G, accent.B));
            foreach (double tick in new[] { high, (high + low) / 2, low })
            {
                double y = Y(tick);
                canvas.Children.Add(new Line
                {
                    X1 = left, X2 = canvas.ActualWidth - rightInset, Y1 = y, Y2 = y,
                    Stroke = gridBrush, StrokeThickness = 1
                });
                var label = Text(tick.ToString("0.##", Italian), 11);
                label.Width = left - 8;
                label.TextAlignment = TextAlignment.Right;
                Canvas.SetTop(label, y - 8);
                canvas.Children.Add(label);
            }
            var path = new Polyline { Stroke = Accent, StrokeThickness = 2.5, IsHitTestVisible = false };
            for (int i = 0; i < points.Count; i++)
                path.Points.Add(new Point(X(i), Y(points[i].Mean)));
            canvas.Children.Add(path);

            double labelWidth = 44 * (1 + .15 * textScale);
            double lastLabel = double.NegativeInfinity;
            string? lastDate = null;
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[i];
                double x = X(i);
                double size = i == selected ? 9 : 5;
                var dot = new Ellipse { Width = size, Height = size, Fill = i == selected ? Accent : Ink, IsHitTestVisible = false };
                Canvas.SetLeft(dot, x - size / 2);
                Canvas.SetTop(dot, Y(point.GradeValue ?? point.Mean) - size / 2);
                canvas.Children.Add(dot);
                if (point.Date == lastDate || x - lastLabel < labelWidth ||
                    (i < points.Count - 1 && X(points.Count - 1) - x < labelWidth && point.Date != points[^1].Date))
                    continue;
                string dateLabel = DateOnly.TryParse(point.Date, out var date) ? date.ToString("dd/MM", Italian) : point.Date;
                var label = Text(dateLabel, 11);
                label.Width = labelWidth;
                label.TextAlignment = TextAlignment.Center;
                Canvas.SetLeft(label, x - labelWidth / 2);
                Canvas.SetTop(label, bottom + 7);
                canvas.Children.Add(label);
                lastDate = point.Date;
                lastLabel = x;
            }
        }

        void ShowSelection()
        {
            var point = points[selected];
            string date = DateOnly.TryParse(point.Date, out var day) ? day.ToString("dd/MM/yyyy", Italian) : point.Date;
            caption.Text = $"{date} · Media {point.Mean.ToString("0.00", Italian)}";
            detail.Text = string.Join(" · ", point.Grades.Select(g => $"{g.subject} {g.label}"));
        }

        canvas.SizeChanged += (_, _) => Draw();
        canvas.Tapped += (_, e) =>
        {
            double width = Math.Max(1, canvas.ActualWidth - left - rightInset);
            double fraction = (e.GetPosition(canvas).X - left) / width;
            selected = Math.Clamp((int)Math.Round(fraction * (points.Count - 1)), 0, points.Count - 1);
            ShowSelection();
            Draw();
        };
        ShowSelection();
        return panel;
    }
}
