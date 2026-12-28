using System.Security.Cryptography;
using System.Xml.Linq;
using Xunit;

namespace MonitorCoreTests;

public sealed class IntegrityTests
{
    private const string FrozenPrototypeSha256 = "0f69881b1c32c4642b0011cd908daadd56cdffb4fefc9b1732e971c59c638ae2";

    private static readonly Dictionary<string, string> LockedUiSha256 = new(StringComparer.Ordinal)
    {
        ["app.js"] = "43d8b79cb3de64e454fd31c7bd379e753a247cda22b9e6b59ca7624cbcf8c47c",
        ["charts.js"] = "f8c1c62d80f0a4901ac1ab99d6b12486c924f0966730fb335ef74bdda8fd5c78",
        ["charts_math.js"] = "e192c284ae7ee1937997235e0b45cfe77adc658df4d3ac894af63764464c9d97",
        ["index.html"] = "f95dab220881b368a3ea2bd524872fc234b2b518b4209741afb8b85a1bbd6413",
        ["styles.css"] = "99e4fea9835d630d7b4ead41ce574718b396f55203e9560401c5071544a05207",
        ["theme_init.js"] = "7ff7165a72a2a50491fd9f14b4edd093a8c179294741810905e81550894149cc",
        ["ui_format.js"] = "61b1a20b8f12730f7d3f0fe537e192ac078885bea70f0c7a9c0e2301b07d99d8",
        ["ui_rows.js"] = "c956a22ae8ec52795473b9bbb2c565f93937325f68e9dbc4f9510128f51aeb15",
        ["hardware-monitor.svg"] = "6964c22d601abe6295ebbea090f74c122f2043949520c26d52706772cfa640e7",
    };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md")) && File.Exists(Path.Combine(dir.FullName, "NOTICE")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string Sha256Hex(string path) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void FrozenPrototypeAndAllUiAssets_MatchLockedDigests()
    {
        string root = FindRepoRoot();
        string proto = Path.Combine(root, "docs", "design_references", "monitor_de_hardware.html");
        Assert.Equal(FrozenPrototypeSha256, Sha256Hex(proto));

        foreach (KeyValuePair<string, string> entry in LockedUiSha256)
        {
            string file = Path.Combine(root, "src", "monitor_core", "ui", entry.Key);
            Assert.True(File.Exists(file), $"Missing UI asset {entry.Key}");
            Assert.Equal(entry.Value, Sha256Hex(file));
        }
    }

    [Fact]
    public void ProjectFiles_LockBare001AndWindowsBuildInvariants()
    {
        string root = FindRepoRoot();
        string[] csprojs = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories);
        Assert.Equal(3, csprojs.Length);

        foreach (string csproj in csprojs)
        {
            XDocument doc = XDocument.Load(csproj);
            Assert.Equal("0.0.1", doc.Descendants("Version").Single().Value);
            Assert.Equal("0.0.1.0", doc.Descendants("AssemblyVersion").Single().Value);
            Assert.Equal("0.0.1.0", doc.Descendants("FileVersion").Single().Value);
            Assert.Equal("0.0.1", doc.Descendants("InformationalVersion").Single().Value);
        }

        string winCsproj = Path.Combine(root, "src", "monitor_windows", "monitor_windows.csproj");
        XDocument winDoc = XDocument.Load(winCsproj);
        Assert.Equal("WinExe", winDoc.Descendants("OutputType").Single().Value);
        Assert.Equal("false", winDoc.Descendants("PublishTrimmed").Single().Value);

        string manifest = File.ReadAllText(Path.Combine(root, "src", "monitor_windows", "app.manifest"));
        Assert.Contains("level=\"requireAdministrator\"", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void RepositoryTextFiles_ContainNoLegacyDriversOrLocalHomePaths()
    {
        string root = FindRepoRoot();
        string[] forbidden = ["/home/", @"C:\Users\"];
        string[] codeExtensions = [".cs", ".csproj", ".manifest", ".yml", ".md", ".txt"];

        foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            if (!codeExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                && Path.GetFileName(path) != "NOTICE")
            {
                continue;
            }

            string text = File.ReadAllText(path);
            string fileName = Path.GetFileName(path);
            if (!fileName.Equals("integrity_tests.cs", StringComparison.OrdinalIgnoreCase))
            {
                foreach (string token in forbidden)
                    Assert.DoesNotContain(token, text, StringComparison.OrdinalIgnoreCase);
            }

            if (!fileName.Equals("integrity_tests.cs", StringComparison.OrdinalIgnoreCase)
                && !fileName.Equals("problem_anchor.md", StringComparison.OrdinalIgnoreCase)
                && !fileName.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase)
                && !fileName.Equals("README.md", StringComparison.OrdinalIgnoreCase)
                && !fileName.Equals("NOTICE", StringComparison.OrdinalIgnoreCase))
            {
                Assert.DoesNotContain("WinRing0", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("PawnIO_setup.exe", text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
