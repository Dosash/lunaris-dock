using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Lunaris;

internal static class LaunchSearchTests
{
    private static readonly MethodInfo Find = typeof(LaunchLibrary).Assembly
        .GetType("Lunaris.LaunchSearch", true).GetMethod("Find", BindingFlags.Static | BindingFlags.NonPublic);

    private static void Expect(IEnumerable<LibraryItem> source, string query, string correction, params string[] expected)
    {
        var args = new object[] { source, query, null };
        var matches = (IEnumerable<LibraryItem>)Find.Invoke(null, args);
        string[] names = matches.Select(item => item.Name).ToArray();
        if ((string)args[2] != correction || !names.SequenceEqual(expected))
            throw new Exception("Unexpected search results for '" + query + "': " + String.Join(", ", names)
                + " (layout correction '" + args[2] + "')");
    }

    private static List<LibraryItem> Catalog(params string[] names)
    {
        var apps = names.Select((name, i) => new AppEntry { Id = "demo" + i, Name = name });
        var library = new LaunchLibrary(new UserSettings(), apps);
        return library.Children(LaunchLibrary.Root);
    }

    private static void CheckInitialPins()
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var settings = new UserSettings();
        int saves = 0;
        using (var platform = new PlatformServices(true))
        using (var ui = new DesktopUi(platform, settings, delegate { ++saves; }, delegate { }))
        {
            var catalog = (List<AppEntry>)typeof(DesktopUi).GetField("Catalog", members).GetValue(ui);
            var byId = (Dictionary<string,AppEntry>)typeof(DesktopUi).GetField("byId", members).GetValue(ui);
            var choose = typeof(DesktopUi).GetMethod("ChooseInitialPins", members);
            choose.Invoke(ui, null);
            if (!settings.InitializePins || saves != 0) throw new Exception("Empty catalog ended initialization.");

            const string explorer = "microsoft.windows.explorer";
            const string calculator = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
            const string clock = "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App";
            catalog.AddRange(new[] {
                new AppEntry { Id = "shortcut", Name = "Calculator" },
                new AppEntry { Id = "MSEdge.Other", Name = "Other" },
                new AppEntry { Id = clock, Name = "Reloj" },
                new AppEntry { Id = calculator, Name = "Rechner" },
                new AppEntry { Id = explorer, Name = "文件资源管理器" },
                new AppEntry { Id = "browser", Name = "Firefox" }
            });
            foreach (var app in catalog) byId.Add(app.Id, app);
            choose.Invoke(ui, null);
            if (settings.InitializePins || saves != 1 ||
                !settings.Pins.SequenceEqual(new[] { explorer, "browser", calculator, clock }))
                throw new Exception("Localized initial pins lost ID priority, name fallback or group order.");
            settings.Pins.Clear();
            choose.Invoke(ui, null);
            if (settings.Pins.Count != 0 || saves != 1) throw new Exception("Unpinned items returned.");
        }
    }

    private static void CheckCategories()
    {
        const BindingFlags members = BindingFlags.Static | BindingFlags.NonPublic;
        var surface = typeof(DesktopUi).Assembly.GetType("Lunaris.LaunchSurface", true);
        var matches = surface.GetMethod("Matches", members);
        Func<string, string, string, bool> inCategory = (category, id, name) =>
            (bool)matches.Invoke(null, new object[] { new AppEntry { Id = id, Name = name },
                surface.GetField(category, members).GetValue(null) });
        if (!inCategory("Utilities", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App", "截图工具") ||
            !inCategory("Utilities", "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App", "Reloj") ||
            !inCategory("Media", "startlink:demo", "Musik") || !inCategory("Media", "demo", "相机"))
            throw new Exception("Localized entries missing from launcher categories.");
    }

    [STAThread]
    private static void Main()
    {
        CheckInitialPins();
        CheckCategories();
        var programs = Catalog("A Notepad", "Pad Pro", "Notepad Pad", "PAD", "Personal App Directory");
        Expect(programs, " pad ", null, "PAD", "Pad Pro", "Notepad Pad", "A Notepad", "Personal App Directory");
        Expect(programs, "pad  not", null, "Notepad Pad", "A Notepad");
        Expect(programs, "pad\tpro", null, "Pad Pro");
        Expect(programs, "pad unknown", null);
        Expect(programs, "  ", null);

        var localized = Catalog("Calculadora", "Café", "Cafe", "Mu\u0308nchen", "Ёлка", "Калькулятор", "计算器", "C++");
        Expect(localized, "cafe", null, "Cafe", "Café");
        Expect(localized, "café", null, "Café", "Cafe");
        Expect(localized, "munchen", null, "Mu\u0308nchen");
        Expect(localized, "елка", null, "Ёлка");
        Expect(localized, "кальк", null, "Калькулятор");
        Expect(localized, "算器", null, "计算器");
        Expect(localized, "c++", null, "C++");

        var apps = Catalog("Google Chrome", "Блокнот", "Microsoft Visual Studio Code", "VSCode");
        Expect(apps, "vsc", null, "VSCode", "Microsoft Visual Studio Code");
        Expect(apps, "СрКЩЬУ", "chrome", "Google Chrome");
        Expect(apps, ",kjryjn", "блокнот", "Блокнот");
        Expect(apps, "с", null);
        Expect(apps, "сркщьe", null);
        Expect(apps, "lunaris-no-match-97531", null);
        Expect(Catalog("Chrome", "Сркщьу!"), "сркщьу", null, "Сркщьу!");

        var library = new LaunchLibrary(new UserSettings(), new AppEntry[0]);
        library.CreateFolder("Мои инструменты", LaunchLibrary.Root);
        Expect(library.Folders(), "ми", null, "Мои инструменты");
        Console.WriteLine("Launchpad search ranking, layout fallback, localized initial pins and categories passed.");
    }
}
