namespace EchoPilot.Models;

/// <summary>
/// 可选下载的 Whisper 模型元信息。
/// </summary>
public sealed class WhisperModelInfo
{
    public string Size { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int ApproxSizeMb { get; init; }

    public string DisplayName => $"{Size}  ({Description}, ~{ApproxSizeMb} MB)";

    // 自定义 ComboBox 模板的 SelectionBoxItem 不应用 DisplayMemberPath，
    // 退化为 ToString()，因此这里返回显示名，保证选中框与下拉列表一致显示中文。
    public override string ToString() => DisplayName;

    public static IReadOnlyList<WhisperModelInfo> All { get; } = new[]
    {
        new WhisperModelInfo { Size = "tiny",     FileName = "ggml-tiny.bin",      Description = "最快、精度最低", ApproxSizeMb = 75 },
        new WhisperModelInfo { Size = "base",     FileName = "ggml-base.bin",      Description = "较快、精度一般", ApproxSizeMb = 142 },
        new WhisperModelInfo { Size = "small",    FileName = "ggml-small.bin",     Description = "速度与精度均衡", ApproxSizeMb = 466 },
        new WhisperModelInfo { Size = "medium",   FileName = "ggml-medium.bin",    Description = "精度高、较慢",   ApproxSizeMb = 1500 },
        new WhisperModelInfo { Size = "large-v3", FileName = "ggml-large-v3.bin",  Description = "精度最高、最慢", ApproxSizeMb = 3100 },
    };

    public static WhisperModelInfo Get(string size)
        => All.FirstOrDefault(m => m.Size.Equals(size, StringComparison.OrdinalIgnoreCase)) ?? All[2];
}

/// <summary>
/// 下载进度快照（含速度）。
/// </summary>
public sealed record ModelDownloadProgress(
    string Size,
    double Percent,
    long DownloadedBytes,
    long? TotalBytes,
    double SpeedBytesPerSecond);
