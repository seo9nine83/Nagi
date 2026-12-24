namespace Nagi.Core
{
    // Where each 2:3 cover of Home's coverflow sits: the selected one in front, two smaller ones peeking out to its left.
    public struct CoverSlot
    {
        public double X, Y, Scale, Opacity, Dim;
        public int Order;
    }

    public static class Coverflow
    {
        public const double Width = 226;
        public const double Height = 339;

        public static int Depth(int index, int selected, int count) => count <= 0 ? 0 : ((index - selected) % count + count) % count;

        public static CoverSlot Slot(int depth, int count)
        {
            if (depth == 0) return new CoverSlot { X = 0, Y = 0, Scale = 1, Opacity = 1, Dim = 0, Order = 10 };
            if (depth == 1) return new CoverSlot { X = -74, Y = -9, Scale = 0.84, Opacity = 1, Dim = 0.42, Order = 9 };
            if (depth == 2) return new CoverSlot { X = -123, Y = -18, Scale = 0.69, Opacity = 1, Dim = 0.64, Order = 8 };
            // The cover just left behind slides off to the right.
            if (depth == count - 1) return new CoverSlot { X = 64, Y = 0, Scale = 0.96, Opacity = 0, Dim = 0, Order = 11 };
            return new CoverSlot { X = -160, Y = -27, Scale = 0.58, Opacity = 0, Dim = 0.64, Order = 1 };
        }
    }
}
