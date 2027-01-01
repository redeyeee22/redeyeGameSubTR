using System.IO;
using System.Windows;
using GameSubTR.Services;

namespace GameSubTR;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Oyun işlemciyi doldurduğunda çeviri geri kalmasın.
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
        if (!e.Args.Contains("--selftest")) { new MainWindow().Show(); return; }
        string report = Path.Combine(AppContext.BaseDirectory, "selftest.txt");
        try
        {
            using var t = new Translator();
            string[] samples = { "We have to leave before sunrise.", "Think what you want.", "You figured it out.", "That's ridiculous." };
            File.WriteAllText(report, string.Join("\n", samples.Select(x => x + " => " + t.Translate(x))));
            Shutdown(0);
        }
        catch (Exception ex) { File.WriteAllText(report, ex.ToString()); Shutdown(1); }
    }
}
