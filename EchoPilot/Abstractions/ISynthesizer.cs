namespace EchoPilot.Abstractions;

/// <summary>
/// 文字转语音并播放的接口。
/// </summary>
public interface ISynthesizer : IDisposable
{
    /// <summary>合成并播放，等待播放完成。</summary>
    Task SpeakAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>立即停止当前播放。</summary>
    void Stop();

    /// <summary>是否正在播放。</summary>
    bool IsPlaying { get; }
}
