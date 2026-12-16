using System.Net;
using System.Text;
using BBDown.Core.Util;
using Xunit;

namespace BBDown.Tests;

public class SetCookieCaptureTests
{
    [Fact]
    public async Task Poll_client_reads_set_cookie_headers()
    {
        await using var server = await CookieServer.StartAsync(async context =>
        {
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            context.Response.Headers.Add("Set-Cookie", "SESSDATA=header-session; Path=/; Domain=.bilibili.com; HttpOnly");
            context.Response.Headers.Add("Set-Cookie", "bili_jct=header-jct; Path=/; Domain=.bilibili.com");
            context.Response.Headers.Add("Set-Cookie", "DedeUserID=42; Path=/; Domain=.bilibili.com");
            context.Response.Headers.Add("Set-Cookie", "DedeUserID__ckMd5=md5; Path=/; Domain=.bilibili.com");
            context.Response.Headers.Add("Set-Cookie", "sid=sid-value; Path=/; Domain=.bilibili.com");
            var body = Encoding.UTF8.GetBytes(
                """{"code":0,"data":{"url":"https://passport.biligame.com/x/passport-login/web/crossDomain?ticket=t&gourl=https%3A%2F%2Fwww.bilibili.com&first_domain=.bilibili.com","code":0}}""");
            await context.Response.OutputStream.WriteAsync(body);
        });

        var (body, setCookies) = await HTTPUtil.GetWebSourceWithSetCookiesAsync(server.Prefix + "poll");
        var cookie = LoginCookieUtil.BuildWebLoginCookie(
            """https://passport.biligame.com/x/passport-login/web/crossDomain?ticket=t&gourl=https%3A%2F%2Fwww.bilibili.com&first_domain=.bilibili.com""",
            setCookies);

        Assert.Contains("\"code\":0", body);
        Assert.Equal(5, setCookies.Count);
        Assert.Equal(
            "SESSDATA=header-session;bili_jct=header-jct;DedeUserID=42;DedeUserID__ckMd5=md5;sid=sid-value",
            cookie);
    }

    [Fact]
    public async Task Redirect_chain_keeps_set_cookie_from_each_hop()
    {
        await using var server = await CookieServer.StartAsync(async context =>
        {
            if (context.Request.Url?.AbsolutePath == "/exchange")
            {
                context.Response.StatusCode = 302;
                context.Response.Headers.Add("Set-Cookie", "sid=hop1; Path=/");
                context.Response.Headers.Add("Location", serverPrefix(context) + "land");
                return;
            }

            context.Response.StatusCode = 200;
            context.Response.Headers.Add("Set-Cookie", "SESSDATA=hop2; Path=/; HttpOnly");
            context.Response.Headers.Add("Set-Cookie", "bili_jct=jct; Path=/");
            context.Response.Headers.Add("Set-Cookie", "DedeUserID=1; Path=/");
            var body = Encoding.UTF8.GetBytes("ok");
            await context.Response.OutputStream.WriteAsync(body);
        });

        var setCookies = await HTTPUtil.CollectSetCookiesFollowingRedirectsAsync(server.Prefix + "exchange");
        var cookie = LoginCookieUtil.BuildWebLoginCookie(server.Prefix + "exchange?ticket=1", Array.Empty<string>(), setCookies);

        Assert.Equal("sid=hop1;SESSDATA=hop2;bili_jct=jct;DedeUserID=1", cookie);
    }

    private static string serverPrefix(HttpListenerContext context)
    {
        return $"{context.Request.Url!.Scheme}://{context.Request.Url.Authority}/";
    }

    private sealed class CookieServer : IAsyncDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loop;

        public string Prefix { get; }

        private CookieServer(string prefix, Func<HttpListenerContext, Task> handle)
        {
            Prefix = prefix;
            _listener.Prefixes.Add(prefix);
            _listener.Start();
            _loop = Task.Run(() => ListenAsync(handle, _cts.Token));
        }

        public static async Task<CookieServer> StartAsync(Func<HttpListenerContext, Task> handle)
        {
            var port = GetFreePort();
            var server = new CookieServer($"http://127.0.0.1:{port}/", handle);
            await Task.Yield();
            return server;
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try
            {
                await _loop;
            }
            catch (HttpListenerException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            _listener.Close();
            _cts.Dispose();
        }

        private async Task ListenAsync(Func<HttpListenerContext, Task> handle, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await handle(context);
                }
                finally
                {
                    context.Response.OutputStream.Close();
                    context.Response.Close();
                }
            }
        }

        private static int GetFreePort()
        {
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
