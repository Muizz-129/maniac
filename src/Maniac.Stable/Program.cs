using System.IO;
using System.Windows;

namespace Maniac.Stable;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "selftest"))
        {
            try
            {
                SelfTest.Run();
                Console.WriteLine("selftest ok");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }

        if (args.Length > 0 && (args[0] == "--dump" || args[0] == "dump"))
        {
            string dumpPath = args.Length > 1
                ? args[1]
                : Path.Combine(Path.GetTempPath(), "osu!.DMP");
            string outPath = Path.Combine(AppContext.BaseDirectory, "stable_layout_dump.txt");

            try
            {
                string report = DumpScanner.Scan(dumpPath);
                File.WriteAllText(outPath, report);
                Console.WriteLine(report);
                Console.WriteLine($"Laporan disimpan ke: {outPath}");
                return 0;
            }
            catch (Exception ex)
            {
                string err = ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace;
                File.WriteAllText(outPath, err);
                Console.Error.WriteLine(err);
                return 1;
            }
        }

        var app = new App();
        app.Run();
        return 0;
    }
}
