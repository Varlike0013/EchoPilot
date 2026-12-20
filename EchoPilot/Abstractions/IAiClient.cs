namespace EchoPilot.Abstractions;

/// <summary>
/// OpenAI 兼容的 AI 客户端接口。
/// </summary>
public interface IAiClient
{
    /// <summary>调用模型，返回完整回答文本。</summary>
    Task<string> AskAsync(string systemPrompt, string userText, CancellationToken cancellationToken = default);
}
