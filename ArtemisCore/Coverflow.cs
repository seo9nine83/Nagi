using System;

namespace Artemis.Core
{
    // Home's flat row of 2:3 covers: which one starts the nine in view.
    public static class ShelfWindow
    {
        public const int Across = 9;
        public const double Stride = 202.25;

        public static int First(int first, int selected, int count)
        {
            if (selected < first) first = selected;
            else if (selected > first + Across - 1) first = selected - Across + 1;
            return Math.Max(0, Math.Min(first, count - Across));
        }
    }
}
