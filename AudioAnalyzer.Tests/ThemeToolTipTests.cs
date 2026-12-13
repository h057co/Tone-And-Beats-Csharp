using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace AudioAnalyzer.Tests;

public class ThemeToolTipTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("IosDark")]
    [InlineData("Brutalist")]
    [InlineData("Blue")]
    [InlineData("Light")]
    [InlineData("IosLight")]
    public void ToolTip_UsaLosColoresDelTemaConContrasteLegible(string theme)
    {
        var (text, background, themeText, themeBackground) = RunSta(() =>
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registra el esquema pack://
            var toolTip = new ToolTip { Content = "Texto de ejemplo" };
            foreach (var file in new[] { "CommonStyles", $"{theme}Theme" })
                toolTip.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri($"/ToneAndBeatsByHostility;component/Themes/{file}.xaml", UriKind.Relative)
                });
            toolTip.Measure(new Size(500, 500));
            toolTip.Arrange(new Rect(toolTip.DesiredSize));
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded); // resuelve los bindings diferidos

            var textBlock = FindChild<TextBlock>(toolTip);
            Assert.NotNull(textBlock);
            return (((SolidColorBrush)textBlock.Foreground).Color, ((SolidColorBrush)toolTip.Background).Color,
                (toolTip.TryFindResource("ToolTipForegroundBrush") as SolidColorBrush)?.Color,
                (toolTip.TryFindResource("ToolTipBackgroundBrush") as SolidColorBrush)?.Color);
        });

        Assert.Equal(themeText, text);
        Assert.Equal(themeBackground, background);
        Assert.Equal(255, background.A);
        var ratio = Contrast(text, background);
        Assert.True(ratio >= 4.5, $"{theme}: contraste {ratio:F2}:1 ({text} sobre {background})");
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindChild<T>(child)) is { } found) return found;
        }
        return null;
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static T RunSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() => { try { result = action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new InvalidOperationException(error.Message, error);
        return result;
    }
}
