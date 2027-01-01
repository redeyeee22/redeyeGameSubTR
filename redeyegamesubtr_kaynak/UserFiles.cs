using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GameSubTR.Services;

public static class UserFiles
{
    public static string Glossary => Path.Combine(AppContext.BaseDirectory, "sozluk.txt");
    public static string History => Path.Combine(AppContext.BaseDirectory, "gecmis.txt");

    // Her satır: çeviride çıkan=olmasını istediğin
    public static string ApplyGlossary(string text)
    {
        try
        {
            if (!File.Exists(Glossary)) return text;
            foreach (var line in File.ReadAllLines(Glossary, Encoding.UTF8))
            {
                var p = line.Split('=', 2);
                if (p.Length != 2 || p[0].Trim().Length == 0 || line.StartsWith('#')) continue;
                string to = p[1].Trim();
                text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(p[0].Trim())}(?!\w)", _ => to);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return text;
    }

    public static void Log(string english, string turkish)
    {
        try { File.AppendAllText(History, $"{DateTime.Now:g} | {english} | {turkish}{Environment.NewLine}", Encoding.UTF8); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Open(string path, string header)
    {
        if (!File.Exists(path)) File.WriteAllText(path, header + Environment.NewLine, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
