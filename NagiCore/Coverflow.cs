namespace Nagi.Core
{
    // Where each 2:3 cover of Home's coverflow sits: the selected one in front, two slightly smaller ones mostly hidden behind it, each showing a strip on its left.
    public struct CoverSlot
    {
        public double X, Y, Scale, Opacity, Dim;
        public int Order;
    }

    public static class Coverflow
    {
        public const double Width = 190;
        public const double Height = 285;

        public static int Depth(int index, int selected, int count) => count <= 0 ? 0 : ((index - selected) % count + count) % count;

        public static CoverSlot Slot(int depth, int count)
        {
            if (depth == 0) return new CoverSlot { X = 0, Y = 0, Scale = 1, Opacity = 1, Dim = 0, Order = 10 };
            if (depth == 1) return new CoverSlot { X = -30, Y = 0, Scale = 0.915, Opacity = 1, Dim = 0.4, Order = 9 };
            if (depth == 2) return new CoverSlot { X = -60, Y = 0, Scale = 0.83, Opacity = 1, Dim = 0.64, Order = 8 };
            // The cover just left behind slides off to the right.
            if (depth == count - 1) return new CoverSlot { X = 48, Y = 0, Scale = 0.96, Opacity = 0, Dim = 0, Order = 11 };
            return new CoverSlot { X = -86, Y = 0, Scale = 0.75, Opacity = 0, Dim = 0.64, Order = 1 };
        }
    }
}
