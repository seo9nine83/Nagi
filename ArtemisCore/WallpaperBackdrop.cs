using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Artemis.Core
{
    internal sealed class WallpaperBackdrop
    {
        private readonly ResourceDictionary resources;
        private readonly WallpaperPictures pictures;
        private readonly MotionPublisher motion;
        private readonly Func<string, Task<string>> resolve;
        private readonly ImageBrush[] layers = { Layer(), Layer() };
        private readonly ImageBrush[] frost = { Layer(), Layer() };
        private bool glass;
        private string requested;
        private int generation;
        private int current;
        private int width;
        private WallpaperPicture shown;
        private bool loading;
        private bool light;
        private bool behindLogo;
        private WallpaperVeil level;

        public WallpaperBackdrop(ResourceDictionary resources, WallpaperPictures pictures, MotionPublisher motion, Func<string, Task<string>> resolve)
        {
            this.resources = resources;
            this.pictures = pictures;
            this.motion = motion;
            this.resolve = resolve;
            resources["ArtemisWallpaperLayerA"] = layers[0];
            resources["ArtemisWallpaperLayerB"] = layers[1];
            resources["ArtemisWallpaperFrostA"] = frost[0];
            resources["ArtemisWallpaperFrostB"] = frost[1];
            resources["ArtemisWallpaper"] = null;
            resources["ArtemisWallpaperVeil"] = 0d;
            resources["ArtemisIntroBackdrop"] = "Black";
        }

        private static ImageBrush Layer()
        {
            var brush = new ImageBrush { Stretch = Stretch.UniformToFill };
            // Animated brushes must stay mutable when WPF seals application resources.
            brush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0, TimeSpan.Zero));
            return brush;
        }

        internal void FileChanged(ArtemisSettings settings, string key)
        {
            if (settings.Wallpaper.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                settings.Wallpaper.StartsWith(key + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                _ = Apply(settings, light, reload: true);
        }

        internal void RefreshDisplay(ArtemisSettings settings) =>
            _ = Apply(settings, light, reload: shown == null && settings.Wallpaper.StartsWith("game:", StringComparison.Ordinal));

        public async Task Apply(ArtemisSettings settings, bool isLight, string previewPath = null, bool reload = false)
        {
            light = isLight;
            level = settings.WallpaperVeil;
            behindLogo = settings.WallpaperBehindLogo;
            var key = settings.Wallpaper ?? "";
            int pixels = DisplayRate.WidthOf(Application.Current?.MainWindow);
            var identity = previewPath ?? key;
            if (!reload && identity == requested && width == pixels && glass == !settings.PerformanceMode) { Publish(key); return; }
            glass = !settings.PerformanceMode;
            requested = identity;
            width = pixels;
            var ticket = ++generation;
            if (key.Length == 0) { Show(null, key); return; }
            loading = true;
            ResourceWriter.Set(resources, "ArtemisIntroBackdrop", "Black");
            WallpaperPicture picture = null;
            try
            {
                var path = previewPath ?? await resolve(key);
                if (ticket != generation) return;
                picture = await pictures.Load(path, pixels, glass);
            }
            catch (Exception e) { ArtemisLog.Error("Wallpaper could not be decoded", e); }
            var ui = layers[0].Dispatcher;
            await ui.InvokeAsync(() => { if (ticket == generation) Show(picture, key); });
        }

        internal void Detach()
        {
            CancelPending();
            foreach (var key in new[] { "ArtemisWallpaper", "ArtemisWallpaperLayerA", "ArtemisWallpaperLayerB", "ArtemisWallpaperFrostA", "ArtemisWallpaperFrostB", "ArtemisWallpaperVeil", "ArtemisIntroBackdrop" })
                resources.Remove(key);
        }

        internal void CancelPending() => generation++;

        private void Show(WallpaperPicture picture, string key)
        {
            loading = false;
            if (shown != picture)
            {
                var previous = current;
                current = 1 - current;
                var next = layers[current];
                next.ImageSource = picture?.Image;
                var duration = motion.Profile.Scene;
                Animate(previous, new DoubleAnimation(layers[previous].Opacity, 0, duration));
                Animate(current, new DoubleAnimation(0, 1, duration));
                shown = picture;
                resources["ArtemisWallpaper"] = picture?.Image;
            }
            frost[current].ImageSource = glass ? picture?.Frost : null;
            Publish(key);
        }

        private void Animate(int index, DoubleAnimation animation)
        {
            var clock = motion.Paced(animation).CreateClock();
            layers[index].ApplyAnimationClock(Brush.OpacityProperty, clock);
            frost[index].ApplyAnimationClock(Brush.OpacityProperty, clock);
        }

        internal static string Intro(bool enabled, bool palette, bool ready) =>
            !enabled ? "Black" : palette ? "Palette" : ready ? "Picture" : "Black";

        private void Publish(string key)
        {
            ResourceWriter.Set(resources, "ArtemisWallpaperVeil", shown == null ? 0d : WallpaperPictures.Veil(shown.Luminance, light, level));
            ResourceWriter.Set(resources, "ArtemisIntroBackdrop", Intro(behindLogo, key.Length == 0 || (!loading && shown == null), !loading && shown != null));
        }
    }
}
