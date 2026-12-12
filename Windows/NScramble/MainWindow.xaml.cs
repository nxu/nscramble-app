using Microsoft.UI.Xaml;

namespace NScramble;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ShowNewScramble();
    }

    private void NewScramble_Click(object sender, RoutedEventArgs e) => ShowNewScramble();

    private void ShowNewScramble()
    {
        ScrambleText.Text = Core.RandomScramble().Scramble;
    }
}
