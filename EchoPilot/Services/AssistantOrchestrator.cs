using EchoPilot.Abstractions;
using EchoPilot.Models;
using WPF_MES.Shared;

namespace EchoPilot.Services;

/// <summary>
/// 编排状态机：协调 捕获 → 识别 → AI → 合成播放 的完整链路。
/// 双通道开关（热键/UI 按钮）共用同一入口；播放可打断；捕获中切换来源延后生效。
/// </summary>
public sealed class AssistantOrchestrator : IDisposable
{
    private readonly ConfigService _config;
    private readonly IAiClient _ai;
    private readonly ISynthesizer _synth;
    private readonly Func<CaptureSource, IAudioCapture> _captureFactory;
    private readonly Func<string, bool> _isModelDownloaded;
    private readonly SemaphoreSlim _pipelineLock = new(1, 1);

    private IAudioCapture? _capture;
    private CancellationTokenSource? _pipelineCts;
    private bool _pendingSourceSwitch;

    public AppState State { get; private set; } = AppState.Idle;

    public event Action<AppState>? StateChanged;
    public event Action<string>? RecognizedText;
    public event Action<string>? AnswerText;
    public event Action<string>? ErrorOccurred;
    public event Action<CaptureSource>? SourceChanged;
    public event Action<string>? ModelMissing;

    public AssistantOrchestrator(
        ConfigService config,
        IAiClient ai,
        ISynthesizer synth,
        Func<CaptureSource, IAudioCapture> captureFactory,
        Func<string, bool> isModelDownloaded)
    {
        _config = config;
        _ai = ai;
        _synth = synth;
        _captureFactory = captureFactory;
        _isModelDownloaded = isModelDownloaded;
    }

    /// <summary>双通道开关的统一入口：待命→开始捕获；捕获中→停止并处理；其他阶段→打断。</summary>
    public void Toggle()
    {
        switch (State)
        {
            case AppState.Idle:
                _ = StartCaptureAsync();
                break;
            case AppState.Capturing:
                _ = StopCaptureAndProcessAsync();
                break;
            case AppState.Playing:
                InterruptAndReset();
                break;
            case AppState.Transcribing:
            case AppState.Thinking:
                CancelPipeline();
                break;
            default:
                ResetToIdle();
                break;
        }
    }

    /// <summary>切换捕获来源。捕获中忽略，本次结束后生效。</summary>
    public void SwitchSource()
    {
        if (State == AppState.Capturing)
        {
            _pendingSourceSwitch = true;
            RaiseInfo("已请求切换来源，将在本次处理结束后生效");
            return;
        }
        ApplySourceSwitch();
    }

    private void ApplySourceSwitch()
    {
        var next = _config.Current.Capture.Source == CaptureSource.Loopback
            ? CaptureSource.Microphone
            : CaptureSource.Loopback;
        _config.Current.Capture.Source = next;
        _config.Save();
        SourceChanged?.Invoke(next);
        RaiseInfo($"捕获来源已切换为：{(next == CaptureSource.Loopback ? "扬声器" : "麦克风")}");
        Logger.Info($"[Orchestrator] 来源切换为 {next}");
    }

    private async Task StartCaptureAsync()
    {
        if (State != AppState.Idle) return;

        // 模型未下载：不进入捕获流程，弹窗提示用户去设置下载
        string modelSize = _config.Current.Whisper.ModelSize;
        if (!_isModelDownloaded(modelSize))
        {
            Logger.Warn($"[Orchestrator] 模型 {modelSize} 未下载，阻止启动");
            ModelMissing?.Invoke(modelSize);
            return;
        }

        await _pipelineLock.WaitAsync();
        try
        {
            if (State != AppState.Idle) return;
            _pipelineCts = new CancellationTokenSource();
            _capture = _captureFactory(_config.Current.Capture.Source);
            await _capture.StartAsync(_pipelineCts.Token);
            SetState(AppState.Capturing);
        }
        catch (Exception ex)
        {
            Logger.Error($"[Orchestrator] 开始捕获失败: {ex.Message}");
            ErrorOccurred?.Invoke($"开始捕获失败：{ex.Message}");
            ResetToIdle();
        }
        finally
        {
            _pipelineLock.Release();
        }
    }

    private async Task StopCaptureAndProcessAsync()
    {
        if (State != AppState.Capturing) return;
        await _pipelineLock.WaitAsync();
        try
        {
            if (State != AppState.Capturing) return;
            var pcm = _capture?.Stop() ?? Array.Empty<byte>();
            _capture?.Dispose();
            _capture = null;

            if (pcm.Length < 3200) // < 0.1 秒
            {
                ErrorOccurred?.Invoke("录制时间太短，未识别到内容。");
                RestorePendingSource();
                return;
            }

            var ct = _pipelineCts?.Token ?? CancellationToken.None;

            // 1) 识别
            SetState(AppState.Transcribing);
            using var transcriber = new Speech.WhisperTranscriber(_config.Current.Whisper);
            string text = await transcriber.TranscribeAsync(pcm, ct);
            if (string.IsNullOrWhiteSpace(text))
            {
                ErrorOccurred?.Invoke("未识别到语音内容。");
                RestorePendingSource();
                return;
            }
            RecognizedText?.Invoke(text);

            // 2) AI
            SetState(AppState.Thinking);
            string answer = await _ai.AskAsync(_config.Current.Ai.SystemPrompt, text, ct);
            if (string.IsNullOrWhiteSpace(answer))
            {
                ErrorOccurred?.Invoke("AI 未返回内容。");
                RestorePendingSource();
                return;
            }
            AnswerText?.Invoke(answer);

            // 3) 播放
            SetState(AppState.Playing);
            await _synth.SpeakAsync(answer, ct);

            RestorePendingSource();
            ResetToIdle();
        }
        catch (OperationCanceledException)
        {
            Logger.Info("[Orchestrator] 流水线被取消");
            RestorePendingSource();
            ResetToIdle();
        }
        catch (Exception ex)
        {
            Logger.Error($"[Orchestrator] 处理失败: {ex.Message}");
            ErrorOccurred?.Invoke($"处理失败：{ex.Message}");
            RestorePendingSource();
            ResetToIdle();
        }
        finally
        {
            _pipelineLock.Release();
        }
    }

    private void RestorePendingSource()
    {
        if (!_pendingSourceSwitch) return;
        _pendingSourceSwitch = false;
        _ = System.Windows.Application.Current?.Dispatcher.InvokeAsync(ApplySourceSwitch);
    }

    /// <summary>播放期间打断：停止播放并回到待命。</summary>
    public void InterruptAndReset()
    {
        Logger.Info("[Orchestrator] 用户打断");
        CancelPipeline();
        _synth.Stop();
        RestorePendingSource();
        ResetToIdle();
    }

    private void CancelPipeline()
    {
        try
        {
            _pipelineCts?.Cancel();
            if (_capture is not null)
            {
                _capture.Stop();
                _capture.Dispose();
                _capture = null;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"[Orchestrator] Cancel: {ex.Message}");
        }
    }

    private void ResetToIdle()
    {
        _pipelineCts?.Dispose();
        _pipelineCts = null;
        SetState(AppState.Idle);
    }

    private void SetState(AppState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }

    private void RaiseInfo(string message) => ErrorOccurred?.Invoke(message);

    public void Dispose()
    {
        CancelPipeline();
        _synth.Dispose();
        _pipelineCts?.Dispose();
    }
}
