using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Artemis.Core
{
    public enum IntroPhase { Off, Waiting, Showing, Leaving }

    // What the start-up logo does next, kept apart from WPF so it can be tested.
    public sealed class IntroSteps
    {
        public IntroSteps(bool wanted)
        {
            Phase = wanted ? IntroPhase.Waiting : IntroPhase.Off;
        }

        public IntroPhase Phase { get; private set; }

        public bool Covering => Phase == IntroPhase.Waiting || Phase == IntroPhase.Showing;

        public bool Play()
        {
            if (Phase != IntroPhase.Waiting) return false;
            Phase = IntroPhase.Showing;
            return true;
        }

        // While the logo covers the screen it takes every input, so the press that skips it does nothing else.
        public bool Take(InputKind kind, out bool leave)
        {
            leave = false;
            if (!Covering) return false;
            if (kind == InputKind.Press) leave = Leave();
            return true;
        }

        public bool Leave()
        {
            if (!Covering) return false;
            Phase = IntroPhase.Leaving;
            return true;
        }

        public void Done() => Phase = IntroPhase.Off;
    }

    public sealed class StartupIntro
    {
        public const string HostName = "ArtemisIntro";
        public const string LockupName = "ArtemisIntroLockup";
        private const string WordmarkName = "ArtemisIntroWordmark";

        // From the start of the fade in to the start of the fade out, in step with the 10.5 s start-up sound: it swells
        // while the moon, the arrow and the name come in, and its tail carries the fade away.
        public static readonly TimeSpan Hold = TimeSpan.FromSeconds(7.8);
        private static readonly TimeSpan SlowFade = TimeSpan.FromSeconds(1.2);
        private const string MoonName = "ArtemisIntroMoon";
        private const string ArrowName = "ArtemisIntroArrow";
        private const double StartScale = 0.92;
        private const double ArrowRise = 110;

        private readonly LiveState live;
        private readonly MotionPublisher motion;
        private readonly IntroSteps steps;
        private readonly DispatcherTimer hold;
        private FrameworkElement host;
        private IDisposable listening;
        private InputRouter router;

        // A button cut the logo short, so whatever plays along with it stops too.
        public event Action Skipped;

        public StartupIntro(LiveState live, MotionPublisher motion, bool wanted)
        {
            this.live = live;
            this.motion = motion;
            steps = new IntroSteps(wanted);
            live.IntroVisibility = wanted ? Visibility.Visible : Visibility.Collapsed;
            hold = new DispatcherTimer { Interval = Hold };
            hold.Tick += (s, e) =>
            {
                hold.Stop();
                if (steps.Leave()) FadeAway("held", SlowFade);
            };
        }

        // Listening again when it plays keeps the logo ahead of the screens that start listening as Playnite starts.
        public void Listen(InputRouter input)
        {
            router = input;
            listening?.Dispose();
            listening = steps.Covering ? input.Listen(Handle) : null;
        }

        public void Play(Window window)
        {
            if (steps.Phase == IntroPhase.Off) return;
            if (router != null) Listen(router);
            host = VisualTree.Named<FrameworkElement>(window, HostName);
            if (host == null)
            {
                ArtemisLog.Info($"Start-up logo: the theme has no {HostName}");
                Finish();
                return;
            }

            if (steps.Phase == IntroPhase.Leaving)
            {
                FadeAway("skipped while loading");
                return;
            }

            if (!steps.Play()) return;
            ShowLockup();
            hold.Start();
            ArtemisLog.Info("Start-up logo: shown");
        }

        private bool Handle(ArtemisInput input)
        {
            if (!steps.Take(input.Kind, out var leave)) return false;
            if (leave)
            {
                Skipped?.Invoke();
                if (host != null) FadeAway("skipped by " + input.Button);
            }
            return true;
        }

        private void ShowLockup()
        {
            if (!(VisualTree.Named<FrameworkElement>(host, LockupName) is FrameworkElement lockup)) return;
            var slide = motion.Profile.Slide;
            lockup.Opacity = 1;

            if (VisualTree.Named<FrameworkElement>(lockup, MoonName) is FrameworkElement moon)
            {
                Appear(moon, 0.2, 2.2);
                if (slide)
                {
                    var scale = new ScaleTransform(StartScale, StartScale);
                    moon.RenderTransformOrigin = new Point(0.5, 0.5);
                    moon.RenderTransform = scale;
                    var grow = Timed(StartScale, 1, 0.2, 3.4);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                }
            }

            if (VisualTree.Named<FrameworkElement>(lockup, ArrowName) is FrameworkElement arrow)
            {
                Appear(arrow, 2.0, 0.6);
                if (slide)
                {
                    var rise = new TranslateTransform(0, ArrowRise);
                    arrow.RenderTransform = rise;
                    rise.BeginAnimation(TranslateTransform.YProperty, Timed(ArrowRise, 0, 2.0, 1.3));
                }
            }

            if (VisualTree.Named<FrameworkElement>(lockup, WordmarkName) is FrameworkElement wordmark)
            {
                if (slide) RevealWordmark(wordmark);
                else Appear(wordmark, 3.2, 1.2);
            }
        }

        private DoubleAnimation Timed(double from, double to, double begin, double seconds) =>
            motion.Paced(new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
            {
                BeginTime = TimeSpan.FromSeconds(begin),
                EasingFunction = motion.MoveEase
            });

        private void Appear(UIElement element, double begin, double seconds) =>
            element.BeginAnimation(UIElement.OpacityProperty, Timed(0, 1, begin, seconds));

        private void RevealWordmark(FrameworkElement wordmark)
        {
            const double edgeWidth = 0.14;
            var sweep = new TranslateTransform(-edgeWidth, 0);
            wordmark.OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, 0)
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(edgeWidth, 0),
                RelativeTransform = sweep
            };
            wordmark.Opacity = 1;
            sweep.BeginAnimation(TranslateTransform.XProperty, Timed(-edgeWidth, 1, 3.2, 1.8));
        }

        private void FadeAway(string why, TimeSpan? length = null)
        {
            hold.Stop();
            listening?.Dispose();
            listening = null;
            ArtemisLog.Info("Start-up logo: " + why);
            var fade = motion.Paced(new DoubleAnimation(1, 0, length ?? motion.Profile.Scene) { EasingFunction = motion.MoveEase });
            fade.Completed += (s, e) => Finish();
            host.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void Finish()
        {
            hold.Stop();
            listening?.Dispose();
            listening = null;
            steps.Done();
            live.IntroVisibility = Visibility.Collapsed;
        }
    }
}
