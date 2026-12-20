namespace EchoPilot.Abstractions;

/// <summary>
/// 音频捕获来源。
/// </summary>
public enum CaptureSource
{
    Microphone,
    Loopback,
}

/// <summary>
/// 统一的音频捕获接口。任一时刻只有一个实现在工作，绝不混音。
/// 输出统一为 16kHz / 16bit / 单声道 PCM。
/// </summary>
public interface IAudioCapture : IDisposable
{
    CaptureSource Source { get; }

    /// <summary>捕获到的 PCM 数据（16kHz/16bit/mono）。</summary>
    event EventHandler<byte[]>? DataCaptured;

    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>停止捕获，返回本次累积的 PCM 数据。</summary>
    byte[] Stop();
}
