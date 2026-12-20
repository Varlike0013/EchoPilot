using System.IO;
using EchoPilot.Models;
using WPF_MES.Shared;

namespace EchoPilot.Services;

/// <summary>
/// 基于 Shared.JsonConfig&lt;T&gt; 的配置服务。
/// </summary>
public sealed class ConfigService
{
    private readonly JsonConfig<AppConfig> _config;

    public ConfigService()
    {
        _config = new JsonConfig<AppConfig>("app.json");
        // 首次运行：配置文件不存在时立即写入默认配置，方便用户直接编辑/在设置中查看
        if (!File.Exists(_config.FilePath))
        {
            _config.Save();
        }
    }

    public AppConfig Current => _config.Data;

    public string ConfigFilePath => _config.FilePath;

    public void Save() => _config.Save();

    public void Reload() => _config.Load();
}
