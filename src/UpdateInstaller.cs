using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Xml;
using Microsoft.Win32;

namespace Lunaris
{
    // The current EXE and its guardian must both be unmapped before replacement.
    // Run a temporary copy from a sibling staging directory on the same volume.
    internal static class UpdateInstaller
    {
        private const string App = "LunarisDock.exe";
        private const string Helper = "LunarisUpdate.exe";
        private const string Prefix = ".lunaris-update-";
        private const string Signal = @"Local\Lunaris.Update.";
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{667F8C56-9E92-4C1A-8FA3-18D59F1A575D}_is1";
        private static readonly string[] PortableFiles = {
            "README.txt", "LICENSE", "Lucide-LICENSE.txt", "Тестовый запуск.cmd", App + ".config", App
        };

        private static bool InstalledHere(string exe)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            {
                string path = key == null ? null : key.GetValue("InstallLocation") as string;
                return !String.IsNullOrEmpty(path) &&
                    String.Equals(Path.Combine(path, App), exe, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static bool Supported(bool preview)
        {
            if (SettingsStore.Portable) return true;
            try { return !preview && InstalledHere(typeof(UpdateInstaller).Assembly.Location); }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
            catch (IOException) { return false; }
        }

        internal static void Start(byte[] bytes, string version, bool preview, CancellationToken cancellation)
        {
            if (!Supported(preview)) throw new InvalidOperationException();
            bool portable = SettingsStore.Portable;
            string token = Guid.NewGuid().ToString("N");
            string exe = typeof(UpdateInstaller).Assembly.Location;
            string stage = Path.Combine(Path.GetDirectoryName(exe), Prefix + token);
            string helper = Path.Combine(stage, Helper);
            string package = Path.Combine(stage, portable ? "Portable.zip" : "Setup.exe");
            string hash;
            using (var input = new MemoryStream(bytes)) hash = ReleaseUpdates.Hash(input);
            Directory.CreateDirectory(stage);
            try
            {
                using (var file = new FileStream(package, FileMode.CreateNew, FileAccess.Write))
                    file.Write(bytes, 0, bytes.Length);
                File.Copy(exe, helper);
                using (var parent = Process.GetCurrentProcess())
                using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Signal + token))
                using (var proceed = new EventWaitHandle(false, EventResetMode.ManualReset, Signal + token + ".go"))
                {
                    string args = "--apply-update " + token + " " + parent.Id + " " + version + " " + hash +
                        " " + Loc.Language + (portable ? " portable" : " setup") + (preview ? " --preview" : "");
                    using (var worker = Launch(helper, args))
                    {
                        var clock = Stopwatch.StartNew();
                        while (!ready.WaitOne(80))
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if (worker.HasExited || clock.ElapsedMilliseconds > 30000) throw new InvalidDataException();
                        }
                        cancellation.ThrowIfCancellationRequested();
                        proceed.Set();
                    }
                }
            }
            catch
            {
                TryDelete(package);
                CleanHelper(token);
                throw;
            }
        }

