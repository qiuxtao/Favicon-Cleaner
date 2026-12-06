using System.Globalization;
using System.Text;

namespace FaviconCleaner;

internal sealed class DomainTarget
{
    private readonly string? _unicodeKeyword;

    private DomainTarget(string searchText, bool exact)
    {
        SearchText = searchText;
        Exact = exact;
        if (!exact && !Ascii.IsValid(searchText))
        {
            _unicodeKeyword = searchText.Replace('。', '.').Replace('．', '.').Replace('｡', '.').Normalize();
        }
    }

    internal string SearchText { get; }

    internal bool Exact { get; }

    internal static DomainTarget Parse(string input, bool exact)
    {
        input = input.Trim();
        if (!exact)
        {
            if (input.Length == 0)
            {
                throw new FormatException("请输入网页网址中的关键字。");
            }

            try
            {
                return new DomainTarget(input, exact);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException("关键字包含无效字符。", exception);
            }
        }

        string candidate = input.Contains("://", StringComparison.Ordinal) ? input : "https://" + input;
        if (input.Contains('\\') || !Uri.TryCreate(candidate, UriKind.Absolute, out var url) ||
            !string.IsNullOrEmpty(url.UserInfo) || GetHost(url) is not { } host ||
            (url.HostNameType == UriHostNameType.Dns && !IsDnsName(host)))
        {
            throw new FormatException("请输入有效域名或 HTTP(S) 网址，例如 example.com。");
        }

        return new DomainTarget(host, exact);
    }

    internal bool Matches(string pageUrl)
    {
        if (Exact)
        {
            return Uri.TryCreate(pageUrl, UriKind.Absolute, out var parsed) &&
                string.Equals(GetHost(parsed), SearchText, StringComparison.OrdinalIgnoreCase);
        }

        return ContainsKeyword(pageUrl);
    }

    private bool ContainsKeyword(string url)
    {
        if (url.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (_unicodeKeyword is null || !url.Contains("xn--", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var parsed) || GetHost(parsed) is not { } host)
        {
            return false;
        }

        try
        {
            return new IdnMapping().GetUnicode(host).Contains(_unicodeKeyword, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string? GetHost(Uri url)
    {
        if (url.Scheme is not ("http" or "https") ||
            url.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return null;
        }

        try
        {
            return url.IdnHost.TrimEnd('.');
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private static bool IsDnsName(string host)
    {
        return host.Length <= 253 && host.Split('.').All(label =>
            label.Length is > 0 and <= 63 &&
            char.IsAsciiLetterOrDigit(label[0]) && char.IsAsciiLetterOrDigit(label[^1]) &&
            label.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'));
    }
}
