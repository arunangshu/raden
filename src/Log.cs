namespace Raden;
public static class Log {
    static readonly object L = new(); static StreamWriter _w; public static bool Echo; public static string Name = "raden";
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Raden");
    public static void Write(string s) { lock (L) { try { if (_w == null) { Directory.CreateDirectory(Dir); _w = new StreamWriter(Path.Combine(Dir, Name + ".log"), false) { AutoFlush = true }; } _w.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {s}"); } catch { } if (Echo) { Console.WriteLine(s); Console.Out.Flush(); } } }
}
