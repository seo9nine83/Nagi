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
            "if(Math.abs(y)>0.25)window.scrollBy(0,y*28);}requestAnimationFrame(step);}requestAnimationFrame(step);})();";

        private readonly InputRouter input;
        private readonly string profileFolder;

        public StoreBrowser(InputRouter input, string profileFolder)
        {
            this.input = input;
            this.profileFolder = profileFolder;
        }

        // Steam's date-of-birth question, answered once with an adult's date so its pages open straight away.
        private static void PassAgeGate(CoreWebView2 browser)
        {
            foreach (var domain in new[] { "store.steampowered.com", "steamcommunity.com" })
            {
                foreach (var pair in new[] { new[] { "birthtime", "410227201" }, new[] { "lastagecheckage", "1-0-1983" },
                    new[] { "wants_mature_content", "1" }, new[] { "mature_content", "1" } })
                    browser.CookieManager.AddOrUpdateCookie(browser.CookieManager.CreateCookie(pair[0], pair[1], domain, "/"));
            }
        }

        // False when this PC has no WebView2, so the caller can use the default browser. Call on the UI thread.
        public bool Show(string url)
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
                    var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                    var environment = await CoreWebView2Environment.CreateAsync(null, profileFolder, options);
                    await view.EnsureCoreWebView2Async(environment);
                    var browser = view.CoreWebView2;
                    browser.Settings.AreDevToolsEnabled = false;
                    PassAgeGate(browser);
                    browser.NewWindowRequested += (sender, args) =>
                    {
                        args.Handled = true;
                        browser.Navigate(args.Uri);
                    };
                    await browser.AddScriptToExecuteOnDocumentCreatedAsync(PadScroll);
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
