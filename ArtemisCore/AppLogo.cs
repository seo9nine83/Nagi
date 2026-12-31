using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Artemis.Core
{
    // The icon of the running Playnite, read from its own program file at a size that stays sharp.
    internal static class AppLogo
    {
        private const int Size = 128;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, uint[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        public static ImageSource Load()
        {
            try
            {
                var icons = new IntPtr[1];
                var ids = new uint[1];
                PrivateExtractIcons(Process.GetCurrentProcess().MainModule.FileName, 0, Size, Size, icons, ids, 1, 0);
                if (icons[0] == IntPtr.Zero) return null;
                try
                {
                    var picture = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    picture.Freeze();
                    return picture;
                }
                finally
                {
                    DestroyIcon(icons[0]);
                }
            }
            catch (Exception e)
            {
                ArtemisLog.Info("Top bar: Playnite's icon could not be read: " + e.Message);
                return null;
            }
        }
    }
}
