namespace Leaderboard.Presentation.Health;

public static class ReadinessProbe
{
    private static readonly Uri Url = new UriBuilder(
        Uri.UriSchemeHttp,
        "127.0.0.1",
        8080,
        "health/ready"
    ).Uri;

    public static async Task<bool> IsReadyAsync(HttpClient client)
    {
        try
        {
            using HttpResponseMessage response = await client.GetAsync(Url);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }
}
