using EchoPilot.Abstractions;

namespace EchoPilot.Models;

/// <summary>
/// 应用全部配置，序列化到 config/app.json。
/// 默认值即开箱即用的合理约定。
/// </summary>
public class AppConfig
{
    public HotkeyConfig Hotkeys { get; set; } = new();

    public CaptureConfig Capture { get; set; } = new();

    public WhisperConfig Whisper { get; set; } = new();

    public AiConfig Ai { get; set; } = new();

    public TtsConfig Tts { get; set; } = new();

    public GeneralConfig General { get; set; } = new();
}

public class HotkeyConfig
{
    /// <summary>开始/停止捕获热键，格式如 "Ctrl+Alt+Space"。</summary>
    public string ToggleCapture { get; set; } = "Ctrl+Alt+Space";

    /// <summary>切换捕获来源热键，格式如 "Ctrl+Alt+M"。</summary>
    public string SwitchSource { get; set; } = "Ctrl+Alt+S";
}

public class CaptureConfig
{
    public CaptureSource Source { get; set; } = CaptureSource.Loopback;

    /// <summary>麦克风设备索引；-1 表示系统默认。</summary>
    public int MicrophoneDeviceIndex { get; set; } = -1;

    /// <summary>扬声器（环回）设备索引；-1 表示系统默认输出。</summary>
    public int LoopbackDeviceIndex { get; set; } = -1;
}

public class WhisperConfig
{
    /// <summary>模型规格：tiny/base/small/medium/large。</summary>
    public string ModelSize { get; set; } = "small";

    /// <summary>识别语言，zh / en / auto。</summary>
    public string Language { get; set; } = "zh";

    /// <summary>模型文件本地路径；为空则用约定目录。</summary>
    public string ModelPath { get; set; } = string.Empty;

    /// <summary>下载源：hf-mirror / huggingface / custom。</summary>
    public string DownloadSource { get; set; } = "hf-mirror";

    /// <summary>自定义下载源模板，用 {file} 占位文件名。</summary>
    public string CustomDownloadUrl { get; set; } = string.Empty;
}

public class AiConfig
{
    /// <summary>OpenAI 兼容端点，如 https://api.deepseek.com/v1 或 http://127.0.0.1:8080/v1。</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>API Key；本地代理可留空。</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>模型名，如 deepseek-chat / hy4 / doubao-xxx / qwen-plus。</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>系统提示词。</summary>
    public string SystemPrompt { get; set; } = "你是一个有帮助的语音助手，请简洁地回答用户的问题。";

    /// <summary>请求超时秒数。</summary>
    public int TimeoutSeconds { get; set; } = 60;
}

public class TtsConfig
{
    /// <summary>Edge TTS 音色，如 zh-CN-XiaoxiaoNeural。</summary>
    public string Voice { get; set; } = "zh-CN-XiaoxiaoNeural";

    /// <summary>语速，如 +0% / +10% / -10%。</summary>
    public string Rate { get; set; } = "+0%";

    /// <summary>音量，如 +0% / +10%。</summary>
    public string Volume { get; set; } = "+0%";
}

public class GeneralConfig
{
    public bool StartMinimized { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public double WindowOpacity { get; set; } = 0.92;
}
