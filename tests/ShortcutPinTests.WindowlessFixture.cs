using System;
using System.Diagnostics;
using System.IO;

internal static class ShortcutLaunchProbe
{
    static void Main(string[] args)
    {
        string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "started.txt");
        string[] receipt = { Process.GetCurrentProcess().Id.ToString(), args.Length.ToString(), Environment.CurrentDirectory };
        File.WriteAllLines(marker + ".tmp", receipt);
        File.Move(marker + ".tmp", marker);
    }
}
