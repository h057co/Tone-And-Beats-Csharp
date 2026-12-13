using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioAnalyzer.ViewModels;

namespace AudioAnalyzer.Controls;

public partial class BpmKeyResultsControl : UserControl
{
    private MainViewModel? ViewModel => DataContext as MainViewModel;

    public BpmKeyResultsControl()
    {
        InitializeComponent();
    }

    private void BpmText_LeftClick(object sender, MouseButtonEventArgs e)
    {
        ViewModel?.SwapBpmValues();
    }

    private void BpmSwap_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.SwapBpmValues();
    }

    private void KeyText_Click(object sender, MouseButtonEventArgs e)
    {
        ViewModel?.ToggleKeyDisplay();
    }
}
