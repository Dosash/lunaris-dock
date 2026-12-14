using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Navigation;
using System.Windows.Threading;
using Lunaris;

internal static class ReleaseUpdateTests
{
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    static readonly Assembly Product = typeof(UserSettings).Assembly;
    static readonly Type Updates = Product.GetType("Lunaris.ReleaseUpdates", true);
    const string Project = "https://github.com/Dosash/lunaris-dock";

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    static string Body(string tag, bool draft, bool prerelease)
    {
        return "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") +
            ",\"prerelease\":" + (prerelease ? "true" : "false") + ",\"html_url\":\"https://invalid.example\"}";
    }

    static object Read(string tag, bool draft = false, bool prerelease = false)
    {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(Body(tag, draft, prerelease))))
            return Updates.GetMethod("ReadRelease", Static).Invoke(null, new object[] { stream, new Version(1,9,0) });
    }

    sealed class Reply : HttpMessageHandler
    {
        internal HttpStatusCode Status;
        internal string Content;
        internal int Requests;
        internal TaskCompletionSource<HttpResponseMessage> Pending;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.AbsoluteUri != "https://api.github.com/repos/Dosash/lunaris-dock/releases/latest" ||
                request.Headers.UserAgent.Count == 0 || request.Headers.Authorization != null)
                throw new Exception("Unexpected release request.");
            var pending = Pending;
            Interlocked.Increment(ref Requests);
            if (pending != null)
            {
                token.Register(() => pending.TrySetCanceled());
                return pending.Task;
            }
            return Task.FromResult(new HttpResponseMessage(Status) {Content = new StringContent(Content)});
        }
    }

    static object Fetch(HttpStatusCode status, string json)
    {
        using (var service = (IDisposable)Activator.CreateInstance(Updates, Instance, null,
            new object[] {new Reply {Status = status, Content = json}}, null))
        {
            var task = (Task)Updates.GetMethod("LatestAsync", Instance).Invoke(service, new object[]{CancellationToken.None});
            task.GetAwaiter().GetResult();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }
    }

    static void Responses()
    {
        var version = Product.GetName().Version;
        string displayed = version.ToString(version.Revision > 0 ? 4 : 3);
        Require((string)Updates.GetField("CurrentVersion", Static).GetValue(null) == displayed, "current version comes from the executable");
        var result = Read("v1.10.0");
        Require((string)result.GetType().GetField("Version", Instance).GetValue(result) == "1.10.0" &&
            (string)result.GetType().GetField("Url", Instance).GetValue(result) == Project + "/releases/tag/v1.10.0",
            "numeric ordering and canonical project link ignore the API's external URL");
        var revision = Read("1.9.0.1");
        Require(revision != null && (string)revision.GetType().GetField("Version", Instance).GetValue(revision) == "1.9.0.1",
            "nonzero fourth version component is compared and displayed");
        Require(Read("v1.9.0") == null && Read("1.9.0.0") == null && Read("v1.8.9") == null &&
            Read("v2.0.0", true) == null && Read("v2.0.0", false, true) == null, "equal, older, draft and prerelease responses are skipped");
        Require(new[]{"", "v2", "v2.0.0-beta", "../v2.0.0", "v2.0.0/elsewhere", "v999999999999.0.0"}.All(tag => Read(tag) == null),
            "invalid release tags cannot become links");
        Require(Fetch(HttpStatusCode.OK, Body("v999.0.0", false, false)) != null &&
            Fetch(HttpStatusCode.NotFound, "{}") == null, "anonymous latest-release request and repository without published releases");
        try { Fetch(HttpStatusCode.Forbidden, "rate limited"); throw new Exception("Rate limit treated as a successful response."); }
        catch (HttpRequestException) { Console.WriteLine("PASS rate limit reported as an unsuccessful check"); }
        try { Fetch(HttpStatusCode.OK, "{}"); throw new Exception("Incomplete JSON accepted as a release."); }
        catch (SerializationException) { Console.WriteLine("PASS incomplete release metadata rejected"); }
    }

    const string Setup = "LunarisDock-2.0.0-x64-Setup.exe";
    const string Portable = "LunarisDock-2.0.0-x64-Portable.zip";
    static readonly byte[] Payload = Encoding.ASCII.GetBytes("test package");

    static string Digest()
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Payload)).Replace("-", "").ToLowerInvariant();
    }

    static string Assets(string name)
    {
        return "{\"name\":\"" + name + "\",\"size\":" + Payload.Length + ",\"state\":\"uploaded\"," +
            "\"digest\":\"sha256:" + Digest() + "\",\"browser_download_url\":\"https://invalid.example\"}," +
            "{\"name\":\"" + name + ".sha256\",\"size\":99,\"state\":\"uploaded\"}";
    }

    static object WithAssets(bool portable, string assets)
    {
        var json = Body("v2.0.0",false,false).TrimEnd('}') + ",\"assets\":[" + assets + "]}";
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            return Updates.GetMethod("ParseRelease", Static).Invoke(null, new object[]{stream, new Version(1,9,0), portable});
    }

    static object Package(object release)
    {
        return release.GetType().GetField("Package", Instance).GetValue(release);
    }

    sealed class AssetsReply : HttpMessageHandler
    {
        internal string Name, Redirect = "https://release-assets.githubusercontent.com/download";
        internal byte[] Bytes = Payload;
        internal string Record;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string url = request.RequestUri.AbsoluteUri;
            string expected = Project + "/releases/download/v2.0.0/" + Name;
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            if (url == expected + ".sha256")
                response.Content = new StringContent(Record ?? Digest() + "  " + Name + "\r\n");
            else if (url == expected)
            {
                response.StatusCode = HttpStatusCode.Found;
                response.Headers.Location = new Uri(Redirect);
            }
            else if (url == "https://release-assets.githubusercontent.com/download")
                response.Content = new ByteArrayContent(Bytes);
            else throw new Exception("Unexpected asset request: " + url);
            return Task.FromResult(response);
        }
    }

    static byte[] Download(object package, AssetsReply handler)
    {
        using (var service = (IDisposable)Activator.CreateInstance(Updates,Instance,null,new object[]{handler},null))
        {
            var task = (Task<byte[]>)Updates.GetMethod("DownloadAsync",Instance).Invoke(service,
                new object[]{package, null, CancellationToken.None});
            return task.GetAwaiter().GetResult();
        }
    }

    static void Downloads()
    {
        string both = Assets(Setup) + "," + Assets(Portable);
        var setup = Package(WithAssets(false,both));
        var zip = Package(WithAssets(true,both));
        Require(Download(setup,new AssetsReply { Name = Setup }).SequenceEqual(Payload) &&
                Download(zip,new AssetsReply { Name = Portable }).SequenceEqual(Payload),
            "canonical versioned Setup and portable downloads follow the GitHub CDN and verify both hashes");
        Require(Package(WithAssets(true,Assets(Setup))) == null &&
                Package(WithAssets(false,Assets(Setup).Replace(".sha256", ".txt"))) == null &&
                Package(WithAssets(false,Assets(Setup).Replace("uploaded", "starter"))) == null &&
                Package(WithAssets(false,Assets(Setup).Replace("2.0.0","2.1.0"))) == null,
            "incomplete, mismatched and unpublished assets keep the release manual");
        foreach (var bad in new[] {
            new AssetsReply { Record = Digest() + "  " + Portable },
            new AssetsReply { Record = new string('a',64) + "  " + Setup },
            new AssetsReply { Bytes = new byte[Payload.Length] },
            new AssetsReply { Bytes = new byte[Payload.Length+1] },
            new AssetsReply { Redirect = "http://release-assets.githubusercontent.com/download" },
            new AssetsReply { Redirect = "https://release-assets.githubusercontent.com.invalid.example/download" }
        })
        {
            bad.Name = Setup;
            try { Download(setup,bad); throw new Exception("Unsafe download accepted."); }
            catch (InvalidDataException) { }
        }
        var inconsistent = Package(WithAssets(false,Assets(Setup).Replace(Digest(), new string('b',64))));
        try { Download(inconsistent,new AssetsReply {Name=Setup}); throw new Exception("Wrong API digest accepted."); }
        catch (InvalidDataException) { Console.WriteLine("PASS invalid hashes, filenames, oversized downloads and untrusted redirects rejected"); }
    }

    static void Rollback()
    {
        var installer = Product.GetType("Lunaris.UpdateInstaller",true);
        string root = Path.Combine(Path.GetTempPath(), "Lunaris-update-test-" + Guid.NewGuid().ToString("N"));
        string stage = Path.Combine(root,"stage");
        Directory.CreateDirectory(stage);
        Directory.CreateDirectory(Path.Combine(root,"Data"));
        string profile = Path.Combine(root,"Data","settings.json");
        string[] names = (string[])installer.GetField("PortableFiles",Static).GetValue(null);
        var replace = installer.GetMethod("ReplacePortable",Static);
        try
        {
            File.WriteAllText(profile,"private");
            foreach (string name in names) File.WriteAllText(Path.Combine(root,name),"old");
            foreach (bool fail in new[]{true,false})
            {
                foreach (string name in names) File.WriteAllText(Path.Combine(stage,name),"new");
                bool restarted = false;
                Action restart = delegate { if (fail) throw new IOException("fake launch failure"); restarted = true; };
                try { replace.Invoke(null,new object[]{stage,root,restart}); }
                catch (TargetInvocationException ex) { if (!fail || !(ex.InnerException is IOException)) throw; }
                Require(restarted != fail && names.All(n => File.ReadAllText(Path.Combine(root,n)) == (fail ? "old" : "new")) &&
                    File.ReadAllText(profile) == "private" && !Directory.EnumerateFileSystemEntries(stage).Any(),
                    fail ? "portable restart failure rolls back every replaced file" : "portable restart commits only package files and leaves Data intact");
            }
        }
        finally { Directory.Delete(root,true); }
    }

    static DependencyObject WithId(DependencyObject root, string id)
    {
        if (AutomationProperties.GetAutomationId(root) == id) return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            var found = WithId(child, id);
            if (found != null) return found;
        }
        return null;
    }

    static void Support(Window prefs, FrameworkElement view)
    {
        var link = (Hyperlink)view.FindName("SupportLink");
        var caption = link.Inlines.OfType<Run>().Single();
        Require(link.NavigateUri.AbsoluteUri == "https://pay.cloudtips.ru/p/894f4248" && link.Focusable && link.IsEnabled,
            "support link is keyboard accessible and targets the author's CloudTips page");

        var locales = new[] {
            new[]{"en","💖 Support","CloudTips (card)"}, new[]{"ru","💖 Поддержать","CloudTips (карта)"},
            new[]{"de","💖 Unterstützen","CloudTips (Kartenzahlung)"}, new[]{"es","💖 Apoyar el proyecto","CloudTips (tarjeta)"},
            new[]{"zh-CN","💖 支持开发","CloudTips（银行卡）"}
        };
        var loc = Product.GetType("Lunaris.Loc",true);
        string previous = (string)loc.GetProperty("Language",Static).GetValue(null,null);
        Action<string> switchLanguage = code => {
            loc.GetMethod("Use",Static).Invoke(null,new object[]{code});
            prefs.GetType().GetMethod("ApplyLanguage",Instance).Invoke(prefs,null);
        };
        var descriptions = new System.Collections.Generic.HashSet<string>();
        foreach (var locale in locales)
        {
            switchLanguage(locale[0]);
            string help = AutomationProperties.GetHelpText(link);
            Require(caption.Text == locale[1] && AutomationProperties.GetName(link) == locale[1] &&
                help.Contains("Lunaris Dock") && descriptions.Add(help),
                "one-line support action and accessible description change in the same settings view: " + locale[0]);
            if (locale[0] == "ru")
                Require(help == "Если вам нравится Lunaris Dock, вы можете поблагодарить автора и поддержать разработку.",
                    "Russian support copy matches the requested wording");
        }
        switchLanguage(previous);

        // Class handlers run before the view's instance handler. Exercise the actual
        // Hyperlink click and intercept its navigation inside this test process.
        int clicks = 0;
        var probe = new Uri("about:blank");
        link.NavigateUri = probe;
        EventManager.RegisterClassHandler(typeof(Hyperlink), Hyperlink.RequestNavigateEvent,
            new RequestNavigateEventHandler(delegate(object sender, RequestNavigateEventArgs e) {
                if (sender == link && e.Uri == probe) { e.Handled = true; clicks++; }
            }));
        link.DoClick();
        Require(clicks == 1,"support hyperlink activation requests browser navigation without visiting the payment page");
    }

    static void Surfaces()
    {
        var settings = new UserSettings();
        int writes = 0;
        using (var platform = new PlatformServices(true))
        using (var ui = new DesktopUi(platform,settings,delegate {writes++;},delegate {}))
        {
            var prefsType = Product.GetType("Lunaris.Preferences", true);
            var prefs = (Window)Activator.CreateInstance(prefsType, Instance, null, new object[]{ui}, null);
            typeof(DesktopUi).GetField("preferences", Instance).SetValue(ui,prefs);
            var view = (FrameworkElement)prefs.Content;
            Support(prefs,view);
            var link = (Button)view.FindName("ReleaseLink");
            var install = (Button)view.FindName("InstallUpdate");
            var check = (Button)view.FindName("CheckUpdates");
            var card = (Border)view.FindName("UpdateCard");
            Require(card.Visibility == Visibility.Collapsed && check.IsEnabled && !install.IsEnabled,
                "manual release check available without an update");
            string version = (string)Updates.GetField("CurrentVersion", Static).GetValue(null);
            Require(link.Visibility == Visibility.Collapsed && (string)((Button)view.FindName("ProjectLink")).ToolTip == Project &&
                ((TextBlock)view.FindName("CurrentVersion")).Text.Contains(version), "settings expose app version and project before a release is available");
            var publish = typeof(DesktopUi).GetMethod("SetAvailableUpdate", Instance);
            var newer = Read("v2.0.0");
            publish.Invoke(ui, new[]{newer});
            Require(link.Visibility == Visibility.Visible && link.Content.ToString().Contains("2.0.0") &&
                (string)link.ToolTip == Project + "/releases/tag/v2.0.0" && writes == 0,
                "release notification updates the existing settings without saving the profile");
            Require(card.Visibility == Visibility.Visible && !install.IsEnabled &&
                !String.IsNullOrEmpty(((TextBlock)view.FindName("UpdateDetail")).Text),
                "missing packages preserve the link without enabling installation");
            typeof(DesktopUi).GetProperty("UpdateSupported",Instance).SetValue(ui,true,null);
            prefsType.GetMethod("RefreshUpdates",Instance).Invoke(prefs,null);
            Require(!install.IsEnabled,"a release without a checksum cannot be installed");
            publish.Invoke(ui,new[]{WithAssets(false,Assets(Setup))});
            Require(!install.IsEnabled,"an installed preview cannot run Setup");
            typeof(DesktopUi).GetProperty("UpdateSupported",Instance).SetValue(ui,true,null);
            prefsType.GetMethod("RefreshUpdates",Instance).Invoke(prefs,null);
            Require(install.IsEnabled && install.Content != null,"assets published later under the same tag enable one-click update");
            var screenType = Product.GetType("Lunaris.ScreenInfo", true);
            var bounds = new Rect(-32000,-32000,1000,600);
            var screen = Activator.CreateInstance(screenType, Instance, null, new object[]{"test","test",true,bounds,bounds,1.0}, null);
            var dockType = Product.GetType("Lunaris.DockSurface", true);
            var dock = (Window)Activator.CreateInstance(dockType, Instance, null, new[]{(object)ui,screen}, null);
            try
            {
                var render = dockType.GetMethod("Render", Instance | BindingFlags.DeclaredOnly);
                render.Invoke(dock, new[]{screen});
                var start = WithId((DependencyObject)dock.Content,"OpenLaunchpad");
                Require(start != null && WithId(start,"Dock.UpdateBadge") != null &&
                    AutomationProperties.GetItemStatus(start).Contains("2.0.0"), "Start button shows a visible release badge and accessible version");
                settings.ShowUpdateBadge = false;
                render.Invoke(dock, new[]{screen});
                Require(WithId((DependencyObject)dock.Content,"Dock.UpdateBadge") == null && link.Visibility == Visibility.Visible,
                    "disabling the badge keeps the release available in preferences");
                publish.Invoke(ui,new object[]{null});
                Require(link.Visibility == Visibility.Collapsed && writes == 0, "withdrawn release clears the notification without saving the profile");
            }
            finally { dock.Close(); }
        }
    }

    static void WaitFor(Func<bool> ready)
    {
        var frame = new DispatcherFrame();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        poll.Tick += delegate { if (ready() || clock.ElapsedMilliseconds > 5000) frame.Continue = false; };
        poll.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { poll.Stop(); }
        if (!ready()) throw new TimeoutException("Update check did not reach the expected state.");
    }

    static void AutomaticChecks()
    {
        var serializer = new DataContractJsonSerializer(typeof(UserSettings));
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"ShowUpdateBadge\":false}")))
        {
            var old = (UserSettings)serializer.ReadObject(stream);
            Require(new UserSettings().AutoCheckUpdates && old.AutoCheckUpdates && !old.ShowUpdateBadge,
                "new and existing profiles check automatically, independent of the badge preference");
        }

        var settings = new UserSettings { AutoCheckUpdates = false };
        using (var stream = new MemoryStream())
        {
            serializer.WriteObject(stream, settings);
            stream.Position = 0;
            settings = (UserSettings)serializer.ReadObject(stream);
        }
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        int writes = 0;
        try
        {
            using (var platform = new PlatformServices(true))
            using (var ui = new DesktopUi(platform,settings,delegate {writes++;},delegate {}))
            {
                var reply = new Reply { Status = HttpStatusCode.OK, Content = Body("v999.0.0",false,false) };
                var service = typeof(DesktopUi).GetField("releases",Instance);
                ((IDisposable)service.GetValue(ui)).Dispose();
                service.SetValue(ui,Activator.CreateInstance(Updates,Instance,null,new object[]{reply},null));
                var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
                typeof(DesktopUi).GetField("releaseTimer",Instance).SetValue(ui,timer);
                var prefs = (Window)Activator.CreateInstance(Product.GetType("Lunaris.Preferences",true),Instance,null,new object[]{ui},null);
                typeof(DesktopUi).GetField("preferences",Instance).SetValue(ui,prefs);
                var view = (FrameworkElement)prefs.Content;
                var auto = (CheckBox)view.FindName("AutoCheckUpdates");
                var check = (Button)view.FindName("CheckUpdates");
                var status = (TextBlock)view.FindName("UpdateResult");
                typeof(DesktopUi).GetMethod("CheckUpdates",Instance).Invoke(ui,new object[]{false,false});
                Require(auto.IsChecked == false && check.IsEnabled && reply.Requests == 0 && status.Text.Length > 0,
                    "manual-only mode survives serialization and skips startup and timer checks");
                check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitFor(() => check.IsEnabled);
                Require(reply.Requests == 1 && status.Text.Contains("999.0.0") && !timer.IsEnabled,
                    "manual check shows an available release without rearming automatic checks");

                reply.Pending = new TaskCompletionSource<HttpResponseMessage>();
                auto.IsChecked = true;
                WaitFor(() => reply.Requests == 2);
                auto.IsChecked = false;
                WaitFor(() => check.IsEnabled);
                Require(writes == 2 && reply.Pending.Task.IsCanceled && !timer.IsEnabled && status.Text.Contains("999.0.0") &&
                    !settings.AutoCheckUpdates && settings.ShowUpdateBadge,
                    "disabling checks cancels the pending background request and preserves the previous result and badge setting");

                reply.Pending = new TaskCompletionSource<HttpResponseMessage>();
                auto.IsChecked = true;
                WaitFor(() => reply.Requests == 3);
                auto.IsChecked = false;
                reply.Pending = null;
                reply.Status = HttpStatusCode.NotFound;
                auto.IsChecked = true;
                WaitFor(() => check.IsEnabled);
                Require(reply.Requests == 4 && timer.IsEnabled && !status.Text.Contains("999.0.0"),
                    "quickly re-enabling schedules one immediate check and resumes polling");
                auto.IsChecked = false;
                Require(!timer.IsEnabled && check.IsEnabled, "disabling checks stops the running timer");

                reply.Pending = new TaskCompletionSource<HttpResponseMessage>();
                check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitFor(() => reply.Requests == 5);
                auto.IsChecked = true;
                auto.IsChecked = false;
                reply.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply.Content) });
                WaitFor(() => check.IsEnabled);
                Require(reply.Requests == 5 && !timer.IsEnabled && status.Text.Contains("999.0.0"),
                    "switching automatic checks never cancels or duplicates a pending manual check");
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [STAThread]
    public static int Main()
    {
        try { Responses(); Downloads(); Rollback(); Surfaces(); AutomaticChecks(); return 0; }
        catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
