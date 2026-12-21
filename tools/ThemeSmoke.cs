// Loads a fullscreen theme the way Playnite does. It is built into Playnite's own folder so Playnite's types resolve.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Xml;

public static class ThemeSmoke
{
    private static int failed, warned;

    private static string Why(Exception e)
    {
        var parts = new List<string>();
        for (; e != null; e = e.InnerException) parts.Add(e.Message);
        return string.Join(" <- ", parts.Distinct());
    }

    // Both need a running Playnite (the current theme's folder, Playnite's own settings), and Playnite loads them fine.
    private static bool NeedsPlaynite(string source, Exception e)
    {
        return source == "Media.xaml" && Why(e).Contains("UriSource") || source == "Views\\FiltersView.xaml" && Why(e).Contains("'True'");
    }

    private static object Read(string path)
    {
        var context = new ParserContext { BaseUri = new Uri(path) };
        using (var stream = File.OpenRead(path)) return XamlReader.Load(stream, context);
    }

    private static void Template(FrameworkTemplate template, string where)
    {
        try { template.Seal(); template.LoadContent(); }
        catch (Exception e) { warned++; Console.WriteLine("TEMPLATE " + where + " : " + Why(e)); }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        var theme = Path.GetFullPath(args[0]);
        var home = AppDomain.CurrentDomain.BaseDirectory;
        foreach (var file in Directory.GetFiles(home).Where(f => f.EndsWith(".dll") || f.EndsWith("FullscreenApp.exe")))
        {
            try { Assembly.Load(AssemblyName.GetAssemblyName(file)); }
            catch (Exception e) { if (Path.GetFileName(file).StartsWith("Playnite")) Console.WriteLine("assembly " + Path.GetFileName(file) + " : " + Why(e)); }
        }

        var app = new Application();
        var list = new XmlDocument();
        list.Load(Path.Combine(theme, "App.xaml"));
        var sources = list.GetElementsByTagName("ResourceDictionary").Cast<XmlElement>()
            .Select(e => e.GetAttribute("Source").Replace('/', '\\')).Where(s => s.Length > 0).ToList();

        foreach (var s in sources)
        {
            var path = Path.Combine(home, "Themes\\Fullscreen\\Default", s);
            if (!File.Exists(path)) continue;
            try { app.Resources.MergedDictionaries.Add((ResourceDictionary)Read(path)); }
            catch (Exception e) { Console.WriteLine("note: default " + s + " : " + Why(e)); }
        }

        var mine = sources.Where(s => File.Exists(Path.Combine(theme, s))).ToList();
        foreach (var s in mine)
        {
            try { Read(Path.Combine(theme, s)); }
            catch (Exception e)
            {
                if (NeedsPlaynite(s, e)) continue;
                failed++;
                Console.WriteLine("FAIL load alone " + s + " : " + Why(e));
            }
        }

        var loaded = new Dictionary<string, ResourceDictionary>();
        foreach (var s in mine)
        {
            try
            {
                var d = (ResourceDictionary)Read(Path.Combine(theme, s));
                app.Resources.MergedDictionaries.Add(d);
                loaded[s] = d;
            }
            catch (Exception e)
            {
                if (NeedsPlaynite(s, e)) continue;
                failed++;
                Console.WriteLine("FAIL apply " + s + " : " + Why(e));
            }
        }

        foreach (var pair in loaded)
        {
            foreach (var key in pair.Value.Keys.Cast<object>().ToList())
            {
                var where = pair.Key + " [" + key + "]";
                object value;
                try { value = pair.Value[key]; }
                catch (Exception e) { warned++; Console.WriteLine("RESOURCE " + where + " : " + Why(e)); continue; }
                var template = value as FrameworkTemplate;
                var style = value as Style;
                if (template != null) Template(template, where);
                else if (style != null)
                {
                    try { style.Seal(); }
                    catch (Exception e) { warned++; Console.WriteLine("STYLE " + where + " : " + Why(e)); }
                    foreach (var setter in style.Setters.OfType<Setter>())
                    {
                        var inner = setter.Value as FrameworkTemplate;
                        if (inner != null) Template(inner, where + " template");
                    }
                }
            }
        }

        Console.WriteLine("load failures: " + failed + ", template problems: " + warned);
        return failed + warned > 0 ? 1 : 0;
    }
}
