using System.Diagnostics;
using System.Windows;
using AudioAnalyzer.Helpers;
using AudioAnalyzer.ViewModels;
using AudioAnalyzer.Themes;

namespace AudioAnalyzer;

public partial class MainWindow : Window
{
    private MainViewModel? ViewModel => DataContext as MainViewModel;
    private bool _isUpdatingScale;

    public MainWindow()
    {
        InitializeComponent();
        
        // Cap initial height to available screen work area (primary screen)
        var workArea = SystemParameters.WorkArea;
        if (Height > workArea.Height)
        {
            Height = workArea.Height;
        }

        LogoImage.Source = EmbeddedResourceHelper.LoadImage("HOST_BLANCO.png");
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            WaveformDisplay.SeekRequested += WaveformDisplay_SeekRequested;
        }

        ThemeManager.ThemeChanged += OnThemeChanged;
        UpdateLogoForTheme();
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(() => UpdateLogoForTheme());
    }

    private void AboutButton_Click(object sender, RoutedEventArgs e)
    {
        var aboutWindow = new AboutWindow(ViewModel?.UpdateService)
        {
            Owner = this
        };
        aboutWindow.ShowDialog();
    }

    private void UpdateLogoForTheme()
    {
        try
        {
            var currentTheme = ThemeManager.CurrentTheme;
            
            if (currentTheme == "Light" || currentTheme == "iOS Light")
            {
                LogoImage.Source = EmbeddedResourceHelper.LoadImage("HOST_NEGRO.png");
            }
            else
            {
                LogoImage.Source = EmbeddedResourceHelper.LoadImage("HOST_BLANCO.png");
            }
        }
        catch (Exception ex)
        {
            Services.LoggerService.Log($"MainWindow.UpdateLogoForTheme - Error: {ex.Message}");
        }
    }

    private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = e.Uri.AbsoluteUri,
                UseShellExecute = true
            });
            e.Handled = true;
        }
        catch (Exception ex)
        {
            Services.LoggerService.Log($"MainWindow.Hyperlink_RequestNavigate - Error: {ex.Message}");
        }
    }

    private void WaveformDisplay_SeekRequested(object? sender, double position)
    {
        ViewModel?.SeekToPosition(position);
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.WaveformData))
        {
            if (ViewModel?.WaveformData != null)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    WaveformDisplay.SetWaveformData(ViewModel.WaveformData);
                });
            }
            else
            {
                Dispatcher.BeginInvoke(() =>
                {
                    WaveformDisplay.Clear();
                });
            }
        }
        
        if (e.PropertyName == nameof(MainViewModel.WaveformPosition))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (ViewModel != null)
                {
                    WaveformDisplay.Position = ViewModel.WaveformPosition;
                }
            });
        }
    }

    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        ViewModel?.HandleDragEnter(e);
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        ViewModel?.HandleDragLeave();
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.HandleDrop(e);
            
            if (!ViewModel.IsAnalyzingInProgress && !string.IsNullOrEmpty(ViewModel.FilePath))
            {
                ViewModel.ExecuteAnalyzeCommand();
            }
        }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isUpdatingScale)
        {
            Dispatcher.BeginInvoke(UpdateContentScale, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Calculates and applies uniform scale to fit all content vertically
    /// while keeping the width responsive (filling available space).
    /// </summary>
    private void UpdateContentScale()
    {
        if (_isUpdatingScale) return;
        _isUpdatingScale = true;

        try
        {
            // Reset scale to measure natural content size
            ContentScale.ScaleX = 1;
            ContentScale.ScaleY = 1;

            // Measure content at full scale to get desired height
            ContentGrid.Measure(new Size(ContentGrid.ActualWidth > 0 ? ContentGrid.ActualWidth : ActualWidth, double.PositiveInfinity));
            double contentDesiredHeight = ContentGrid.DesiredSize.Height;

            // Available height for content = window inner area minus title bar and margins
            // Border Margin=10 (top+bottom=20) + TitleBar=24 + Grid Margin=5 (top+bottom=10)
            double availableHeight = ActualHeight - 54;

            if (contentDesiredHeight > 0 && availableHeight > 0 && contentDesiredHeight > availableHeight)
            {
                double scale = availableHeight / contentDesiredHeight;
                ContentScale.ScaleX = scale;
                ContentScale.ScaleY = scale;
            }
        }
        finally
        {
            _isUpdatingScale = false;
        }
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            var screen = SystemParameters.WorkArea;
            MaxHeight = screen.Height + 16;
            MaxWidth = screen.Width + 16;
        }
        else
        {
            MaxHeight = double.PositiveInfinity;
            MaxWidth = double.PositiveInfinity;
        }

        TitleBarControl?.UpdateMaximizeButtonVisual();
    }

    protected override void OnClosed(EventArgs e)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        if (ViewModel != null)
        {
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }
        WaveformDisplay.SeekRequested -= WaveformDisplay_SeekRequested;
        base.OnClosed(e);
    }
}