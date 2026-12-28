using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ImobiManager.Api.Tests.Integration;

/// <summary>
/// #100: the site proxies /api/leads with the visitor IP in X-Forwarded-For. Behind the trusted
/// site container every visitor must get its own rate-limit bucket, while a direct client that
/// spoofs X-Forwarded-For must not.
/// </summary>
public class ForwardedHeadersTests : IClassFixture<ForwardedHeadersTests.TrustedPeerApi>
{
    private const string Leads = "/api/publica/v1/leads";
    private const string ProxiedPeer = "203.0.113.10"; // not loopback: the test configures it in KnownProxies
    private const string VisitorIp1 = "203.0.113.20";  // distinct from the proxy peer so forwarded headers matter
    private const string VisitorIp2 = "203.0.113.21";

    /// <summary>Fixture whose TestServer peer address can be chosen per request.</summary>
    public sealed class TrustedPeerApi : ApiFixture
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            // Pin the trusted proxy set instead of relying on ambient config or the loopback default.
            builder.ConfigureServices(s => s.Configure<ForwardedHeadersOptions>(o =>
            {
                o.KnownProxies.Clear();
                o.KnownIPNetworks.Clear(); // drop framework loopback defaults; only ProxiedPeer is trusted
                o.ForwardLimit = 1;
                o.KnownProxies.Add(IPAddress.Parse(ProxiedPeer));
            }));
            builder.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new PeerAddressStartupFilter()));
        }

        /// <summary>Test-only: TestServer has no socket, so X-Test-Peer sets the TCP peer address.</summary>
        private sealed class PeerAddressStartupFilter : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                app.Use(async (ctx, nextMiddleware) =>
                {
                    ctx.Connection.RemoteIpAddress = IPAddress.TryParse(ctx.Request.Headers["X-Test-Peer"], out var peer)
                        ? peer
                        : IPAddress.Parse(ProxiedPeer);
                    ctx.Request.Headers.Remove("X-Test-Peer");
                    await nextMiddleware();
                });
                next(app);
            };
        }
    }

    private readonly TrustedPeerApi _api;

    public ForwardedHeadersTests(TrustedPeerApi api) => _api = api;

    private static HttpRequestMessage Lead(string email, string peer, string? forwardedFor)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Leads)
        {
            Content = JsonContent.Create(new { nome = "Site Visitor", email })
        };
        request.Headers.Add("X-Api-Token", ApiFixture.PublicToken);
        request.Headers.Add("X-Test-Peer", peer);
        if (forwardedFor != null) request.Headers.Add("X-Forwarded-For", forwardedFor);
        return request;
    }

    [Fact]
    public async Task TrustedSiteProxy_GivesEachForwardedVisitorItsOwnLeadsQuota()
    {
        var client = _api.Client();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(Lead($"a{i}@site.test", ProxiedPeer, VisitorIp1))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(Lead("a-6@site.test", ProxiedPeer, VisitorIp1))).StatusCode);

        // A second visitor behind the same site container still has its full 5 req/min quota.
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(Lead($"b{i}@site.test", ProxiedPeer, VisitorIp2))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(Lead("b-6@site.test", ProxiedPeer, VisitorIp2))).StatusCode);
    }

    [Fact]
    public async Task UntrustedClient_CannotSpoofForwardedForIntoFreshBuckets()
    {
        const string directPeer = "198.51.100.7"; // not a trusted proxy
        var client = _api.Client();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(Lead($"c{i}@site.test", directPeer, $"203.0.113.{100 + i}"))).StatusCode);

        // Changing X-Forwarded-For per request does not reset the quota: the peer address owns it.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(Lead("c-6@site.test", directPeer, "203.0.113.200"))).StatusCode);
    }
}
