using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Nagi.Core
{
    internal static class SteamTrailerUri
    {
        public static Uri Parse(string value, params string[] extensions)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                !uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) ||
                !Array.Exists(extensions, extension => uri.AbsolutePath.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
                return null;

            return uri.Scheme == Uri.UriSchemeHttps ? uri : new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }
    }

    // uBlock Origin Lite, shipped beside the plugin, for the pages shown inside Playnite.
    internal static class Adblock
    {
        public static async Task Add(CoreWebView2 browser)
        {
            var folder = Path.Combine(Path.GetDirectoryName(typeof(Adblock).Assembly.Location), "Adblock");
            if (!File.Exists(Path.Combine(folder, "manifest.json"))) return;
            try
            {
                await browser.Profile.AddBrowserExtensionAsync(folder);
            }
            catch (Exception error)
            {
                NagiLog.Info("Adblock: not added (" + error.GetBaseException().Message + ")");
            }
        }

        public static CoreWebView2EnvironmentOptions Options() =>
            new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required") { AreBrowserExtensionsEnabled = true };
    }

    internal sealed class SteamTrailerVideo : IDisposable
    {
        private const string PlayerHost = "nagi-trailer.example";
        private const string PlayerPage = "https://" + PlayerHost + "/player.html";
        private const string YouTubePage = "https://" + PlayerHost + "/youtube.html";
        private string page = PlayerPage;
        private const string WatchPage = "https://www.youtube.com/watch?v=";
        // YouTube's own watch page with only its player showing: for videos it won't let others embed (age-restricted
        // ones), played with the account signed in to this profile. Talks to the player page's messages.
        private const string OnlyThePlayer =
            "(function(){if(!/(^|\\.)youtube\\.com$/.test(location.hostname)||location.pathname!=='/watch'||window.top!==window)return;" +
            "var host=window.chrome.webview,opened=false,held=false,asked=false,waited=0;" +
            "var css='html,body{overflow:hidden!important;background:#000!important}' +" +
            "'#movie_player{position:fixed!important;left:0!important;top:0!important;width:100vw!important;height:100vh!important;z-index:2147483647!important;background:#000!important}' +" +
            "'#movie_player .html5-video-container,#movie_player video{width:100%!important;height:100%!important;left:0!important;top:0!important;object-fit:contain!important}' +" +
            "'#masthead-container,#secondary,#below,#guide,tp-yt-app-drawer,.ytp-chrome-top,.ytp-chrome-bottom,.ytp-gradient-top,.ytp-gradient-bottom,.ytp-pause-overlay,.ytp-ce-element,.ytp-endscreen-content{display:none!important}';" +
            "css+='body *{visibility:hidden!important}#movie_player,#movie_player *{visibility:visible!important}';" +
            "var style=document.createElement('style');style.textContent=css;if(document.documentElement)document.documentElement.appendChild(style);" +
            "host.addEventListener('message',function(e){var v=document.querySelector('#movie_player video'),c=String(e.data);if(!v)return;" +
            "if(c==='pause'){held=true;v.pause();}else if(c==='play'){held=false;v.play();}else if(c.indexOf('seek ')===0)v.currentTime=Number(c.slice(5));});" +
            "setInterval(function(){var root=document.head||document.documentElement;if(root&&!style.isConnected)root.appendChild(style);" +
            "var p=document.querySelector('#movie_player'),v=p&&p.querySelector('video');waited++;" +
            "if(!opened&&!asked&&waited>12&&document.querySelector('yt-playability-error-supported-renderers a[href*=\"accounts.google.com\"],ytd-player-error-message-renderer a[href*=\"accounts.google.com\"]')){asked=true;host.postMessage('signin');}" +
            "if(!v)return;var ad=p.classList.contains('ad-showing');" +
            "if(!v.dataset.nagi){v.dataset.nagi='1';v.addEventListener('ended',function(){if(!p.classList.contains('ad-showing'))host.postMessage('ended');});window.dispatchEvent(new Event('resize'));}" +
            "if(v.paused&&!held&&!v.ended)v.play().catch(function(){});" +
            "if(!v.paused&&v.currentTime>0&&!opened){opened=true;host.postMessage('opened');window.dispatchEvent(new Event('resize'));}" +
            "if(opened&&!ad)host.postMessage('time '+v.currentTime+' '+(isFinite(v.duration)?v.duration:'-'));},250);})();";
        private string video;
        private bool watching;

        private readonly Panel surface;
        private readonly WebView2CompositionControl view;
        // Black over the page while YouTube's own loads.
        private readonly Border curtain = new Border { Background = System.Windows.Media.Brushes.Black, Visibility = System.Windows.Visibility.Collapsed };
        private readonly string profileFolder;
        private bool disposed;

        public SteamTrailerVideo(Panel surface, string profileFolder)
        {
            this.surface = surface;
            this.profileFolder = profileFolder;
            view = new WebView2CompositionControl { Focusable = false, IsHitTestVisible = false };
            surface.Children.Add(view);
            surface.Children.Add(curtain);
        }

        public event Action Opened;
        public event Action Ended;
        public event Action<string> Failed;
        // YouTube asks for an account before it will play the video.
        public event Action<string> SignInNeeded;

        public TimeSpan Position { get; private set; }
        public TimeSpan? Duration { get; private set; }

        public async Task Open(Uri uri)
        {
            try
            {
                var youTube = uri.Scheme == "youtube";
                page = youTube ? YouTubePage : PlayerPage;
                var environment = await CoreWebView2Environment.CreateAsync(null, profileFolder, Adblock.Options());
                if (disposed) return;
                await view.EnsureCoreWebView2Async(environment);
                if (disposed) return;

                var browser = view.CoreWebView2;
                await Adblock.Add(browser);
                if (disposed) return;
                var folder = Path.Combine(Path.GetDirectoryName(typeof(SteamTrailerVideo).Assembly.Location), "Trailer");
                browser.SetVirtualHostNameToFolderMapping(PlayerHost, folder, CoreWebView2HostResourceAccessKind.Deny);
                browser.Settings.AreDefaultContextMenusEnabled = false;
                browser.Settings.AreDevToolsEnabled = false;
                browser.Settings.IsStatusBarEnabled = false;
                browser.NavigationStarting += (sender, args) => args.Cancel = watching ? !OnYouTube(args.Uri) : args.Uri != page;
                if (youTube)
                {
                    video = uri.AbsolutePath.Split(',')[0];
                    await browser.AddScriptToExecuteOnDocumentCreatedAsync(OnlyThePlayer);
                    if (disposed) return;
                }
                browser.NewWindowRequested += (sender, args) => args.Handled = true;
                browser.PermissionRequested += (sender, args) => args.State = CoreWebView2PermissionState.Deny;
                browser.WebMessageReceived += Receive;
                browser.ProcessFailed += (sender, args) => Failed?.Invoke(args.ProcessFailedKind.ToString());
                browser.NavigationCompleted += (sender, args) =>
                {
                    if (disposed || watching) return;
                    if (args.IsSuccess) Send("open " + (youTube ? uri.AbsolutePath : uri.AbsoluteUri));
                    else Failed?.Invoke(args.WebErrorStatus.ToString());
                };
                browser.Navigate(page);
            }
            catch (Exception exception)
            {
                if (!disposed) Failed?.Invoke(exception.GetBaseException().Message);
            }
        }

        public void Play() => Send("play");
        public void Pause() => Send("pause");

        public void Seek(TimeSpan target)
        {
            Position = target;
            Send("seek " + target.TotalSeconds.ToString(CultureInfo.InvariantCulture));
        }

        private static bool OnYouTube(string address) =>
            Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host == "youtube.com" || uri.Host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase));

        private void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (disposed || !(watching ? OnYouTube(args.Source) : args.Source == page)) return;
            var message = args.TryGetWebMessageAsString();
            if (message == "opened")
            {
                curtain.Visibility = System.Windows.Visibility.Collapsed;
                Opened?.Invoke();
            }
            else if (message == "ended") Ended?.Invoke();
            else if (message == "signin") SignInNeeded?.Invoke(video);
            else if (message.StartsWith("failed ", StringComparison.Ordinal))
            {
                if (video != null && !watching)
                {
                    NagiLog.Info("Trailer: " + message.Substring(7) + "; playing the video's own page");
                    watching = true;
                    // Black until the player alone is on the page.
                    curtain.Visibility = System.Windows.Visibility.Visible;
                    view.CoreWebView2.Navigate(WatchPage + Uri.EscapeDataString(video));
                }
                else Failed?.Invoke(message.Substring(7));
            }
            else if (message.StartsWith("time ", StringComparison.Ordinal))
            {
                var times = message.Split(' ');
                if (times.Length != 3) return;
                Position = ReadTime(times[1]) ?? Position;
                Duration = ReadTime(times[2]);
            }
        }

        private static TimeSpan? ReadTime(string time) =>
            double.TryParse(time, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) &&
            seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

        private void Send(string message)
        {
            if (!disposed) view.CoreWebView2?.PostWebMessageAsString(message);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            surface.Children.Remove(view);
            surface.Children.Remove(curtain);
            view.Dispose();
        }
    }
}
