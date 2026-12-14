using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using GigabyteG25F2Hub.Services;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace GigabyteG25F2Hub;

public partial class App : System.Windows.Application
{
    private void Application_Startup(object sender, StartupEventArgs e)
    {
        if (e.Args.Contains("--self-test"))
        {
            int code = RunSelfTest();
            Environment.Exit(code);
            return;
        }

        if (e.Args.Contains("--fix-valorant"))
        {
            var (ok, msg) = GameOverlayCompatibilityService.ApplyValorantOverlayFix(1920, 1080);
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "valorant_fix_result.txt"), $"OK={ok} | {msg}", Encoding.UTF8);
            Environment.Exit(ok ? 0 : 1);
            return;
        }

        int capIdx = Array.IndexOf(e.Args, "--capture-screenshots");
        if (capIdx >= 0 && capIdx + 1 < e.Args.Length)
        {
            string outDir = e.Args[capIdx + 1];
            CaptureDocumentationScreenshots(outDir);
            Environment.Exit(0);
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }

    /// <summary>
    /// Verifies Valorant code parsing AND mathematically verifies 100% pixel-by-pixel mirror symmetry
    /// across Left/Right and Top/Bottom arms for closed '+' crosshairs and gap crosshairs (odd & even thickness).
    /// </summary>
    private static int RunSelfTest()
    {
        var sb = new StringBuilder();
        bool allPassed = true;

        string[] symmetryTestCodes =
        {
            "0;P;h;0;f;0;0t;1;0l;5;0o;0;0a;1;0f;0;1b;0",          // Odd thickness (1px) closed '+' plus
            "0;P;h;0;f;0;0t;2;0l;4;0o;0;0a;1;0f;0;1b;0",          // Even thickness (2px) Yay closed '+' plus
            "0;P;c;5;o;1;0t;2;0l;4;0o;0;0a;1;0f;0;1b;0",          // Outlined closed '+' plus
            "0;s;1;P;c;5;h;0;m;1;0l;4;0o;2;0a;1;0f;0;1b;0",       // TenZ even thickness (2px) gap cross
            "0;P;c;1;o;1;d;1;z;1;0t;1;0l;4;0o;2;0a;1;0f;0;1b;0",  // Odd thickness (1px) + dot + outlines
            "0;P;c;7;o;0.9;d;1;z;2;0t;2;0l;6;0o;3;0a;1;0f;0;1t;2;1l;2;1o;10;1a;0.5" // Full inner+outer+dot+outline
        };

        int n = CrosshairRenderer.BufferSize;
        foreach (string code in symmetryTestCodes)
        {
            bool ok = ValorantCodeParser.TryParse(code, out var profile, out string err);
            uint[] buf = CrosshairRenderer.RenderPixelBuffer(profile, 1.0, null, out bool oddGrid);
            int mirrorSum = oddGrid ? (n - 1) : (n - 2); // 320 for odd center 160; 319 for even center 159.5

            int mismatchesH = 0;
            int mismatchesV = 0;
            int nonZeroPixels = 0;

            int maxBound = oddGrid ? (n - 1) : (n - 2);
            for (int y = 0; y <= maxBound; y++)
            {
                for (int x = 0; x <= maxBound; x++)
                {
                    uint px = buf[y * n + x];
                    if (px != 0) nonZeroPixels++;

                    int mx = mirrorSum - x;
                    int my = mirrorSum - y;

                    if (buf[y * n + mx] != px) mismatchesH++;
                    if (buf[my * n + x] != px) mismatchesV++;
                }
            }

            bool symOk = ok && nonZeroPixels > 0 && mismatchesH == 0 && mismatchesV == 0;
            if (!symOk) allPassed = false;

            sb.AppendLine($"SYMMETRY_CHECK [{(symOk ? "PASS" : "FAIL")}] oddGrid={oddGrid} pixels={nonZeroPixels} mismatchH={mismatchesH} mismatchV={mismatchesV} code={code} err={err}");
        }

        using var ddc = new MonitorDdcService();
        var mons = ddc.RefreshMonitors();
        foreach (var m in mons)
        {
            sb.AppendLine($"MONITOR[{m.Index}]: '{m.DisplayTitle}' | Brand='{m.ManufacturerBrand}' | MaxHz={m.MaxHz} | AvailHz=[{string.Join(",", m.AvailableHz)}] | DDC={m.SupportsDdc}");
        }

        string reportPath = Path.Combine(AppContext.BaseDirectory, "selftest_report.txt");
        File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
        return allPassed ? 0 : 2;
    }

    /// <summary>
    /// Renders high-resolution PNG screenshots of all 5 application modules plus a zoomed 6x pixel-symmetry showcase
    /// for README documentation.
    /// </summary>
    private static void CaptureDocumentationScreenshots(string outDir)
    {
        Directory.CreateDirectory(outDir);

        var win = new MainWindow(headlessForScreenshots: true)
        {
            Width = 1260,
            Height = 820,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -3000, // Off-screen render so it doesn't flash in user's face while generating docs
            Top = -3000,
            ShowActivated = false,
            ShowInTaskbar = false
        };

        win.Show();
        PumpDispatcher();

        (int TabIdx, string FileName)[] shots =
        {
            (0, "01_crosshair_valorant_studio.png"),
            (1, "02_game_assist_eagle_eye.png"),
            (2, "03_system_dashboard_hud.png"),
            (3, "04_monitor_osd_color_control.png"),
            (4, "05_multi_monitor_compatibility.png")
        };

        foreach (var (tabIdx, fileName) in shots)
        {
            win.SelectTabForScreenshot(tabIdx);
            win.UpdateLayout();
            PumpDispatcher();

            if (win.Content is FrameworkElement rootElement)
            {
                int w = (int)Math.Round(rootElement.ActualWidth > 0 ? rootElement.ActualWidth : 1244);
                int h = (int)Math.Round(rootElement.ActualHeight > 0 ? rootElement.ActualHeight : 782);
                SaveElementPng(rootElement, w, h, Path.Combine(outDir, fileName));
            }
        }

        win.Close();

        // Also render a dedicated 8x zoomed Crosshair Pixel-Symmetry Showcase Card
        RenderCrosshairShowcaseCard(Path.Combine(outDir, "06_crosshair_pixel_symmetry_showcase.png"));
    }

    private static void RenderCrosshairShowcaseCard(string filePath)
    {
        var items = new (string Title, string Sub, string Code, bool Circle, bool DiagX)[]
        {
            ("Yay — Tâm Cộng (+) Khít 100%", "0;P;h;0;0l;4;0o;0;1b;0", "0;P;h;0;f;0;0l;4;0o;0;0a;1;0f;0;1b;0", false, false),
            ("TenZ — Cyan Classic (1-4-2-2)", "0;P;c;5;h;0;0l;4;0o;2;1b;0", "0;s;1;P;c;5;h;0;m;1;0l;4;0o;2;0a;1;0f;0;1b;0", false, false),
            ("Demon1 — Outlined 1px Crisp", "0;P;o;1;0t;1;0l;3;0o;2;1b;0", "0;P;o;1;0t;1;0l;3;0o;2;0a;1;0f;0;1b;0", false, false),
            ("Tactical Circle + Red Cross", "Vòng tròn + Tâm cộng + Chấm", "0;P;c;7;o;0.9;d;1;z;2;0t;2;0l;5;0o;4;0a;1;0f;0;1b;0", true, false)
        };

        var outer = new Border
        {
            Width = 1120,
            Height = 320,
            Background = new SolidColorBrush(Color.FromRgb(11, 14, 19)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(39, 50, 70)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 18, 22, 18)
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = "KIỂM CHỨNG ĐỘ ĐỐI XỨNG PIXEL 1:1 (PHÓNG ĐẠI 6X) — 4 CÁNH CÂN XỨNG TUYỆT ĐỐI",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 0)),
            Margin = new Thickness(0, 0, 0, 14)
        });

        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Height = 245 };
        foreach (var it in items)
        {
            ValorantCodeParser.TryParse(it.Code, out var prof, out _);
            prof.CircleEnabled = it.Circle;
            prof.CircleRadius = 11;
            prof.DiagonalXEnabled = it.DiagX;

            var bmp = CrosshairRenderer.RenderBitmap(prof);
            // Crop 41x41 center region (indices 140..180) so 6x zoom shows individual crisp pixels!
            var cropped = new CroppedBitmap(bmp, new Int32Rect(140, 140, 41, 41));

            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(19, 25, 35)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(39, 50, 70)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(6, 0, 6, 0),
                Padding = new Thickness(12)
            };

            var cs = new StackPanel();
            var previewBox = new Border
            {
                Height = 168,
                Background = new SolidColorBrush(Color.FromRgb(26, 34, 48)),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 10)
            };

            var img = new System.Windows.Controls.Image
            {
                Source = cropped,
                Width = 41 * 4,
                Height = 41 * 4,
                Stretch = Stretch.Fill,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            previewBox.Child = img;

            cs.Children.Add(previewBox);
            cs.Children.Add(new TextBlock
            {
                Text = it.Title,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249))
            });
            cs.Children.Add(new TextBlock
            {
                Text = it.Sub,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(0, 2, 0, 0)
            });

            card.Child = cs;
            grid.Children.Add(card);
        }

        stack.Children.Add(grid);
        outer.Child = stack;

        outer.Measure(new System.Windows.Size(1120, 320));
        outer.Arrange(new Rect(0, 0, 1120, 320));
        outer.UpdateLayout();

        SaveElementPng(outer, 1120, 320, filePath);
    }

    private static void SaveElementPng(FrameworkElement element, int width, int height, string path)
    {
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new DispatcherOperationCallback(_ =>
        {
            frame.Continue = false;
            return null;
        }), null);
        Dispatcher.PushFrame(frame);
    }
}
