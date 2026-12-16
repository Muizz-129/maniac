using Microsoft.Diagnostics.Runtime;
using System.IO;
using System.Text;

namespace Maniac.Stable;

static class DumpScanner
{
    public static string Scan(string dumpPath)
    {
        if (!File.Exists(dumpPath))
            throw new FileNotFoundException($"Fail dump tidak dijumpai: {dumpPath}");

        var sb = new StringBuilder();
        using var target = DataTarget.LoadDump(dumpPath);
        using var runtime = target.ClrVersions[0].CreateRuntime();
        var domain = runtime.AppDomains[0];
        var types = ClrTypes.Load(runtime);

        var gameType = types.FirstOrDefault(t => t.Name == "#=zkmaX9hUnmHHL5HkIrMmymKvAqpQS");
        sb.AppendLine("=== INT32 & ENUM DALAM GAMETYPE ===");
        if (gameType != null)
        {
            foreach (var sf in gameType.StaticFields)
            {
                if (!sf.IsInitialized(domain)) continue;
                if (sf.ElementType == ClrElementType.Int32 || sf.Type?.IsEnum == true)
                {
                    int v = sf.Read<int>(domain);
                    sb.AppendLine($"  {sf.Name} ({sf.Type?.Name}) = {v}");
                }
            }
        }

        sb.AppendLine("\n=== INT32 DALAM AUDIO ENGINE ===");
        var audioType = types.FirstOrDefault(t => t.Name == "#=z0q5g0JrbjZ52ccJS7g==");
        if (audioType != null)
        {
            foreach (var sf in audioType.StaticFields)
            {
                if (!sf.IsInitialized(domain)) continue;
                if (sf.ElementType == ClrElementType.Int32)
                {
                    int v = sf.Read<int>(domain);
                    sb.AppendLine($"  {sf.Name} = {v}");
                }
            }
        }

        return sb.ToString();
    }
}
