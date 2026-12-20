using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using EchoPilot.Services;
using WPF_MES.Shared;

namespace EchoPilot.ViewModels;

/// <summary>
/// 悬浮窗主 ViewModel：状态、识别文字、回答文字、开关按钮。
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly AssistantOrchestrator _orchestrator;
    private readonly ConfigService _config;
    private readonly Action _openSettings;
    private readonly Action _exitApp;

    [ObservableProperty] private string _stateText = AppStateText.ToText(AppState.Idle);
    [ObservableProperty] private string _recognizedText = string.Empty;
    [ObservableProperty] private string _answerText = string.Empty;
    [ObservableProperty] private string _statusText = "就绪";
    [ObservableProperty] private string _sourceText = "扬声器";
    [ObservableProperty] private string _toggleButtonText = "开始聆听";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private double _opacity;

    public ObservableCollection<string> History { get; } = new();

    public MainViewModel(
        AssistantOrchestrator orchestrator,
        ConfigService config,
        Action openSettings,
        Action exitApp)
    {
        _orchestrator = orchestrator;
        _config = config;
        _openSettings = openSettings;
        _exitApp = exitApp;

        _opacity = config.Current.General.WindowOpacity;
        UpdateSourceText(config.Current.Capture.Source);

        _orchestrator.StateChanged += OnStateChanged;
        _orchestrator.RecognizedText += OnRecognized;
        _orchestrator.AnswerText += OnAnswer;
        _orchestrator.ErrorOccurred += OnError;
        _orchestrator.SourceChanged += OnSourceChanged;
    }

    private void OnStateChanged(AppState state)
    {
        StateText = AppStateText.ToText(state);
        StatusText = state switch
        {
            AppState.Idle => "就绪",
            AppState.Capturing => "正在聆听，再按一次结束",
            AppState.Transcribing => "正在识别语音…",
            AppState.Thinking => "AI 正在思考…",
            AppState.Playing => "正在朗读回答…",
            AppState.Error => "发生错误",
            _ => "就绪",
        };
        ToggleButtonText = state == AppState.Capturing ? "停止并处理" : "开始聆听";
        IsBusy = state is AppState.Transcribing or AppState.Thinking or AppState.Playing;
    }

    private void OnRecognized(string text)
    {
        RecognizedText = text;
        History.Add("你：" + text);
    }

    private void OnAnswer(string text)
    {
        AnswerText = text;
        History.Add("AI：" + text);
        if (History.Count > 40) History.RemoveAt(0);
    }

    private void OnError(string message)
    {
        StatusText = message;
        Logger.Warn("[UI] " + message);
    }

    private void OnSourceChanged(CaptureSource source) => UpdateSourceText(source);

    private void UpdateSourceText(CaptureSource source)
        => SourceText = source == CaptureSource.Loopback ? "扬声器" : "麦克风";

    [RelayCommand]
    private void Toggle() => _orchestrator.Toggle();

    [RelayCommand]
    private void OpenSettings() => _openSettings();

    [RelayCommand]
    private void Exit() => _exitApp();
}
