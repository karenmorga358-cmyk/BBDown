using BBDown.Core.Util;
using Xunit;

namespace BBDown.Tests;

public class LoginCookieUtilTests
{
    private const string TicketUrl =
        "https://passport.biligame.com/x/passport-login/web/crossDomain?ticket=ticket-value&gourl=https%3A%2F%2Fwww.bilibili.com&first_domain=.bilibili.com";

    [Fact]
    public void SetCookieHeaders_become_cookie_file_without_attributes()
    {
        var headers = new[]
        {
            "SESSDATA=session,value; Path=/; Domain=.bilibili.com; Expires=Fri, 31 Dec 2027 23:59:59 GMT; HttpOnly; Secure",
            "bili_jct=csrf-value; Path=/; Domain=.bilibili.com",
            "DedeUserID=12345; Path=/; Domain=.bilibili.com",
            "DedeUserID__ckMd5=md5-value; Path=/; Domain=.bilibili.com",
            "sid=sid-value; Path=/; Domain=.bilibili.com",
            "deleted=; Max-Age=0",
            "",
        };

        var cookie = LoginCookieUtil.FromSetCookieHeaders(headers);

        Assert.Equal(
            "SESSDATA=session%2Cvalue;bili_jct=csrf-value;DedeUserID=12345;DedeUserID__ckMd5=md5-value;sid=sid-value",
            cookie);
        Assert.DoesNotContain("ticket=", cookie);
        Assert.DoesNotContain("Path=", cookie);
        Assert.DoesNotContain("Expires=", cookie);
        Assert.Equal("session%2Cvalue", LoginCookieUtil.GetCookieValue(cookie, "SESSDATA"));
    }

    [Fact]
    public void Poll_set_cookie_wins_over_ticket_url()
    {
        var headers = new[]
        {
            "SESSDATA=from-header; Path=/",
            "bili_jct=jct; Path=/",
            "DedeUserID=7; Path=/",
            "DedeUserID__ckMd5=md5; Path=/",
            "sid=sid; Path=/",
        };

        var cookie = LoginCookieUtil.BuildWebLoginCookie(TicketUrl, headers);

        Assert.Equal("SESSDATA=from-header;bili_jct=jct;DedeUserID=7;DedeUserID__ckMd5=md5;sid=sid", cookie);
        Assert.False(LoginCookieUtil.NeedsTicketExchange(TicketUrl, headers));
        Assert.DoesNotContain("ticket=", cookie);
        Assert.DoesNotContain("gourl=", cookie);
        Assert.DoesNotContain("first_domain=", cookie);
    }

    [Fact]
    public void Ticket_only_url_is_not_saved_and_needs_exchange()
    {
        Assert.Null(LoginCookieUtil.BuildWebLoginCookie(TicketUrl, Array.Empty<string>()));
        Assert.True(LoginCookieUtil.NeedsTicketExchange(TicketUrl, Array.Empty<string>()));
    }

    [Fact]
    public void Legacy_url_query_still_supplies_sessdata()
    {
        const string legacy =
            "https://passport.bilibili.com/x/passport-login/web/crossDomain?DedeUserID=1&DedeUserID__ckMd5=m&SESSDATA=abc,def&bili_jct=jct&gourl=https%3A%2F%2Fwww.bilibili.com";

        var cookie = LoginCookieUtil.BuildWebLoginCookie(legacy, null);

        Assert.Equal("DedeUserID=1;DedeUserID__ckMd5=m;SESSDATA=abc%2Cdef;bili_jct=jct;gourl=https%3A%2F%2Fwww.bilibili.com", cookie);
        Assert.False(LoginCookieUtil.NeedsTicketExchange(legacy, null));
    }

    [Fact]
    public void Exchanged_set_cookie_is_merged_when_poll_has_no_sessdata()
    {
        var poll = new[] { "sid=from-poll; Path=/" };
        var exchanged = new[]
        {
            "SESSDATA=from-exchange; Path=/",
            "bili_jct=jct; Path=/",
            "DedeUserID=9; Path=/",
            "DedeUserID__ckMd5=md5; Path=/",
        };

        var cookie = LoginCookieUtil.BuildWebLoginCookie(TicketUrl, poll, exchanged);

        Assert.Equal(
            "sid=from-poll;SESSDATA=from-exchange;bili_jct=jct;DedeUserID=9;DedeUserID__ckMd5=md5",
            cookie);
    }

    [Fact]
    public void Duplicate_set_cookie_keeps_the_last_value()
    {
        var headers = new[]
        {
            "SESSDATA=first; Path=/",
            "SESSDATA=second; Path=/",
        };

        Assert.Equal("SESSDATA=second", LoginCookieUtil.FromSetCookieHeaders(headers));
    }
}
