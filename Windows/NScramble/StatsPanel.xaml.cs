using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NScramble.Core;
using Windows.Globalization.DateTimeFormatting;

namespace NScramble;

/// <summary>
/// Side table: today's date, period averages, ao5/ao12/ao100, and all of today's solves
/// (as App/Sources/StatsPanel.swift). One grid for everything, so the solves line up with the stats.
/// </summary>
public sealed partial class StatsPanel : UserControl
{
    /// <summary>Weekday, month, day and year in the user's locale and order (the Mac's <c>.dateTime</c> format).</summary>
    private static readonly DateTimeFormatter DateFormatter = new("dayofweek.abbreviated month.abbreviated day year");

    public StatsPanel()
    {
        InitializeComponent();
    }

    internal void Update(StatsSummary? stats, IReadOnlyList<Solve> todaysSolves, DateTime now)
    {
        Table.Children.Clear();
        Table.RowDefinitions.Clear();

        var date = Text(DateFormatter.Format(now));
        date.FontWeight = FontWeights.Bold;
        date.HorizontalAlignment = HorizontalAlignment.Center;
        AddRow(spanning: date);
        AddSeparator();

        AddRow(null, Text("avg", "TextFillColorTertiaryBrush"));
        AddStat("today", stats?.Today);
        AddStat("7 days", stats?.Last7Days);
        AddStat("30 days", stats?.Last30Days);
        AddRow(spanning: new Border { Height = 14 });
        AddStat("ao5", stats?.Ao5);
        AddStat("ao12", stats?.Ao12);
        AddStat("ao100", stats?.Ao100);

        if (todaysSolves.Count > 0)
        {
            AddSeparator();
            AddRow(spanning: Text("Today's scrambles", "TextFillColorTertiaryBrush"));
            foreach (var solve in todaysSolves)
            {
                var finished = DateTimeOffset.FromUnixTimeMilliseconds(solve.CreatedAt).LocalDateTime;
                AddRow(Text(finished.ToString("t"), "TextFillColorTertiaryBrush"), Text(solve.Text));
            }
        }
    }

    private void AddStat(string title, Stat? stat) =>
        AddRow(Text(title, "TextFillColorSecondaryBrush"), Text(stat?.Text ?? "–"));

    private void AddSeparator() =>
        AddRow(spanning: new Border
        {
            Height = 1,
            Margin = new Thickness(0, 8, 0, 8),
            Background = Brush("DividerStrokeColorDefaultBrush"),
        });

    private void AddRow(FrameworkElement? label, FrameworkElement value)
    {
        var row = NewRow();
        if (label is not null)
        {
            Place(label, row, 0);
        }
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Place(value, row, 1);
    }

    private void AddRow(FrameworkElement spanning)
    {
        Place(spanning, NewRow(), 0);
        Grid.SetColumnSpan(spanning, 2);
    }

    private int NewRow()
    {
        Table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return Table.RowDefinitions.Count - 1;
    }

    private void Place(FrameworkElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Table.Children.Add(element);
    }

    private static TextBlock Text(string text, string brush = "TextFillColorPrimaryBrush") => new()
    {
        Text = text,
        FontFamily = (FontFamily)Application.Current.Resources["MonoFont"],
        FontSize = 15,
        Foreground = Brush(brush),
    };

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private void Scroller_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Frame.MinHeight = e.NewSize.Height;
    }
}
