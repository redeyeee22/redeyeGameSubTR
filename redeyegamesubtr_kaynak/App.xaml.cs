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
            string result = t.Translate("We have to leave before sunrise.");
            File.WriteAllText(report, result);
            Shutdown(result.Length > 0 ? 0 : 1);
        }
        catch (Exception ex) { File.WriteAllText(report, ex.ToString()); Shutdown(1); }
    }
}
