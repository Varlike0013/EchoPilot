using System.Diagnostics;
using System.IO;
using System.Net.Http;
using EchoPilot.Models;
using WPF_MES.Shared;

namespace EchoPilot.Services.Speech;

/// <summary>
/// 下载源定义。
/// </summary>
public sealed class ModelDownloadSource
{
    public string Key { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string UrlTemplate { get; init; } = string.Empty; // 用 {file} 占位

    public string BuildUrl(string fileName) => UrlTemplate.Replace("{file}", fileName);

    public override string ToString() => DisplayName;
}

/// <summary>
/// 管理 Whisper 模型文件：列出、查询、下载（带速度/多源回退）、删除。
/// </summary>
public sealed class WhisperModelManager
{
    private readonly string _modelDir;
    private readonly Dictionary<string, CancellationTokenSource> _downloads = new();
    private readonly object _sync = new();

    public static IReadOnlyList<ModelDownloadSource> Sources { get; } = new[]
    {
        new ModelDownloadSource
        {
            Key = "hf-mirror",
            DisplayName = "HF 镜像（国内推荐）",
            UrlTemplate = "https://hf-mirror.com/ggerganov/whisper.cpp/resolve/main/{file}",
        },
        new ModelDownloadSource
        {
            Key = "huggingface",
            DisplayName = "HuggingFace 官方",
            UrlTemplate = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{file}",
        },
        new ModelDownloadSource
        {
            Key = "custom",
            DisplayName = "自定义 URL",
            UrlTemplate = string.Empty,
        },
    };

    public WhisperModelManager()
    {
        _modelDir = AppPaths.CacheDir;
        Directory.CreateDirectory(_modelDir);
    }

    public string GetModelPath(string size) => Path.Combine(_modelDir, WhisperModelInfo.Get(size).FileName);

    public bool IsDownloaded(string size)
    {
        string path = GetModelPath(size);
        return File.Exists(path) && new FileInfo(path).Length > 1024 * 1024;
    }

    public long GetModelBytes(string size)
    {
        string path = GetModelPath(size);
        return File.Exists(path) ? new FileInfo(path).Length : 0;
    }

    public bool IsDownloading(string size)
    {
        lock (_sync) return _downloads.ContainsKey(size);
    }

    /// <summary>
    /// 按配置的下载源构造候选 URL 列表：首选源失败后自动回退到其他内置源（custom 不参与回退）。
    /// </summary>
    public IReadOnlyList<string> BuildCandidateUrls(string size, string sourceKey, string customTemplate)
    {
        var info = WhisperModelInfo.Get(size);
        var result = new List<string>();

        if (sourceKey.Equals("custom", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(customTemplate) && customTemplate.Contains("{file}"))
                result.Add(customTemplate.Trim().Replace("{file}", info.FileName));
            else
                result.Add(Sources[0].BuildUrl(info.FileName)); // 自定义无效时退回镜像
            return result;
        }

        // 首选用户选的源
        var selected = Sources.FirstOrDefault(s => s.Key.Equals(sourceKey, StringComparison.OrdinalIgnoreCase)) ?? Sources[0];
        result.Add(selected.BuildUrl(info.FileName));

        // 回退：其他内置源
        foreach (var src in Sources.Where(s => s.Key != "custom" && s.Key != selected.Key))
            result.Add(src.BuildUrl(info.FileName));

        return result;
    }

    /// <summary>
    /// 下载指定模型，实时报告进度与速度；首选源失败自动换下一个源重试。
    /// </summary>
    public async Task DownloadAsync(
        string size,
        string sourceKey,
        string customTemplate,
        IProgress<ModelDownloadProgress> progress,
        CancellationToken cancellationToken = default)
    {
        var info = WhisperModelInfo.Get(size);
        string path = GetModelPath(info.Size);
        var urls = BuildCandidateUrls(info.Size, sourceKey, customTemplate);

        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_sync)
        {
            if (_downloads.TryGetValue(info.Size, out var old)) old.Cancel();
            _downloads[info.Size] = cts;
        }

        progress.Report(new ModelDownloadProgress(info.Size, 0, 0, null, 0));
        Exception? lastError = null;

        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

            foreach (var url in urls)
            {
                try
                {
                    Logger.Info($"[ModelManager] 尝试下载 {info.Size}: {url}");
                    await DownloadFromUrlAsync(http, url, path, info.Size, progress, cts.Token);
                    return; // 成功
                }
                catch (OperationCanceledException)
                {
                    TryDelete(path + ".download");
                    throw; // 用户取消，不再换源
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Logger.Warn($"[ModelManager] 源失败 {url}: {ex.Message}，尝试下一个源");
                    TryDelete(path + ".download");
                    // 换源前清零进度
                    progress.Report(new ModelDownloadProgress(info.Size, 0, 0, null, 0));
                }
            }

            throw new InvalidOperationException(
                $"所有下载源均失败。最后错误：{lastError?.Message}", lastError);
        }
        finally
        {
            lock (_sync)
            {
                if (_downloads.TryGetValue(info.Size, out var current) && ReferenceEquals(current, cts))
                    _downloads.Remove(info.Size);
            }
            cts.Dispose();
        }
    }

    private async Task DownloadFromUrlAsync(
        HttpClient http,
        string url,
        string path,
        string size,
        IProgress<ModelDownloadProgress> progress,
        CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;
        long downloaded = 0;
        string temp = path + ".download";
        var sw = Stopwatch.StartNew();
        long lastBytes = 0;
        double lastSeconds = 0;

        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var dest = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                downloaded += read;

                double seconds = sw.Elapsed.TotalSeconds;
                double speed = 0;
                if (seconds - lastSeconds >= 0.3)
                {
                    speed = (downloaded - lastBytes) / (seconds - lastSeconds);
                    lastBytes = downloaded;
                    lastSeconds = seconds;
                }

                double percent = total.HasValue && total.Value > 0
                    ? Math.Clamp((double)downloaded / total.Value * 100, 0, 100)
                    : 0;
                progress.Report(new ModelDownloadProgress(size, percent, downloaded, total, speed));
            }
        }

        File.Move(temp, path, true);
        sw.Stop();
        double avgSpeed = sw.Elapsed.TotalSeconds > 0 ? downloaded / sw.Elapsed.TotalSeconds : 0;
        progress.Report(new ModelDownloadProgress(size, 100, downloaded, total, avgSpeed));
        Logger.Info($"[ModelManager] 下载完成 {size}: {downloaded / 1024 / 1024} MB");
    }

    public void CancelDownload(string size)
    {
        lock (_sync)
        {
            if (_downloads.TryGetValue(size, out var cts)) cts.Cancel();
        }
    }

    public void DeleteModel(string size)
    {
        string path = GetModelPath(size);
        TryDelete(path);
        TryDelete(path + ".download");
        Logger.Info($"[ModelManager] 已删除模型 {size}");
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
