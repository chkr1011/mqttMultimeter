using System.Net.Http.Headers;

namespace mqttMultimeter.Services.Updates;

internal static class GitHubReleasesClient
{
    const string GitHubReleasesApiUrl = "https://api.github.com/repos/chkr1011/mqttMultimeter/releases?per_page=100";
    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    public static async Task<string> FetchReleasesJsonAsync(CancellationToken cancellationToken)
    {
        using var httpClient = new HttpClient
        {
            Timeout = RequestTimeout
        };

        using var request = new HttpRequestMessage(HttpMethod.Get, GitHubReleasesApiUrl);
        request.Headers.UserAgent.ParseAdd("mqttMultimeter");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }
}
