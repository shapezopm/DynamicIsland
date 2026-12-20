using DynamicIsland;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;

static class PayloadProbe
{
    // Exercise the real read path without making a network request.
    sealed class Reply(byte[] data, long? declaredLength) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var body = new ByteArrayContent(data);
            body.Headers.ContentLength = declaredLength;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    static string Read(byte[] data, long? declaredLength, int limit)
    {
        using var http = new HttpClient(new Reply(data, declaredLength));
        var remote = new LyricsRemoteHttp(http, new LyricsRemoteCoordinator());
        return remote.SendAsync("https://test.invalid/", CancellationToken.None, maxBodyBytes: limit)
            .ConfigureAwait(false).GetAwaiter().GetResult();
    }

    internal static bool Verify()
    {
        string sample = new string('я', 524288) + " 🎶";
        byte[] bytes = Encoding.UTF8.GetBytes(sample);
        if (Read(bytes, null, bytes.Length) != sample || Read(bytes, 17, bytes.Length) != sample) return false;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 6; i++)
            if (Read(bytes, bytes.Length, bytes.Length) != sample) return false;
        Console.WriteLine($"HTTP input={bytes.Length} allocated={(GC.GetAllocatedBytesForCurrentThread()-before)/6}");
        foreach (long? header in new long?[] { null, 17, bytes.Length })
        {
            try { Read(bytes, header, bytes.Length - 1); return false; }
            catch (IOException e) when (e.Message == "PayloadTooLarge") { }
        }
        return true;
    }
}
