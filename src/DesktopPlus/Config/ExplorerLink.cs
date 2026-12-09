using System.IO.Pipes;

namespace DesktopPlus.Config;

/// <summary>Lets a second Desktop+ launched with --explore hand its folder to the running instance, then exit.</summary>
internal static class ExplorerLink
{
    private const string Pipe = "DesktopPlus.Explore";

    public static bool Send(string path)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.Out);
            client.Connect(2000);
            using var writer = new StreamWriter(client);
            writer.WriteLine(path);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Could not reach the running Desktop+", ex);
            return false;
        }
    }

    public static void Listen(Action<string> open)
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(Pipe, PipeDirection.In, 1);
                    server.WaitForConnection();
                    string? path = new StreamReader(server).ReadLine();
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        open(path);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Explore link", ex);
                    Thread.Sleep(1000);
                }
            }
        }) { IsBackground = true, Name = "Desktop+ explore link" }.Start();
    }
}
