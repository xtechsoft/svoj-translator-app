using System.ComponentModel;
using System.Text.RegularExpressions;

namespace I18nTranslator.Models;

public enum RowStatus
{
    Missing,        // hedef dosyada hiç yoktu
    SameAsEnglish,  // hedef metin İngilizce ile birebir aynı (henüz gerçek çeviri değil olabilir)
    Translated,     // hedef metin dolu ve İngilizce'den farklı
}

public sealed class TranslationRow : INotifyPropertyChanged
{
    private static readonly Regex PlaceholderPattern = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    public string KeyPath { get; }
    public string EnglishValue { get; }

    private string _targetValue;
    public string TargetValue
    {
        get => _targetValue;
        set
        {
            if (_targetValue == value) return;
            _targetValue = value;
            OnPropertyChanged(nameof(TargetValue));
            RecomputeStatus();
        }
    }

    private readonly bool _existedInTarget;

    public RowStatus Status { get; private set; }
    public string MissingPlaceholders { get; private set; } = string.Empty;
    public bool HasPlaceholderWarning => MissingPlaceholders.Length > 0;

    public TranslationRow(string keyPath, string englishValue, string initialTargetValue, bool existedInTarget)
    {
        KeyPath = keyPath;
        EnglishValue = englishValue;
        _existedInTarget = existedInTarget;
        _targetValue = initialTargetValue;
        RecomputeStatus();
    }

    private void RecomputeStatus()
    {
        if (!_existedInTarget && string.IsNullOrEmpty(_targetValue))
            Status = RowStatus.Missing;
        else if (_targetValue == EnglishValue)
            Status = RowStatus.SameAsEnglish;
        else if (string.IsNullOrEmpty(_targetValue))
            Status = RowStatus.Missing;
        else
            Status = RowStatus.Translated;

        var englishTokens = PlaceholderPattern.Matches(EnglishValue).Select(m => m.Groups[1].Value).ToHashSet();
        if (englishTokens.Count > 0 && !string.IsNullOrEmpty(_targetValue))
        {
            var targetTokens = PlaceholderPattern.Matches(_targetValue).Select(m => m.Groups[1].Value).ToHashSet();
            var missing = englishTokens.Except(targetTokens).ToList();
            MissingPlaceholders = missing.Count > 0 ? string.Join(", ", missing) : string.Empty;
        }
        else
        {
            MissingPlaceholders = string.Empty;
        }

        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(MissingPlaceholders));
        OnPropertyChanged(nameof(HasPlaceholderWarning));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
