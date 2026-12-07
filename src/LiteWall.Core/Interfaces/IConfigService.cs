using LiteWall.Core.Models;

namespace LiteWall.Core.Interfaces;

public interface IStartupRegistry
{
    bool IsEnabled(string appName);
    void SetEnabled(string appName, bool enabled, string exePath);
}

public interface IConfigService
{
    AppConfig Load();
    void Save(AppConfig config);
    bool GetStartWithWindows();
    void SetStartWithWindows(bool enabled, string exePath);
}
