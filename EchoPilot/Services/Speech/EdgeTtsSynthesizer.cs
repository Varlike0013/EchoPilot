#pragma warning disable CS0618
using System.IO;
using EdgeTTS;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using NAudio.Wave;
using WPF_MES.Shared;

namespace EchoPilot.Services.Speech;

/// <summary>
/// 用 Edge TTS 合成语音到临时 mp3，再用 NAudio 播放。
/// </summary>
public sealed class EdgeTtsSynthesizer : ISynthesizer
{
    private readonly TtsConfig _config;
    private WasapiOut? _player;
    private MediaFoundationReader? _reader;
    private CancellationTokenSource? _playCts;

    public bool IsPlaying { get; private set; }

    public EdgeTtsSynthesizer(TtsConfig config)
    {
        _config = config;
    }

    public async Task SpeakAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        Stop(); // 先停掉上一次播放
        _playCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            string mp3Path = Path.Combine(Path.GetTempPath(), $"echopilot_tts_{Guid.NewGuid():N}.mp3");
            Logger.Info($"[TTS] 合成中 voice={_config.Voice} textLen={text.Length}");

            var communicator = new Communicate(
                text: text,
                voice: _config.Voice,
                rate: _config.Rate,
                volume: _config.Volume,
                pitch: "+0Hz",
                proxy: string.Empty);
            await communicator.Save(mp3Path, _playCts.Token);

            if (!File.Exists(mp3Path) || new FileInfo(mp3Path).Length == 0)
                throw new InvalidOperationException("TTS 未生成有效的音频文件。");

            await PlayMp3Async(mp3Path, _playCts.Token);

            TryDelete(mp3Path);
        }
        catch (OperationCanceledException)
        {
            Logger.Info("[TTS] 播放已取消");
            throw;
        }
        catch (Exception ex)
        {
            Logger.Error($"[TTS] 合成/播放失败: {ex.Message}");
            throw;
        }
        finally
        {
            IsPlaying = false;
        }
    }

    private Task PlayMp3Async(string path, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _reader = new MediaFoundationReader(path);
        _player = new WasapiOut();
        _player.Init(_reader);
        _player.PlaybackStopped += (_, args) =>
        {
            IsPlaying = false;
            if (args.Exception is not null)
                tcs.TrySetException(args.Exception);
            else
                tcs.TrySetResult();
        };

        cancellationToken.Register(() =>
        {
            try { _player?.Stop(); } catch { }
        });

        IsPlaying = true;
        Logger.Info("[TTS] 开始播放");
        _player.Play();
        return tcs.Task;
    }

    public void Stop()
    {
        try { _player?.Stop(); } catch { }
        _player?.Dispose();
        _player = null;
        _reader?.Dispose();
        _reader = null;
        _playCts?.Cancel();
        _playCts?.Dispose();
        _playCts = null;
        IsPlaying = false;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    public void Dispose() => Stop();
}
