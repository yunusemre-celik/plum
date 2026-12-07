using System.Text.Json;
using System.Text.Json.Serialization;
using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;
using Microsoft.Win32;

namespace LiteWall.Core.Services;

public sealed class WindowsStartupRegistry : IStartupRegistry
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsEnabled(string appName)
    {
        if (string.IsNullOrWhiteSpace(appName))
        {
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(appName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public void SetEnabled(string appName, bool enabled, string exePath)
    {
        if (string.IsNullOrWhiteSpace(appName))
        {
            throw new ArgumentException("Application name cannot be empty.", nameof(appName));
        }

        if (enabled)
        {
            if (string.IsNullOrWhiteSpace(exePath))
            {
                throw new ArgumentException("Executable path cannot be empty when enabling startup.", nameof(exePath));
            }

            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            var quotedPath = exePath.StartsWith('"') && exePath.EndsWith('"')
                ? exePath
                : $"\"{exePath}\"";
            key?.SetValue(appName, quotedPath, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(appName, throwOnMissingValue: false);
        }
    }
}

public sealed class ConfigService : IConfigService
{
    public const string AppName = "LiteWall";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _configFilePath;
    private readonly IStartupRegistry _startupRegistry;

    public ConfigService()
        : this(GetDefaultConfigPath(), null)
    {
    }

    public ConfigService(string configFilePath, IStartupRegistry? startupRegistry = null)
    {
        if (string.IsNullOrWhiteSpace(configFilePath))
        {
            throw new ArgumentException("Config file path cannot be empty.", nameof(configFilePath));
        }

        _configFilePath = configFilePath;
        _startupRegistry = startupRegistry ?? new WindowsStartupRegistry();
    }

    public static string GetDefaultConfigPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, AppName, "config.json");
    }

    public AppConfig Load()
    {
        if (!File.Exists(_configFilePath))
        {
            return new AppConfig();
        }

        try
        {
            var json = File.ReadAllText(_configFilePath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
            if (config is null)
            {
                return new AppConfig();
            }

            config.AutoPause ??= new AutoPauseConfig();
            config.Monitors ??= new Dictionary<string, MonitorAssignment>();
            return config;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppConfig();
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var directory = Path.GetDirectoryName(_configFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _configFilePath + ".tmp";
        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _configFilePath, overwrite: true);
    }

    public bool GetStartWithWindows() => _startupRegistry.IsEnabled(AppName);

    public void SetStartWithWindows(bool enabled, string exePath) =>
        _startupRegistry.SetEnabled(AppName, enabled, exePath);
}
