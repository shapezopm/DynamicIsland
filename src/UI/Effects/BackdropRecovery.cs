namespace DynamicIsland;

// A failed WPF composition channel needs a fresh process. Recover normal geometry
// first; reserve the large fixed buffer for one repeated channel failure.
internal enum RenderBoot { Normal, Retry, Fixed }

internal static class BackdropRecovery
{
    internal const string RetryFlag = "--render-retry", FixedFlag = "--render-recovery";
    internal static RenderBoot Boot(IEnumerable<string> args) => args.Contains(FixedFlag) ? RenderBoot.Fixed :
        args.Contains(RetryFlag) ? RenderBoot.Retry : RenderBoot.Normal;
    internal static string? Next(RenderBoot boot) => boot switch {
        RenderBoot.Normal => RetryFlag, RenderBoot.Retry => FixedFlag, _ => null
    };

    // No persistent flags, polling timer, compositor reset, or unbounded restart.
    // The target may be accepted before DWM is ready, so recovery waits for an
    // actual commit request to complete rather than treating allocation as success.
    internal static async Task<bool> AttachAsync(bool recovering, Func<CancellationToken,Task<bool>> attach,
        Func<TimeSpan,CancellationToken,Task> wait, CancellationToken token)
    {
        foreach (int delay in new[] { recovering ? 1500 : 750, 1500, 4000 })
        {
            token.ThrowIfCancellationRequested();
            await wait(TimeSpan.FromMilliseconds(delay), token);
            token.ThrowIfCancellationRequested();
            if (await attach(token)) return true;
        }
        return false;
    }
}