        internal static int Run(string[] args)
        {
            Guid id;
            int pid;
            Version version;
            if ((args.Length != 7 && args.Length != 8) || !Guid.TryParseExact(args[1], "N", out id) ||
                !Int32.TryParse(args[2], out pid) || !Version.TryParse(args[3], out version) || version.Build < 0 ||
                (args[6] != "portable" && args[6] != "setup") ||
                (args.Length == 8 && (args[7] != "--preview" || args[6] != "portable"))) return 2;
            if (version.Revision < 0) version = new Version(version.Major, version.Minor, version.Build, 0);
            if (version <= typeof(UpdateInstaller).Assembly.GetName().Version) return 2;
            string token = id.ToString("N");
            bool portable = args[6] == "portable";
            string stage = Path.GetDirectoryName(typeof(UpdateInstaller).Assembly.Location);
            string root = Path.GetDirectoryName(stage);
            if (root == null || Path.GetFileName(stage) != Prefix + token) return 2;
            string exe = Path.Combine(root, App);
            string package = Path.Combine(stage, portable ? "Portable.zip" : "Setup.exe");
            string restart = "--updated " + token + (args.Length == 8 ? " --preview" : "");
            bool stopped = false;
            try
            {
                Loc.Use(args[5]);
                using (var parent = Process.GetProcessById(pid))
                using (var ready = EventWaitHandle.OpenExisting(Signal + token))
                using (var proceed = EventWaitHandle.OpenExisting(Signal + token + ".go"))
                using (var source = File.OpenRead(package))
                {
                    if (!String.Equals(parent.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase) ||
                        ReleaseUpdates.Hash(source) != args[4]) return 2;
                    if (portable) ExtractPortable(source, stage, version);
                    else
                    {
                        if (!InstalledHere(exe)) return 2;
                        ValidateSetup(package, version);
                    }
                    ready.Set();
                    if (!proceed.WaitOne(10000) || !parent.WaitForExit(60000)) return 3;
                    stopped = true;
                    if (portable) ReplacePortable(stage, root, () => Launch(exe, restart).Dispose());
                    else
                    {
                        InstallSetup(package, root, version);
                        Launch(exe, restart).Dispose();
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (stopped)
                {
                    try { Launch(exe, restart).Dispose(); }
                    catch (Exception restartError) { ex = new AggregateException(ex, restartError); }
                    MessageBox.Show(Loc.Get("InstallFailed") + "\n\n" + ex.Message, "Lunaris Dock",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return 1;
            }
            finally
            {
                TryDelete(package);
                if (portable) foreach (string name in PortableFiles) TryDelete(Path.Combine(stage, name));
            }
        }

        private static Process Launch(string exe, string arguments)
        {
            return Process.Start(new ProcessStartInfo(exe, arguments) {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)
            });
        }

        private static void ValidateSetup(string path, Version version)
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if ((info.ProductName ?? "").Trim() != "Lunaris Dock" || (info.FileDescription ?? "").Trim() != "Lunaris Dock Setup" ||
                new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart) != version)
                throw new InvalidDataException();
        }

        private static void InstallSetup(string package, string root, Version version)
        {
            // Inno's postinstall launch is skipifsilent. Only the helper restarts Dock.
            using (var setup = Launch(package, "/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LUNARISUPDATE=1 /DIR=\"" + root + "\""))
            {
                setup.WaitForExit();
                if (setup.ExitCode != 0 || AssemblyName.GetAssemblyName(Path.Combine(root, App)).Version != version)
                    throw new InvalidDataException();
            }
        }

        private static void ExtractPortable(Stream source, string stage, Version version)
        {
            source.Position = 0;
            using (var zip = new ZipArchive(source, ZipArchiveMode.Read, true))
            {
                // Only known basenames are used as paths. Data and personal files never participate.
                foreach (string name in PortableFiles)
                {
                    var entry = zip.GetEntry("LunarisDock-Portable/" + name);
                    if (entry == null || entry.Length <= 0 || entry.Length > 32 * 1024 * 1024)
                        throw new InvalidDataException();
                    using (var input = entry.Open())
                    using (var output = new FileStream(Path.Combine(stage, name), FileMode.CreateNew, FileAccess.Write))
                    {
                        var buffer = new byte[65536];
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (output.Length + count > entry.Length) throw new InvalidDataException();
                            output.Write(buffer, 0, count);
                        }
                        if (output.Length != entry.Length) throw new InvalidDataException();
                    }
                }
            }
            var config = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(Path.Combine(stage, App + ".config"))) config.Load(reader);
            if (config.SelectSingleNode("/configuration/appSettings/add[@key='LunarisPortable' and @value='true']") == null ||
                AssemblyName.GetAssemblyName(Path.Combine(stage, App)).Version != version)
                throw new InvalidDataException();
        }

        private static void ReplacePortable(string stage, string root, Action restart)
        {
            int done = 0;
            try
            {
                // Another running copy (for example a preview) must release the image first.
                using (File.Open(Path.Combine(root, App), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                foreach (string name in PortableFiles)
                {
                    string from = Path.Combine(stage, name), to = Path.Combine(root, name);
                    if (File.Exists(to))
                    {
                        if ((File.GetAttributes(to) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
                        File.Replace(from, to, from + ".old");
                    }
                    else File.Move(from, to);
                    ++done;
                }
                restart();
            }
            catch
            {
                while (done > 0)
                {
                    string name = PortableFiles[--done];
                    string backup = Path.Combine(stage, name + ".old"), target = Path.Combine(root, name);
                    if (File.Exists(backup)) File.Replace(backup, target, null);
                    else File.Delete(target);
                }
                throw;
            }
            foreach (string name in PortableFiles) TryDelete(Path.Combine(stage, name + ".old"));
        }

        private static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static void CleanHelper(string token)
        {
            Guid id;
            if (!Guid.TryParseExact(token, "N", out id)) return;
            string stage = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Prefix + id.ToString("N"));
            ThreadPool.QueueUserWorkItem(delegate {
                for (int i = 0; i < 50 && Directory.Exists(stage); ++i)
                {
                    try
                    {
                        if ((File.GetAttributes(stage) & FileAttributes.ReparsePoint) != 0) return;
                        File.Delete(Path.Combine(stage, Helper));
                        Directory.Delete(stage, false);
                        return;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    Thread.Sleep(100);
                }
            });
        }
    }
}
