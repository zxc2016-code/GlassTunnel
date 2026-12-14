using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace GlassTunnel.App.Services;

public sealed record UpdateAsset(string Name, string Url, long Size, string? Digest);

public sealed record UpdateInfo(
    string Tag,
    string Name,
    string Body,
    string HtmlUrl,
    DateTimeOffset PublishedAt,
    IReadOnlyList<UpdateAsset> Assets);

/// <summary>GitHub Releases 更新检查 / 下载 / 解压重启。只使用公开 API，无账号、无遥测。</summary>
public static class UpdateService
{
    private const string Repo = "zxc2016-code/GlassTunnel";
    private const string CurrentTag = "v1.0.0-beta";

    private static readonly HttpClient Http = CreateClient();

    public static string CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GlassTunnel/" + CurrentVersion);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken token = default)
    {
        var json = await Http.GetStringAsync(
            $"https://api.github.com/repos/{Repo}/releases?per_page=10", token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean())
            {
                continue;
            }

            var tag = release.GetProperty("tag_name").GetString() ?? string.Empty;
            if (!IsNewer(tag, CurrentTag))
            {
                continue;
            }

            var assets = new List<UpdateAsset>();
            if (release.TryGetProperty("assets", out var assetArray))
            {
                foreach (var asset in assetArray.EnumerateArray())
                {
                    assets.Add(new UpdateAsset(
                        asset.GetProperty("name").GetString() ?? string.Empty,
                        asset.GetProperty("browser_download_url").GetString() ?? string.Empty,
                        asset.GetProperty("size").GetInt64(),
                        asset.TryGetProperty("digest", out var digest) ? digest.GetString() : null));
                }
            }

            return new UpdateInfo(
                tag,
                release.GetProperty("name").GetString() ?? tag,
                release.GetProperty("body").GetString() ?? string.Empty,
                release.GetProperty("html_url").GetString() ?? string.Empty,
                release.GetProperty("published_at").GetDateTimeOffset(),
                assets);
        }

        return null;
    }

    public static UpdateAsset? PickAsset(UpdateInfo info)
    {
        // 优先框架依赖包（小），否则自包含包。
        return info.Assets.FirstOrDefault(a =>
                   a.Name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase) &&
                   !a.Name.Contains("portable", StringComparison.OrdinalIgnoreCase))
               ?? info.Assets.FirstOrDefault(a =>
                   a.Name.EndsWith("-win-x64-portable.zip", StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<string> DownloadAsync(
        UpdateInfo info,
        UpdateAsset asset,
        IProgress<double>? progress = null,
        CancellationToken token = default)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GlassTunnel",
            "updates",
            info.Tag);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Path.GetFileName(asset.Name));

        using var response = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? asset.Size;

        await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                done += read;
                if (total > 0)
                {
                    progress?.Report((double)done / total);
                }
            }
        }

        var expected = asset.Digest?.Replace("sha256:", string.Empty, StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(expected))
        {
            File.Delete(path);
            throw new InvalidDataException("发布资产缺少 SHA256 digest，已取消自动安装；请打开发布页手动下载。");
        }

        var actual = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, token)
            .ConfigureAwait(false)));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(path);
            throw new InvalidDataException("更新包 SHA256 校验失败，已删除下载文件。");
        }

        return path;
    }

    public static void InstallAndRestart(string zipPath)
    {
        var appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var script = Path.Combine(Path.GetDirectoryName(zipPath)!, "install-update.cmd");
        var pid = Environment.ProcessId;

        var content = $"""
            @echo off
            setlocal
            :wait
            tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
            if not errorlevel 1 (
              timeout /t 1 /nobreak >nul
              goto wait
            )
            powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '{zipPath}' -DestinationPath '{appDir}' -Force; Start-Process '{Path.Combine(appDir, "GlassTunnel.exe")}'"
            del "%~f0"
            """;

        File.WriteAllText(script, content, Encoding.Default);
        Process.Start(new ProcessStartInfo
        {
            FileName = script,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });

        Application.Current.Shutdown();
    }

    private static bool IsNewer(string tag, string current)
    {
        var a = Parse(tag);
        var b = Parse(current);
        var cmp = a.version.CompareTo(b.version);
        if (cmp != 0)
        {
            return cmp > 0;
        }

        // 同版本号：beta < beta.1 < rc < 正式版
        return string.CompareOrdinal(a.pre, b.pre) > 0;
    }

    private static (Version version, string pre) Parse(string tag)
    {
        var value = tag.TrimStart('v', 'V');
        var dash = value.IndexOf('-');
        var number = dash >= 0 ? value[..dash] : value;
        var pre = dash >= 0 ? value[(dash + 1)..] : "zzz";
        return (Version.TryParse(number, out var v) ? v : new Version(0, 0, 0), pre);
    }
}
