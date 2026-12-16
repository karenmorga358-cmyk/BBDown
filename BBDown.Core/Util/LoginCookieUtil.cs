namespace BBDown.Core.Util;

/// <summary>
/// 把扫码登录响应组装成 BBDown.data 使用的 <c>k=v;k=v</c> cookie。
/// </summary>
public static class LoginCookieUtil
{
    public static string FromSetCookieHeaders(IEnumerable<string>? setCookieHeaders)
    {
        var cookies = new List<KeyValuePair<string, string>>();
        if (setCookieHeaders == null)
            return "";

        foreach (var header in setCookieHeaders)
        {
            if (string.IsNullOrWhiteSpace(header))
                continue;

            // 只取第一段 name=value。Expires 里的逗号属于属性，不能当成 cookie 分隔符。
            var pair = header.Split(';', 2)[0].Trim();
            var eq = pair.IndexOf('=');
            if (eq <= 0)
                continue;

            var name = pair[..eq].Trim();
            var value = pair[(eq + 1)..].Trim();
            if (name.Length == 0 || value.Length == 0)
                continue;
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                value = value[1..^1];
            if (value.Length == 0)
                continue;

            // 与旧逻辑一致：cookie 值里的英文逗号要转义，否则部分场景会出错。
            value = value.Replace(",", "%2C", StringComparison.Ordinal);
            Upsert(cookies, name, value);
        }

        return Join(cookies);
    }

    public static string FromLegacyLoginUrl(string? loginUrl)
    {
        if (string.IsNullOrEmpty(loginUrl))
            return "";
        var queryIndex = loginUrl.IndexOf('?');
        if (queryIndex < 0 || queryIndex >= loginUrl.Length - 1)
            return "";
        return loginUrl[(queryIndex + 1)..].Replace("&", ";", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
    }

    /// <summary>
    /// poll 的 Set-Cookie 优先；旧接口仍可能把 SESSDATA 放在 url 查询串里。
    /// 两者都没有时，若已提供跨域换票的 Set-Cookie，则与 poll 上的其他 cookie 合并。
    /// 不把 ticket/gourl/first_domain 写进 cookie 文件。
    /// </summary>
    public static string? BuildWebLoginCookie(string? loginUrl, IEnumerable<string>? pollSetCookies, IEnumerable<string>? exchangedSetCookies = null)
    {
        var fromPoll = FromSetCookieHeaders(pollSetCookies);
        if (ContainsCookie(fromPoll, "SESSDATA"))
            return fromPoll;

        var legacy = FromLegacyLoginUrl(loginUrl);
        if (ContainsCookie(legacy, "SESSDATA"))
            return legacy;

        if (exchangedSetCookies != null)
        {
            var exchanged = Merge(fromPoll, FromSetCookieHeaders(exchangedSetCookies));
            if (ContainsCookie(exchanged, "SESSDATA"))
                return exchanged;
        }

        return null;
    }

    public static bool NeedsTicketExchange(string? loginUrl, IEnumerable<string>? pollSetCookies)
    {
        if (BuildWebLoginCookie(loginUrl, pollSetCookies) != null)
            return false;
        if (string.IsNullOrEmpty(loginUrl))
            return false;
        return loginUrl.Contains("ticket=", StringComparison.Ordinal)
            || loginUrl.Contains("crossDomain", StringComparison.OrdinalIgnoreCase);
    }

    public static bool ContainsCookie(string? cookie, string name)
    {
        return GetCookieValue(cookie, name).Length > 0;
    }

    public static string GetCookieValue(string? cookie, string name)
    {
        if (string.IsNullOrEmpty(cookie) || string.IsNullOrEmpty(name))
            return "";

        foreach (var part in cookie.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            if (part[..eq].Trim() == name)
                return part[(eq + 1)..].Trim();
        }

        return "";
    }

    private static string Merge(string baseCookie, string overlay)
    {
        var cookies = ParseCookieString(baseCookie);
        foreach (var pair in ParseCookieString(overlay))
            Upsert(cookies, pair.Key, pair.Value);
        return Join(cookies);
    }

    private static List<KeyValuePair<string, string>> ParseCookieString(string cookie)
    {
        var cookies = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrEmpty(cookie))
            return cookies;

        foreach (var part in cookie.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            var name = part[..eq].Trim();
            var value = part[(eq + 1)..].Trim();
            if (name.Length == 0 || value.Length == 0)
                continue;
            Upsert(cookies, name, value);
        }

        return cookies;
    }

    private static void Upsert(List<KeyValuePair<string, string>> cookies, string name, string value)
    {
        for (var i = 0; i < cookies.Count; i++)
        {
            if (cookies[i].Key == name)
            {
                cookies[i] = new KeyValuePair<string, string>(name, value);
                return;
            }
        }

        cookies.Add(new KeyValuePair<string, string>(name, value));
    }

    private static string Join(List<KeyValuePair<string, string>> cookies)
    {
        return string.Join(";", cookies.Select(pair => $"{pair.Key}={pair.Value}"));
    }
}
