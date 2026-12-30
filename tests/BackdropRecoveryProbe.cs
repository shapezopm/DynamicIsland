using System.Runtime.InteropServices;
using DynamicIsland;

static class BackdropRecoveryProbe
{
    internal static async Task<int> Run()
    {
        int checks=0;
        void Check(bool ok,string text) { if (!ok) throw new Exception(text); ++checks; Console.WriteLine("OK "+text); }
        var state=BackdropRecovery.Boot([]);
        Check(state==RenderBoot.Normal,"normal launch");
        var first=BackdropRecovery.Next(state)!;
        Check(BackdropRecovery.Boot(["--updated",first])==RenderBoot.Retry,"first restart keeps normal geometry");
        var last=BackdropRecovery.Next(RenderBoot.Retry)!;
        Check(BackdropRecovery.Boot(["--updated",last])==RenderBoot.Fixed,"second restart uses fixed bounds");
        Check(BackdropRecovery.Next(RenderBoot.Fixed)==null,"no third restart");
        Check(BackdropRecovery.Boot([first,last])==RenderBoot.Fixed,"fixed stage cannot be downgraded by duplicate flags");
        Check(App.IsRenderFailure(new Exception("outer",new COMException("channel",unchecked((int)0x88980406)))),"nested WPF channel failure");
        Check(!App.IsRenderFailure(new COMException("unrelated",unchecked((int)0x80004005))),"ordinary error does not restart");

        foreach(bool recovering in new[]{false,true})
        foreach(int succeeds in new[]{1,2,3,4})
        {
            var delays=new List<int>(); int n=0;
            bool ok=await BackdropRecovery.AttachAsync(recovering,_=>Task.FromResult(++n==succeeds),
                (d,_)=>{delays.Add((int)d.TotalMilliseconds);return Task.CompletedTask;},CancellationToken.None);
            Check(ok==(succeeds<=3) && n==Math.Min(succeeds,3) && delays.SequenceEqual(
                new[]{recovering?1500:750,1500,4000}.Take(n)),$"bounded attempts recovering={recovering} successAt={succeeds}");
        }
        foreach(int stop in new[]{1,2,3})
        {
            using var cancel=new CancellationTokenSource();
            int waits=0,attempts=0;
            try {
                await BackdropRecovery.AttachAsync(true,_=>{attempts++;return Task.FromResult(false);},
                    (_,_)=>{if(++waits==stop)cancel.Cancel(); return Task.CompletedTask;},cancel.Token);
                throw new Exception("old attempt was not cancelled");
            } catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
            Check(attempts==stop-1,$"off/close cancels delayed work at step {stop}");
        }
        Console.WriteLine($"{checks} recovery scenarios passed; no production UI/services/settings.");
        return 0;
    }
}
