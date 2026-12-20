using System.Net.Http;
using System.Text;
using System.Text.Json;
using EchoPilot.Abstractions;
using EchoPilot.Models;
using WPF_MES.Shared;

namespace EchoPilot.Services.AI;

/// <summary>
/// OpenAI 兼容 /v1/chat/completions 客户端。
/// 支持官方 API、DeepSeek、混元、豆包、千问，以及本地代理（如 DSH）。
/// </summary>
public sealed class OpenAiCompatibleClient : IAiClient
{
    private readonly AiConfig _config;
    private readonly HttpClient _http;

    public OpenAiCompatibleClient(AiConfig config)
    {
        _config = config;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(Math.Max(10, config.TimeoutSeconds)),
        };
    }

    public async Task<string> AskAsync(string systemPrompt, string userText, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_config.BaseUrl))
            throw new InvalidOperationException("尚未配置 AI 服务的 Base URL，请在设置面板中填写。");
        if (string.IsNullOrWhiteSpace(_config.Model))
            throw new InvalidOperationException("尚未配置 AI 模型名，请在设置面板中填写。");

        string url = BuildUrl(_config.BaseUrl);
        var payload = new
        {
            model = _config.Model,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userText },
            },
            stream = false,
        };

        string json = JsonSerializer.Serialize(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _config.ApiKey);

        Logger.Info($"[AI] POST {url} model={_config.Model}");
        using var response = await _http.SendAsync(request, cancellationToken);
        string body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            Logger.Error($"[AI] HTTP {(int)response.StatusCode}: {Truncate(body)}");
            throw new HttpRequestException($"AI 服务返回 {(int)response.StatusCode}：{Truncate(body)}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            throw new InvalidOperationException($"AI 响应格式异常：{Truncate(body)}");

        string content = choices[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
        Logger.Info($"[AI] 回答长度 {content.Length}");
        return content.Trim();
    }

    private static string BuildUrl(string baseUrl)
    {
        string trimmed = baseUrl.TrimEnd('/');
        return trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : trimmed + "/chat/completions";
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "…";
}
