using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal sealed class CatalogCooldown : HttpRequestException
    {
        internal readonly DateTimeOffset Until;
        internal CatalogCooldown(DateTimeOffset until) : base("词库暂时限流") { Until = until; }
    }

    // Automatic queries and manual version searches must share each host's cooldown.
    internal sealed class CatalogHttp
    {
        private readonly HttpClient client;
        private readonly Dictionary<string, DateTimeOffset> blocked = new Dictionary<string, DateTimeOffset>();
        private readonly Queue<DateTimeOffset> hubRequests = new Queue<DateTimeOffset>();
        private static readonly string Agent = "StillLyrics/" + typeof(CatalogHttp).Assembly.GetName().Version.ToString(3);

        internal CatalogHttp(HttpClient client) { this.client = client; }

        internal async Task<HttpResponseMessage> Get(string url, CancellationToken token, string etag = null)
        {
            token.ThrowIfCancellationRequested();
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                string host = request.RequestUri.Host;
                DateTimeOffset until;
                lock (blocked)
                {
                    if (blocked.TryGetValue(host, out until) && until > DateTimeOffset.UtcNow)
                        throw new CatalogCooldown(until);
                    if (host == "api.amllhub.bikonoo.com")
                    {
                        var started = DateTimeOffset.UtcNow;
                        while (hubRequests.Count != 0 && hubRequests.Peek() <= started.AddMinutes(-1)) hubRequests.Dequeue();
                        if (hubRequests.Count >= 30) throw new CatalogCooldown(hubRequests.Peek().AddMinutes(1));
                        hubRequests.Enqueue(started);
                    }
                }
                request.Headers.UserAgent.ParseAdd(host == "unison.betterlyrics.org"
                    ? Agent + " (https://github.com/castlale/StillLyrics)" : Agent);
                System.Net.Http.Headers.EntityTagHeaderValue validator;
                if (etag != null && System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etag, out validator) &&
                    validator.Tag != "*") request.Headers.IfNoneMatch.Add(validator);
                if (host == "music.163.com") request.Headers.Referrer = new Uri("https://music.163.com/");
                var response = await client.SendAsync(request, token).ConfigureAwait(false);
                if ((int)response.StatusCode != 429 && response.StatusCode != HttpStatusCode.ServiceUnavailable)
                    return response;

                var retry = response.Headers.RetryAfter;
                var now = DateTimeOffset.UtcNow;
                if (retry == null && response.StatusCode == HttpStatusCode.ServiceUnavailable) return response;
                until = retry == null ? now.AddMinutes(1) : retry.Date ?? now.Add(retry.Delta.GetValueOrDefault());
                if (until <= now) return response;
                response.Dispose();
                lock (blocked)
                {
                    DateTimeOffset existing;
                    if (blocked.TryGetValue(host, out existing) && existing > until) until = existing;
                    else blocked[host] = until;
                }
                throw new CatalogCooldown(until);
            }
        }
    }
}
