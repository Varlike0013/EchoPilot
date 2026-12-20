using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using EchoPilot.Services;
using EchoPilot.Services.Speech;
using WPF_MES.Shared;

namespace EchoPilot.ViewModels;

/// <summary>
/// 设置面板 ViewModel。编辑配置副本，保存时校验热键并写回；管理 Whisper 模型下载。
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly ConfigService _config;
    private readonly HotkeyService _hotkeys;
    private readonly WhisperModelManager _modelManager;
    private readonly Action _onSaved;

    [ObservableProperty] private string _toggleHotkey = string.Empty;
    [ObservableProperty] private string _switchSourceHotkey = string.Empty;
    [ObservableProperty] private bool _isLoopback;
    [ObservableProperty] private string _modelSize = string.Empty;
    [ObservableProperty] private string _language = string.Empty;
    [ObservableProperty] private string _baseUrl = string.Empty;
    [ObservableProperty] private string _apiKey = string.Empty;
    [ObservableProperty] private string _model = string.Empty;
    [ObservableProperty] private string _systemPrompt = string.Empty;
    [ObservableProperty] private int _timeoutSeconds;
    [ObservableProperty] private string _voice = string.Empty;
    [ObservableProperty] private string _rate = string.Empty;
    [ObservableProperty] private string _volume = string.Empty;
    [ObservableProperty] private bool _autoStart;
    [ObservableProperty] private double _opacity;
    [ObservableProperty] private string _message = string.Empty;

    // ---- 模型下载 ----
    public ObservableCollection<WhisperModelInfo> Models { get; } =
        new(WhisperModelInfo.All);
    public ObservableCollection<ModelDownloadSource> DownloadSources { get; } =
        new(WhisperModelManager.Sources);

    // 用 SelectedItem 绑定对象，避免 SelectedValue 把 KEY 显示到下拉框
    [ObservableProperty] private WhisperModelInfo? _selectedModel;
    [ObservableProperty] private ModelDownloadSource? _selectedDownloadSource;
    [ObservableProperty] private string _customDownloadUrl = string.Empty;
    [ObservableProperty] private bool _isCustomSourceVisible;

    [ObservableProperty] private bool _isCurrentModelDownloaded;
    [ObservableProperty] private string _currentModelSizeText = string.Empty;
    [ObservableProperty] private double _downloadPercent;
    [ObservableProperty] private string _downloadSpeedText = string.Empty;
    [ObservableProperty] private string _downloadProgressText = string.Empty;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private bool _canDownload = true;

    private CancellationTokenSource? _downloadCts;

    public SettingsViewModel(
        ConfigService config,
        HotkeyService hotkeys,
        WhisperModelManager modelManager,
        Action onSaved)
    {
        _config = config;
        _hotkeys = hotkeys;
        _modelManager = modelManager;
        _onSaved = onSaved;

        var c = config.Current;
        ToggleHotkey = c.Hotkeys.ToggleCapture;
        SwitchSourceHotkey = c.Hotkeys.SwitchSource;
        IsLoopback = c.Capture.Source == CaptureSource.Loopback;
        ModelSize = c.Whisper.ModelSize;
        Language = c.Whisper.Language;
        BaseUrl = c.Ai.BaseUrl;
        ApiKey = c.Ai.ApiKey;
        Model = c.Ai.Model;
        SystemPrompt = c.Ai.SystemPrompt;
        TimeoutSeconds = c.Ai.TimeoutSeconds;
        Voice = c.Tts.Voice;
        Rate = c.Tts.Rate;
        Volume = c.Tts.Volume;
        AutoStart = c.General.AutoStart;
        Opacity = c.General.WindowOpacity;

        SelectedModel = WhisperModelInfo.Get(ModelSize);
        SelectedDownloadSource = DownloadSources.FirstOrDefault(s =>
            s.Key.Equals(c.Whisper.DownloadSource, StringComparison.OrdinalIgnoreCase))
            ?? DownloadSources[0];
        CustomDownloadUrl = c.Whisper.CustomDownloadUrl;

        RefreshModelState();
    }

    // 选中模型对象变化时同步 ModelSize 字符串
    partial void OnSelectedModelChanged(WhisperModelInfo? value)
    {
        if (value is null) return;
        ModelSize = value.Size;
    }

    partial void OnSelectedDownloadSourceChanged(ModelDownloadSource? value)
    {
        IsCustomSourceVisible = value?.Key.Equals("custom", StringComparison.OrdinalIgnoreCase) == true;
    }

    partial void OnModelSizeChanged(string value) => RefreshModelState();

    private void RefreshModelState()
    {
        string size = WhisperModelInfo.Get(ModelSize).Size;
        IsCurrentModelDownloaded = _modelManager.IsDownloaded(size);
        CurrentModelSizeText = IsCurrentModelDownloaded
            ? FormatSize(_modelManager.GetModelBytes(size)) + " 已下载"
            : "未下载";
        DownloadPercent = 0;
        DownloadProgressText = string.Empty;
        DownloadSpeedText = string.Empty;
    }

    [RelayCommand]
    private void Save()
    {
        if (!HotkeyService.TryParse(ToggleHotkey, out _, out _) ||
            !HotkeyService.TryParse(SwitchSourceHotkey, out _, out _))
        {
            Message = "热键格式无效，请使用如 Ctrl+Alt+Space 的格式。";
            return;
        }
        if (string.Equals(ToggleHotkey, SwitchSourceHotkey, StringComparison.OrdinalIgnoreCase))
        {
            Message = "两个热键不能相同。";
            return;
        }

        if (!_hotkeys.ReRegister(ToggleHotkey, SwitchSourceHotkey, out var error))
        {
            Message = "热键注册失败：" + error;
            return;
        }

        var c = _config.Current;
        c.Hotkeys.ToggleCapture = ToggleHotkey;
        c.Hotkeys.SwitchSource = SwitchSourceHotkey;
        c.Capture.Source = IsLoopback ? CaptureSource.Loopback : CaptureSource.Microphone;
        c.Whisper.ModelSize = WhisperModelInfo.Get(ModelSize).Size;
        c.Whisper.Language = Language.Trim().ToLowerInvariant();
        c.Whisper.DownloadSource = SelectedDownloadSource?.Key ?? "hf-mirror";
        c.Whisper.CustomDownloadUrl = CustomDownloadUrl.Trim();
        c.Ai.BaseUrl = BaseUrl.Trim();
        c.Ai.ApiKey = ApiKey.Trim();
        c.Ai.Model = Model.Trim();
        c.Ai.SystemPrompt = SystemPrompt;
        c.Ai.TimeoutSeconds = TimeoutSeconds;
        c.Tts.Voice = Voice.Trim();
        c.Tts.Rate = Rate.Trim();
        c.Tts.Volume = Volume.Trim();
        c.General.AutoStart = AutoStart;
        c.General.WindowOpacity = Opacity;
        _config.Save();

        if (AutoStart) AutoStartHelper.Enable(); else AutoStartHelper.Disable();

        Logger.Info("[Settings] 配置已保存");
        Message = "已保存";
        _onSaved();
    }

    [RelayCommand]
    private async Task DownloadModelAsync()
    {
        string size = WhisperModelInfo.Get(ModelSize).Size;
        if (_modelManager.IsDownloading(size)) return;

        _downloadCts = new CancellationTokenSource();
        IsDownloading = true;
        CanDownload = false;
        Message = "正在下载 " + size + " 模型…";

        // Progress<T> 在 UI 线程构造，回调自动回到 UI 线程
        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            DownloadPercent = p.Percent;
            DownloadSpeedText = p.SpeedBytesPerSecond > 0
                ? FormatSpeed(p.SpeedBytesPerSecond)
                : "计算中…";
            DownloadProgressText = p.TotalBytes.HasValue && p.TotalBytes.Value > 0
                ? $"{FormatSize(p.DownloadedBytes)} / {FormatSize(p.TotalBytes.Value)}"
                : FormatSize(p.DownloadedBytes);
        });

        try
        {
            string sourceKey = SelectedDownloadSource?.Key ?? "hf-mirror";
            await _modelManager.DownloadAsync(size, sourceKey, CustomDownloadUrl, progress, _downloadCts.Token);
            Message = size + " 模型下载完成";
            RefreshModelState();
        }
        catch (OperationCanceledException)
        {
            Message = "下载已取消";
            RefreshModelState();
        }
        catch (Exception ex)
        {
            Message = "下载失败：" + ex.Message;
            RefreshModelState();
        }
        finally
        {
            IsDownloading = false;
            CanDownload = true;
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    [RelayCommand]
    private void CancelDownload()
    {
        string size = WhisperModelInfo.Get(ModelSize).Size;
        _modelManager.CancelDownload(size);
        _downloadCts?.Cancel();
        Message = "正在取消下载…";
    }

    [RelayCommand]
    private void DeleteModel()
    {
        string size = WhisperModelInfo.Get(ModelSize).Size;
        if (_modelManager.IsDownloading(size))
        {
            Message = "请先取消下载再删除";
            return;
        }
        _modelManager.DeleteModel(size);
        Message = size + " 模型已删除";
        RefreshModelState();
    }

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024 / 1024).ToString("F2") + " GB";
        if (bytes >= 1024L * 1024) return (bytes / 1024.0 / 1024).ToString("F1") + " MB";
        return (bytes / 1024.0).ToString("F0") + " KB";
    }

    private static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond >= 1024L * 1024) return (bytesPerSecond / 1024.0 / 1024).ToString("F1") + " MB/s";
        if (bytesPerSecond >= 1024) return (bytesPerSecond / 1024.0).ToString("F0") + " KB/s";
        return bytesPerSecond.ToString("F0") + " B/s";
    }
}
