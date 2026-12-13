namespace GlassMonitor.Core.Providers;

/// <summary>Provider 初始化后的状态快照，供 UI 显示“数据源是否可用”。</summary>
public sealed record ProviderState(string Name, bool IsAvailable, string? Error);
