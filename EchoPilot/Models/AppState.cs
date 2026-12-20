namespace EchoPilot.Models;

/// <summary>
/// 助手状态机的状态。
/// </summary>
public enum AppState
{
    Idle,
    Capturing,
    Transcribing,
    Thinking,
    Playing,
    Error,
}

public static class AppStateText
{
    public static string ToText(AppState state) => state switch
    {
        AppState.Idle => "待命",
        AppState.Capturing => "正在聆听…",
        AppState.Transcribing => "正在识别…",
        AppState.Thinking => "正在思考…",
        AppState.Playing => "正在回答…",
        AppState.Error => "出错了",
        _ => "待命",
    };
}
