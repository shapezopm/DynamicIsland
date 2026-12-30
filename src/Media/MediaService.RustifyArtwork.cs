using System.Windows.Media;

namespace DynamicIsland;

sealed partial class MediaService
{
    // One bounded Rustify footer lookup, plus one retry for UIA/repaint lag. The
    // normal SMTC retries run independently and may upgrade a provisional cover.
    const int RustifyArtworkRetryMs = 180;
    CancellationTokenSource? _rustifyArtSearch;
    (TrackSnapshot Track, byte[] Hash)? _rustifyFooterCover;
    bool _catalogueCover;

    void CancelCoverSearch()
    {
        _rustifyArtSearch?.Cancel();
        _rustifyArtSearch = null;
        _artSearch?.Cancel();
        _catalogueCover = false;
    }

    void SetCover((ImageSource? Art, Color[] Palette, byte[]? Hash) cover)
    {
        (Art, Palette, _thumbnailHash) = cover;
        _catalogueCover = false;
        if (cover.Art is not null) _artSearch?.Cancel();
        if (cover.Hash is not null) _rustifyArtSearch?.Cancel();
    }

    internal async Task ResolveRustifyArtworkAsync(TrackSnapshot track, string key,
        Func<CancellationToken, Task<SourceApp.RustifyArtwork?>> readFooter, Action startCatalogue)
    {
        if (_rustifyArtSearch != null || !track.SameIdentity(Snapshot) || key != _coverKey || Art != null) return;
        using var search = CancellationTokenSource.CreateLinkedTokenSource(_watchCts.Token);
        _rustifyArtSearch = search;
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!StillNeeded()) return;
                SourceApp.RustifyArtwork? local = null;
                bool timedOut = false;
                try { local = await readFooter(search.Token).WaitAsync(CoverRetryTimeout, search.Token); }
                catch (TimeoutException) { timedOut = true; }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException
                    or ArgumentException or System.Windows.Automation.ElementNotAvailableException) { LogCoverFailure(key, ex); }
                if (!StillNeeded()) return;
                if (local is { } verified && !PreviousRustifyArtwork(track, verified.Hash))
                {
                    _rustifyFooterCover = (track, verified.Hash);
                    SetCover((verified.Image, verified.Palette, null));
                    App.Log("Cover recovered from the desktop player footer.");
                    Changed?.Invoke();
                    return;
                }

                // Start the existing bounded and validated catalogue after one actual local miss,
                // without waiting for the rest of the SMTC retries to complete.
                if (attempt != 0) return;
                startCatalogue();
                if (timedOut)
                {
                    search.Cancel(); // Do not queue more work behind a blocked PrintWindow/UIA call.
                    return;
                }
                await Task.Delay(RustifyArtworkRetryMs, search.Token);
            }
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        finally
        {
            if (_rustifyArtSearch == search) _rustifyArtSearch = null;
        }

        bool StillNeeded() => !search.IsCancellationRequested && track.SameIdentity(Snapshot) && key == _coverKey
            && (Art is null || _catalogueCover);
    }

    bool PreviousRustifyArtwork(TrackSnapshot track, byte[] hash)
    {
        if (_rustifyFooterCover is not { } previous || previous.Track.SameIdentity(track)
            || !previous.Hash.AsSpan().SequenceEqual(hash)) return false;
        // A reused footer element can expose the previous song's pixels even after its labels change.
        // Identical pixels are reasonable across tracks of the same known album and artist.
        return string.IsNullOrWhiteSpace(track.Album)
            || !string.Equals(track.Album, previous.Track.Album, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(track.Artist, previous.Track.Artist, StringComparison.OrdinalIgnoreCase);
    }
}
