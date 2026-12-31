using System;
using Playnite.SDK;

namespace Artemis.Core
{
    public static class ArtemisActivation
    {
        public const string ThemeId = "Artemis_1a652947-0ebe-4c0d-b161-cded20bbdee6";

        public static bool IsActive(ApplicationMode mode, string fullscreenTheme)
        {
            return mode == ApplicationMode.Fullscreen
                && string.Equals(fullscreenTheme, ThemeId, StringComparison.OrdinalIgnoreCase);
        }
    }
}
