using System.Diagnostics;
using System.Windows.Automation;
using System.Runtime.InteropServices;

namespace DynamicIsland;

static class OperationControl
{
    static readonly HashSet<string> Pause = new(StringComparer.OrdinalIgnoreCase)
        { "Pause","Pause operation","Пауза","Приостановить","Приостановить операцию","Приостановить загрузку","Pause download" };
    static readonly HashSet<string> Resume = new(StringComparer.OrdinalIgnoreCase)
        { "Resume","Resume operation","Продолжить","Продолжить операцию","Возобновить","Возобновить операцию","Возобновить загрузку","Resume download" };

    static (InvokePattern? Action,bool? Paused) Find(LiveTask task)
    {
        if (task.Window==IntPtr.Zero) return default;
        var root=AutomationElement.FromHandle(task.Window);
        if (root.Current.ProcessId!=task.Owner) return default;
        var buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
        (InvokePattern?,bool?) match=default;
        foreach(AutomationElement button in buttons)
        {
            var info=button.Current;
            if(!info.IsEnabled || info.ProcessId!=task.Owner) continue;
            if(root.Current.ClassName=="OperationStatusWindow" && info.AutomationId!="eltPauseButton") continue;
            string name=info.Name.Trim().Replace("&","");
            bool resume=Resume.Contains(name);
            if(!resume && !Pause.Contains(name)) continue;
            if(!button.TryGetCurrentPattern(InvokePattern.Pattern,out object action)) continue;
            if(match.Item1!=null) return default;
            match=((InvokePattern)action,resume);
        }
        return match;
    }

    internal static bool? State(LiveTask task)
    {
        try { return Find(task).Paused; }
        catch(Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or ArgumentException or COMException or UnauthorizedAccessException) { return null; }
    }

    internal static bool Run(LiveTask task)
    {
        if(task.Browser!=Guid.Empty) return BrowserLikes.ChangeDownload(task).GetAwaiter().GetResult();
        if(task.Steam) return SteamControl.Run(task);
        var found=Find(task);
        if(found.Action==null || found.Paused!=task.Paused) return false;
        found.Action.Invoke();
        return true;
    }
}
