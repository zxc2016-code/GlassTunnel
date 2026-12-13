using GlassMonitor.Core.Metrics;

namespace GlassMonitor.App.ViewModels;

/// <summary>传感器矩阵里的一行，UI 只绑定这个轻量对象。</summary>
public sealed class SensorRowViewModel : ObservableObject
{
    private string _valueText = "--";
    private string _sourceText = "暂无数据";
    private bool _isAvailable;

    public SensorRowViewModel(MetricKind kind, string name)
    {
        Kind = kind;
        Name = name;
    }

    public MetricKind Kind { get; }

    public string Name { get; }

    public string ValueText
    {
        get => _valueText;
        private set => SetProperty(ref _valueText, value);
    }

    public string SourceText
    {
        get => _sourceText;
        private set => SetProperty(ref _sourceText, value);
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        private set => SetProperty(ref _isAvailable, value);
    }

    public void Update(string valueText, string sourceText)
    {
        ValueText = valueText;
        SourceText = sourceText;
        IsAvailable = valueText != "--";
    }
}
