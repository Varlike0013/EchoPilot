using System.Windows;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using EchoPilot.Services;
using EchoPilot.Services.Speech;
using EchoPilot.ViewModels;
using EchoPilot.Views;
using WPF_MES.Shared;
using WPF_MES.Shared.Themes;

namespace EchoPilot;

public partial class App : System.Windows.Application
{
    private ConfigService _config = null!;
    private HotkeyService _hotkeys = null!;
    private AssistantOrchestrator _orchestrator = null!;
    private WhisperModelManager _modelManager = null!;
    private TrayService _tray = null!;
    private MainViewModel _mainVm = null!;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Logger.Init(Environment.GetCommandLineArgs());
        SharedThemeResources.ApplyToApplication();

        _config = new ConfigService();
        _hotkeys = new HotkeyService();
        _modelManager = new WhisperModelManager();

        IAiClient ai = new EchoPilot.Services.AI.OpenAiCompatibleClient(_config.Current.Ai);
        ISynthesizer synth = new EdgeTtsSynthesizer(_config.Current.Tts);
        _orchestrator = new AssistantOrchestrator(
            _config,
            ai,
            synth,
            source => source == CaptureSource.Loopback
                ? new Services.Audio.LoopbackCapture(_config.Current.Capture.LoopbackDeviceIndex)
                : new Services.Audio.MicrophoneCapture(_config.Current.Capture.MicrophoneDeviceIndex),
            size => _modelManager.IsDownloaded(size));
        _orchestrator.ModelMissing += OnModelMissing;

        _mainVm = new MainViewModel(_orchestrator, _config, OpenSettings, ExitApp);

        _mainWindow = new MainWindow { DataContext = _mainVm };
        MainWindow = _mainWindow;
        _mainWindow.Show();

        _tray = new TrayService();
        _tray.Initialize(_mainWindow, ToggleCapture, SwitchSource, OpenSettings, ExitApp);

        var hwnd = new System.Windows.Interop.WindowInteropHelper(_mainWindow).Handle;
        _hotkeys.Initialize(hwnd);
        _hotkeys.ToggleCaptureRequested += ToggleCapture;
        _hotkeys.SwitchSourceRequested += SwitchSource;
        try
        {
            _hotkeys.RegisterDefaults(_config.Current.Hotkeys.ToggleCapture, _config.Current.Hotkeys.SwitchSource);
        }
        catch (Exception ex)
        {
            Logger.Error("[App] 热键注册失败: " + ex.Message);
            _mainVm.StatusText = "热键注册失败，请在设置中修改";
        }

        if (_config.Current.General.AutoStart)
            AutoStartHelper.Enable();
        // 模型不再自动下载，由用户在设置面板主动选择版本并下载。
    }

    private void OnModelMissing(string size)
    {
        Dispatcher.Invoke(() =>
        {
            var result = ThemedMessageBox.Show(
                $"尚未下载语音识别模型「{size}」，无法开始聆听。\n\n是否现在打开设置面板下载模型？",
                "模型未就绪",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
                OpenSettings();
        });
    }

    private void ToggleCapture() => Dispatcher.Invoke(() => _orchestrator.Toggle());

    private void SwitchSource() => Dispatcher.Invoke(() => _orchestrator.SwitchSource());

    private void OpenSettings()
    {
        var vm = new SettingsViewModel(_config, _hotkeys, _modelManager, () =>
            Dispatcher.Invoke(() => _mainVm.Opacity = _config.Current.General.WindowOpacity));
        var window = new SettingsWindow { DataContext = vm, Owner = _mainWindow };
        window.Show();
    }

    private void ExitApp()
    {
        _tray?.Dispose();
        _hotkeys?.Dispose();
        _orchestrator?.Dispose();
        Logger.Shutdown();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _tray?.Dispose();
            _hotkeys?.Dispose();
            _orchestrator?.Dispose();
            Logger.Shutdown();
        }
        catch { }
        base.OnExit(e);
    }
}
