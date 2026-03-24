using System.Windows;

namespace ClaudeCodeUI.Services;

public static class LocalizationService
{
    private static readonly Uri KoUri = new("pack://application:,,,/Resources/Strings.ko.xaml");
    private static readonly Uri EnUri = new("pack://application:,,,/Resources/Strings.en.xaml");

    /// <summary>앱 시작 시 또는 설정 저장 후 호출 — 언어 리소스 딕셔너리를 교체한다.</summary>
    public static void Apply(string language)
    {
        var target = language == "en" ? EnUri : KoUri;

        var merged = Application.Current.Resources.MergedDictionaries;

        // 기존 언어 딕셔너리 제거
        var old = merged.FirstOrDefault(d => d.Source == KoUri || d.Source == EnUri);
        if (old != null) merged.Remove(old);

        // 새 언어 딕셔너리 추가
        merged.Add(new ResourceDictionary { Source = target });
    }

    /// <summary>코드비하인드에서 현재 언어의 문자열을 가져온다.</summary>
    public static string Get(string key)
        => Application.Current.TryFindResource(key) as string ?? key;
}
