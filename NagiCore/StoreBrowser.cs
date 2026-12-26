using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Nagi.Core
{
    // A web page over the whole screen, inside Playnite. B or Escape closes it; the right or left stick scrolls it.
    internal sealed class StoreBrowser
    {
        // Chromium reads the pad itself: the sticks scroll the page.
        private const string PadScroll =
            "(function(){function step(){var pads=navigator.getGamepads?navigator.getGamepads():[];" +
            "for(var i=0;i<pads.length;i++){var p=pads[i];if(!p)continue;" +
            "var y=Math.abs(p.axes[3]||0)>Math.abs(p.axes[1]||0)?p.axes[3]:p.axes[1];" +
            "if(Math.abs(y)>0.25)(window.nagiScroll||window).scrollBy(0,y*28);}requestAnimationFrame(step);}requestAnimationFrame(step);})();";

        // Steam's event pop-up scrolls its own panel, not the window.
        private const string InnerScroll =
            "setInterval(function(){var best=null,area=0;document.querySelectorAll('div').forEach(function(d){" +
            "if(d.scrollHeight<d.clientHeight+40||!/(auto|scroll)/.test(getComputedStyle(d).overflowY))return;" +
            "var a=d.clientWidth*d.clientHeight;if(a>area){area=a;best=d;}});window.nagiScroll=best;},700);";

        private readonly InputRouter input;
        private readonly string profileFolder;

        public StoreBrowser(InputRouter input, string profileFolder)
        {
            this.input = input;
            this.profileFolder = profileFolder;
        }

        // False when this PC has no WebView2, so the caller can use the default browser. Call on the UI thread.
        public bool Show(string url, bool popup = false)
        {
            try
            {
                CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch (Exception error)
            {
                NagiLog.Info("Store: no WebView2 runtime (" + error.GetType().Name + ")");
                return false;
            }

            var view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(27, 40, 56) };
            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                WindowState = WindowState.Maximized,
                ShowInTaskbar = false,
                Background = new SolidColorBrush(Color.FromRgb(27, 40, 56)),
                Content = view,
                Owner = Application.Current?.MainWindow
            };
            if (popup)
            {
                // A window over Playnite, the page behind showing around it.
                window.WindowState = WindowState.Normal;
                window.Width = SystemParameters.PrimaryScreenWidth * 0.62;
                window.Height = SystemParameters.PrimaryScreenHeight * 0.9;
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.BorderBrush = new SolidColorBrush(Color.FromRgb(70, 90, 112));
                window.BorderThickness = new Thickness(1);
            }

            var failed = false;
            // Closed a moment after the press, so Playnite's own copy of B still lands here and not on the page behind.
            var closing = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
            closing.Tick += (s, e) =>
            {
                closing.Stop();
                window.Close();
            };
            Action close = () => closing.Start();
            KeyEventHandler keys = (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                close();
            };
            window.PreviewKeyDown += keys;
            view.KeyDown += keys;
            window.Loaded += async (s, e) =>
            {
                try
                {
                    var environment = await CoreWebView2Environment.CreateAsync(null, profileFolder);
                    await view.EnsureCoreWebView2Async(environment);
                    var browser = view.CoreWebView2;
                    browser.Settings.AreDevToolsEnabled = false;
                    browser.NewWindowRequested += (sender, args) =>
                    {
                        args.Handled = true;
                        browser.Navigate(args.Uri);
                    };
                    await browser.AddScriptToExecuteOnDocumentCreatedAsync(PadScroll);
                    if (popup) await browser.AddScriptToExecuteOnDocumentCreatedAsync(InnerScroll);
                    browser.Navigate(url);
                    view.Focus();
                }
                catch (Exception error)
                {
                    NagiLog.Error("Store: the browser could not load the page", error);
                    failed = true;
                    window.Close();
                }
            };

            input.PadBackPressed += close;
            try
            {
                window.ShowDialog();
            }
            finally
            {
                input.PadBackPressed -= close;
                closing.Stop();
                view.Dispose();
                Application.Current?.MainWindow?.Activate();
            }

            return !failed;
        }
    }
}
