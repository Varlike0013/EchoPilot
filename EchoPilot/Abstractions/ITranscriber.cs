namespace EchoPilot.Abstractions;

/// <summary>
/// 语音转文字接口。
/// </summary>
public interface ITranscriber : IDisposable
{
    /// <summary>模型是否已就绪（首次下载/加载已完成）。</summary>
    bool IsReady { get; }

    /// <summary>确保模型就绪，必要时下载。进度 0~1。</summary>
    Task EnsureReadyAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>识别 16kHz/16bit/mono PCM，返回文字。</summary>
    Task<string> TranscribeAsync(byte[] pcm16kMono, CancellationToken cancellationToken = default);
}
