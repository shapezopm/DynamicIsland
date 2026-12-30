using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DynamicIsland;

static partial class SourceApp
{
    sealed record RustifySong(string uri, string title, string artist, bool liked, bool pending);

    static RustifySong? RustifyRequest(int pid, TrackSnapshot track, string? uri = null, bool? desired = null)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", $"DynamicIsland.Rustify.{pid}",
                PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(65);
            using var limit = new CancellationTokenSource(600);
            byte[] data = desired.HasValue ? JsonSerializer.SerializeToUtf8Bytes(new { uri, liked = desired }) : [];
            byte[] frame = new byte[data.Length+2];
            BitConverter.TryWriteBytes(frame.AsSpan(), (ushort)data.Length);
            data.CopyTo(frame, 2);
            pipe.WriteAsync(frame.AsMemory(), limit.Token).AsTask().GetAwaiter().GetResult();
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            string? line = reader.ReadLineAsync(limit.Token).AsTask().GetAwaiter().GetResult();
            if (line is not { Length: > 0 and < 32768 }) return null;
            var song = JsonSerializer.Deserialize<RustifySong>(line);
            return song is { uri: not null, title: not null, artist: not null } &&
                song.uri.StartsWith("spotify:track:", StringComparison.Ordinal) &&
                (uri == null || uri == song.uri) && DesktopTrackText(track.Title) == DesktopTrackText(song.title)
                && DesktopTrackText(track.Artist) == DesktopTrackText(song.artist) ? song : null;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException
            or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }

    static DesktopLike? RustifyNative(TrackSnapshot track, CancellationToken token)
    {
        if (DesktopMusicService(track.SourceApp) != "Rustify") return null;
        foreach (var process in Process.GetProcessesByName("Rustify"))
        using (process)
        {
            token.ThrowIfCancellationRequested();
            var song = RustifyRequest(process.Id, track);
            if (song is { pending:false })
                return new("Rustify", IntPtr.Zero, [process.Id], song.liked) { RustifyUri = song.uri };
        }
        return null;
    }

    static async Task<DesktopLike?> SetRustifyAsync(TrackSnapshot track, DesktopLike target, bool desired)
    {
        int pid = target.ButtonId[0];
        if (RustifyRequest(pid, track, target.RustifyUri, desired) == null) return null;
        for (int attempt = 0; attempt < 30; attempt++)
        {
            await Task.Delay(attempt < 5 ? 100 : 200).ConfigureAwait(false);
            var song = RustifyRequest(pid, track, target.RustifyUri);
            if (song is { pending:false } && song.liked == desired) return target with { Liked = desired };
        }
        return null;
    }
}
