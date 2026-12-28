using System.IO;
using System.IO.Pipes;

namespace Marevo.Core;

public static class SingleInstance
{
    static Mutex mutex;
    static readonly string Name = "Marevo-" + Environment.UserName +
        (Environment.GetEnvironmentVariable("MAREVO_DATA") is { Length: > 0 } d
            || (Data.Portable && (d = Data.Folder) != null)
            ? "-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(d)))[..12] : "");

    public static bool Acquire(string[] args)
    {
        mutex = new Mutex(true, Name, out bool first);
        if (first) return true;
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            using var w = new StreamWriter(pipe);
            w.WriteLine(args.FirstOrDefault(a => !a.StartsWith('-')) ?? "");
        }
        catch { }
        return false;
    }

    public static void Listen(Action<string> open) => Task.Run(async () =>
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var r = new StreamReader(pipe);
                open(await r.ReadLineAsync() ?? "");
            }
            catch (Exception ex) { Data.Log(ex); await Task.Delay(1000); }
        }
    });
}
