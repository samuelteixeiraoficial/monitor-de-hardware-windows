using System.Reflection;

namespace MonitorCore;

public static class UiAssets
{
    private static readonly Assembly CoreAssembly = typeof(UiAssets).Assembly;

    public static byte[]? ReadBytes(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename)
            || filename.Contains('/')
            || filename.Contains('\\')
            || filename.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        using Stream? stream = CoreAssembly.GetManifestResourceStream($"ui/{filename}");
        if (stream is null)
            return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
}
