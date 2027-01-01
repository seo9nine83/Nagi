using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Artemis.Core
{
    public sealed class CollectionIcon
    {
        public string Key { get; internal set; }
        public ImageSource Image { get; internal set; }
        public Brush Fill { get; internal set; }
        public Brush Edge { get; internal set; }
        // A picture brings its own frame and background.
        public bool IsArt { get; internal set; }
    }

    // The theme's Images/CollectionIcons folder: .svg and .png icons, and icons.txt with their colour and other names.
    // A .png replaces an icon. One in the theme's MyIcons folder (the user's own) wins and may be named after any
    // platform, source, series or category.
    public sealed class CollectionIcons
    {
        private const string Fallback = "collections";
        private static readonly Color Plain = Color.FromRgb(0xE2, 0xE8, 0xF0);

        private static readonly HashSet<string> Generic = new HashSet<string>
        {
            "saga", "sagas", "collection", "collections", "coleccion", "colecciones", "franchise", "franquicia",
            "games", "juegos"
        };

        private readonly string folder;
        private readonly string own;
        private readonly Dictionary<string, string> ownByName = new Dictionary<string, string>();
        private readonly Dictionary<string, string> ownByKey = new Dictionary<string, string>();
        private readonly Dictionary<string, string> names = new Dictionary<string, string>();
        private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        private readonly Dictionary<string, Brush> boxes = new Dictionary<string, Brush>();
        private readonly Dictionary<string, CollectionIcon> loaded = new Dictionary<string, CollectionIcon>();

        public CollectionIcons(string folder, string own = null)
        {
            this.folder = folder;
            this.own = own;
            try
            {
                if (own != null)
                {
                    Directory.CreateDirectory(own);
                    foreach (var file in Directory.GetFiles(own, "*.png"))
                    {
                        var name = Normalize(Path.GetFileNameWithoutExtension(file));
                        if (name.Length > 0) ownByName[name] = file;
                    }
                }

                if (!Directory.Exists(folder)) return;
                var index = Path.Combine(folder, "icons.txt");
                if (File.Exists(index))
                    foreach (var line in File.ReadAllLines(index)) Read(line);
                // A file's own name always counts, over another icon's line.
                Register(folder, "*.svg");
                Register(folder, "*.png");
                // "ps2.png" also serves "Sony PlayStation 2", as the icon it replaces does.
                foreach (var pair in ownByName)
                    if (names.TryGetValue(pair.Key, out var key)) ownByKey[key] = pair.Value;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ArtemisLog.Error("Home: the collection icons could not be read", e);
            }
        }

        // An update replaces the whole theme folder, so the user's pictures are also kept with Artemis's data. A folder
        // without the marker is a fresh install and gets them back; after that the copy follows what is in the folder.
        internal static void Keep(string mine, string copy)
        {
            try
            {
                Directory.CreateDirectory(mine);
                Directory.CreateDirectory(copy);
                var marker = Path.Combine(mine, ".kept");
                if (!File.Exists(marker))
                {
                    foreach (var file in Directory.GetFiles(copy, "*.png"))
                    {
                        var back = Path.Combine(mine, Path.GetFileName(file));
                        if (!File.Exists(back)) File.Copy(file, back);
                    }

                    File.WriteAllText(marker, "");
                    File.SetAttributes(marker, FileAttributes.Hidden);
                }

                var names = new HashSet<string>(Directory.GetFiles(mine, "*.png").Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
                foreach (var name in names) File.Copy(Path.Combine(mine, name), Path.Combine(copy, name), true);
                foreach (var file in Directory.GetFiles(copy, "*.png"))
                    if (!names.Contains(Path.GetFileName(file))) File.Delete(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ArtemisLog.Error("Home: your own collection icons could not be kept", e);
            }
        }

        private void Register(string from, string pattern)
        {
            foreach (var file in Directory.GetFiles(from, pattern))
            {
                var key = Path.GetFileNameWithoutExtension(file);
                var name = Normalize(key);
                if (name.Length > 0) names[name] = key;
            }
        }

        private string Picture(string key) => new[] { own, folder }.Where(f => f != null)
            .Select(f => Path.Combine(f, key + ".png")).FirstOrDefault(File.Exists);

        // Decoded small and at once, so the file is not held open.
        private static ImageSource LoadPicture(string file)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = 256;
            image.UriSource = new Uri(Path.GetFullPath(file));
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void Read(string line)
        {
            var parts = line.Split('|');
            if (line.TrimStart().StartsWith("#") || parts.Length < 2) return;
            var key = parts[0].Trim();
            var color = parts[1].Trim();
            if (Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$")) colors[key] = (Color)ColorConverter.ConvertFromString(color);
            if (parts.Length > 3) ReadBox(key, parts[3]);
            if (parts.Length < 3) return;
            foreach (var alias in parts[2].Split(','))
            {
                var name = Normalize(alias);
                if (name.Length > 0) names[name] = key;
            }
        }

        private void ReadBox(string key, string value)
        {
            var found = Regex.Matches(value, "#[0-9A-Fa-f]{6}");
            if (found.Count != 2) return;
            var box = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(found[0].Value),
                (Color)ColorConverter.ConvertFromString(found[1].Value), new Point(0, 0), new Point(1, 1));
            box.Freeze();
            boxes[key] = box;
        }

        // Lower case, no accents or punctuation, and no "saga" or "collection".
        internal static string Normalize(string name)
        {
            var text = new StringBuilder();
            foreach (var c in (name ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\'' || c == '\u2019') continue;
                text.Append(char.IsLetterOrDigit(c) ? c : ' ');
            }

            return string.Join(" ", text.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => !Generic.Contains(w)));
        }

        private static readonly HashSet<string> Makers = new HashSet<string>
        {
            "sony", "nintendo", "sega", "microsoft", "snk", "nec", "commodore", "bandai", "coleco", "philips", "sinclair"
        };

        internal string Match(string category)
        {
            var name = Normalize(category);
            // "Colecciones" is made of a generic word alone.
            if (name.Length == 0) return Fallback;
            if (names.TryGetValue(name, out var exact)) return exact;
            // "Sony PlayStation 2" is also "PlayStation 2". Nothing else partial counts: each series keeps its own icon.
            var space = name.IndexOf(' ');
            return space > 0 && Makers.Contains(name.Substring(0, space)) && names.TryGetValue(name.Substring(space + 1), out var platform)
                ? platform : Fallback;
        }

        public CollectionIcon Find(string category)
        {
            var key = Match(category);
            // The user's picture: the one with this very name, else the one for the icon it would get.
            if (ownByName.TryGetValue(Normalize(category), out var mine) || key != Fallback && ownByKey.TryGetValue(key, out mine))
                return Art(mine, key);
            if (loaded.TryGetValue(key, out var known)) return known;
            CollectionIcon icon = null;
            var file = Path.Combine(folder, key + ".svg");
            try
            {
                var picture = Picture(key);
                if (picture != null) return Art(picture, key);
                if (File.Exists(file))
                {
                    var color = colors.TryGetValue(key, out var own) ? own : Plain;
                    icon = new CollectionIcon
                    {
                        Key = key,
                        Image = SvgIcon.Load(File.ReadAllText(file), color),
                        Fill = boxes.TryGetValue(key, out var box) ? box : Tint(color, 0x26),
                        Edge = Tint(color, 0x4D)
                    };
                }
            }
            catch (Exception e)
            {
                // A hand-added file that isn't a plain icon leaves its card without one.
                ArtemisLog.Error("Home: collection icon " + key + " could not be drawn", e);
            }

            loaded[key] = icon;
            return icon;
        }

        // Null when the file cannot be read as a picture.
        private CollectionIcon Art(string file, string key)
        {
            if (loaded.TryGetValue(file, out var known)) return known;
            CollectionIcon icon = null;
            try
            {
                icon = new CollectionIcon
                {
                    Key = key,
                    IsArt = true,
                    Image = LoadPicture(file),
                    Fill = Brushes.Transparent,
                    Edge = Brushes.Transparent
                };
            }
            catch (Exception e)
            {
                ArtemisLog.Error("Home: collection picture " + Path.GetFileName(file) + " could not be read", e);
            }

            loaded[file] = icon;
            return icon;
        }

        private static Brush Tint(Color color, byte alpha)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            brush.Freeze();
            return brush;
        }
    }

    // As much of SVG as line icons use: path, rect, circle, ellipse, line, polyline, polygon and groups of them.
    internal static class SvgIcon
    {
        private static readonly Regex Number = new Regex(@"\G[+-]?(\d*\.\d+|\d+\.?)([eE][+-]?\d+)?");

        internal static DrawingImage Load(string svg, Color color)
        {
            var root = XDocument.Parse(svg).Root;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var drawing = new DrawingGroup();
            // The view box sizes the picture, so every icon draws at the same scale.
            var box = Numbers((string)root.Attribute("viewBox") ?? "0 0 32 32");
            drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(box[0], box[1], box[2], box[3]))));
            Add(drawing, root, new Dictionary<string, string>(), brush);
            var image = new DrawingImage(drawing);
            image.Freeze();
            return image;
        }

        private static void Add(DrawingGroup drawing, XElement element, Dictionary<string, string> inherited, Brush color)
        {
            var style = new Dictionary<string, string>(inherited);
            foreach (var attribute in element.Attributes()) style[attribute.Name.LocalName] = attribute.Value;
            var shape = Shape(element);
            if (shape != null)
            {
                var fill = Paint(style, "fill", "currentColor", color);
                Pen pen = null;
                var stroke = Paint(style, "stroke", "none", color);
                if (stroke != null)
                {
                    var width = Value(style, "stroke-width", 1);
                    var round = style.TryGetValue("stroke-linecap", out var cap) && cap == "round";
                    pen = new Pen(stroke, width)
                    {
                        StartLineCap = round ? PenLineCap.Round : PenLineCap.Flat,
                        EndLineCap = round ? PenLineCap.Round : PenLineCap.Flat,
                        LineJoin = style.TryGetValue("stroke-linejoin", out var join) && join == "round" ? PenLineJoin.Round : PenLineJoin.Miter
                    };
                    if (style.TryGetValue("stroke-dasharray", out var dashes) && dashes != "none" && width > 0)
                    {
                        // WPF counts dashes in stroke widths, and a round cap lengthens each one.
                        pen.DashStyle = new DashStyle(Numbers(dashes).Select(d => d / width), 0);
                        pen.DashCap = round ? PenLineCap.Round : PenLineCap.Flat;
                    }
                }

                drawing.Children.Add(new GeometryDrawing(fill, pen, shape));
            }

            foreach (var child in element.Elements()) Add(drawing, child, style, color);
        }

        private static Brush Paint(Dictionary<string, string> style, string name, string byDefault, Brush color)
        {
            var value = style.TryGetValue(name, out var set) ? set : byDefault;
            return value == "none" ? null : color;
        }

        private static double Value(IDictionary<string, string> values, string name, double byDefault) =>
            values.TryGetValue(name, out var text) ? double.Parse(text, CultureInfo.InvariantCulture) : byDefault;

        private static double[] Numbers(string text) =>
            text.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray();

        private static Geometry Shape(XElement element)
        {
            var own = element.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value);
            double N(string name) => Value(own, name, 0);
            switch (element.Name.LocalName)
            {
                case "path":
                    return Geometry.Parse("F1 " + PathData(own["d"]));
                case "rect":
                    var rx = own.ContainsKey("rx") ? N("rx") : N("ry");
                    var ry = own.ContainsKey("ry") ? N("ry") : rx;
                    return new RectangleGeometry(new Rect(N("x"), N("y"), N("width"), N("height")), rx, ry);
                case "circle":
                    return new EllipseGeometry(new Point(N("cx"), N("cy")), N("r"), N("r"));
                case "ellipse":
                    return new EllipseGeometry(new Point(N("cx"), N("cy")), N("rx"), N("ry"));
                case "line":
                    return new LineGeometry(new Point(N("x1"), N("y1")), new Point(N("x2"), N("y2")));
                case "polyline":
                case "polygon":
                    var at = Numbers(own["points"]);
                    var data = new StringBuilder("F1 M");
                    for (var i = 0; i + 1 < at.Length; i += 2)
                        data.Append(' ').Append(at[i].ToString(CultureInfo.InvariantCulture)).Append(',').Append(at[i + 1].ToString(CultureInfo.InvariantCulture));
                    if (element.Name.LocalName == "polygon") data.Append(" Z");
                    return Geometry.Parse(data.ToString());
                default:
                    return null;
            }
        }

        // SVG lets numbers run together ("0 010 14", ".5.5"); WPF's reader needs each one apart.
        internal static string PathData(string data)
        {
            var result = new StringBuilder();
            var command = ' ';
            var parameter = 0;
            for (var i = 0; i < data.Length;)
            {
                var c = data[i];
                if (char.IsWhiteSpace(c) || c == ',')
                {
                    i++;
                }
                else if ("MmLlHhVvCcSsQqTtAaZz".IndexOf(c) >= 0)
                {
                    command = c;
                    parameter = 0;
                    result.Append(c).Append(' ');
                    i++;
                }
                else if ((command == 'a' || command == 'A') && (parameter % 7 == 3 || parameter % 7 == 4))
                {
                    // An arc's two flags are one digit each.
                    result.Append(c).Append(' ');
                    parameter++;
                    i++;
                }
                else
                {
                    var number = Number.Match(data, i);
                    if (!number.Success) throw new FormatException("Path data: " + data);
                    result.Append(number.Value).Append(' ');
                    parameter++;
                    i += number.Length;
                }
            }

            return result.ToString().TrimEnd();
        }
    }
}
