using System.IO;
using System.Net.Http;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using Whisper.net;
using WPF_MES.Shared;

namespace EchoPilot.Services.Speech;

/// <summary>
/// 基于 Whisper.net 的本地语音识别。首次使用时下载 ggml 模型到 cache/models。
/// </summary>
public sealed class WhisperTranscriber : ITranscriber
{
    private readonly WhisperConfig _config;
    private readonly string _modelDir;
    private WhisperFactory? _factory;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public bool IsReady => _factory is not null;

    public WhisperTranscriber(WhisperConfig config)
    {
        _config = config;
        _modelDir = AppPaths.CacheDir;
        Directory.CreateDirectory(_modelDir);
    }

    public async Task EnsureReadyAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_factory is not null) return;
        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (_factory is not null) return;
            // 不再自动下载：模型由用户在设置面板主动选择并下载。
            string modelPath = ResolveModelPath();
            var options = WhisperFactoryOptions.Default;
            options.UseGpu = false; // 优先稳定；CPU 对 small 模型足够
            _factory = WhisperFactory.FromPath(modelPath, options);
            Logger.Info($"[Whisper] 模型加载完成: {modelPath}");
        }
        finally
        {
            _initLock.Release();
        }
    }

    private string ResolveModelPath()
    {
        if (!string.IsNullOrWhiteSpace(_config.ModelPath) && File.Exists(_config.ModelPath))
            return _config.ModelPath;

        var info = WhisperModelInfo.Get(_config.ModelSize);
        string path = Path.Combine(_modelDir, info.FileName);
        if (!File.Exists(path) || new FileInfo(path).Length <= 1024 * 1024)
            throw new InvalidOperationException(
                $"尚未下载 Whisper {info.Size} 模型。请在设置面板的「语音识别模型」区域选择版本并下载。");

        return path;
    }

    public async Task<string> TranscribeAsync(byte[] pcm16kMono, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(null, cancellationToken);
        if (_factory is null) throw new InvalidOperationException("Whisper 模型未就绪。");

        // PCM byte[] -> float[]（归一化到 -1~1）
        int sampleCount = pcm16kMono.Length / 2;
        var samples = new float[sampleCount];
        for (int i = 0; i < sampleCount; i++)
            samples[i] = BitConverter.ToInt16(pcm16kMono, i * 2) / 32768f;

        using var processor = _factory.CreateBuilder()
            .WithLanguage(NormalizeLanguage(_config.Language))
            .Build();

        var text = new System.Text.StringBuilder();
        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
        {
            if (!string.IsNullOrWhiteSpace(segment.Text))
                text.Append(segment.Text);
        }

        string result = text.ToString().Trim();
        Logger.Info($"[Whisper] 识别结果: {result}");
        return result;
    }

    private static string NormalizeLanguage(string lang)
    {
        if (string.IsNullOrWhiteSpace(lang) || lang.Equals("auto", StringComparison.OrdinalIgnoreCase))
            return "auto";
        return lang.ToLowerInvariant();
    }

    public void Dispose()
    {
        _factory?.Dispose();
        _factory = null;
    }
}
