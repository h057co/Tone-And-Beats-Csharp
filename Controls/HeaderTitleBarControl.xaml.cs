using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AudioAnalyzer.Controls;

public partial class HeaderTitleBarControl : UserControl
{
    private Window? ParentWindow => Window.GetWindow(this);

    public HeaderTitleBarControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ParentWindow != null)
        {
            ParentWindow.StateChanged += OnWindowStateChanged;
            ParentWindow.SizeChanged += OnWindowSizeChanged;
            UpdateMaximizeButtonVisual();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ParentWindow != null)
        {
            ParentWindow.StateChanged -= OnWindowStateChanged;
            ParentWindow.SizeChanged -= OnWindowSizeChanged;
        }
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        UpdateMaximizeButtonVisual();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SystemStatusBorder != null)
        {
            SystemStatusBorder.Visibility = e.NewSize.Width < 530 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public void UpdateMaximizeButtonVisual()
    {
        if (ParentWindow == null) return;
        MaximizeButton.Content = ParentWindow.WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ParentWindow == null) return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
        }
        else
        {
            ParentWindow.DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (ParentWindow != null)
        {
            ParentWindow.WindowState = WindowState.Minimized;
        }
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        if (ParentWindow == null) return;

        if (ParentWindow.WindowState == WindowState.Maximized)
        {
            ParentWindow.WindowState = WindowState.Normal;
        }
        else
        {
            ParentWindow.WindowState = WindowState.Maximized;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        ParentWindow?.Close();
    }
}
