using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DynamicIsland;

// Optional, local WMI notification only. Do not infer a key event from the poll,
// register device-specific keys, or set the panel brightness.
sealed class BrightnessLimitEvents : IDisposable
{
    const string Query = "SELECT Brightness FROM WmiMonitorBrightnessEvent WHERE Active = TRUE AND Brightness = 100";
    const int WbemTimedOut = unchecked((int)0x80043001);
    const int EventWaitMs = 1000;
    const BindingFlags Invoke = BindingFlags.InvokeMethod;
    readonly Dispatcher _dispatcher;
    readonly Action<int> _onNotification;
    int _disposed;
    bool Disposed => Volatile.Read(ref _disposed) != 0;

    internal BrightnessLimitEvents(Dispatcher dispatcher, Action<int> onNotification)
    {
        _dispatcher = dispatcher;
        _onNotification = onNotification;
        var worker = new Thread(Listen) { IsBackground = true, Name = "Island brightness notifications" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    void Listen()
    {
        object? locator = null, services = null, events = null;
        try
        {
            Type? provider = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (Disposed || provider is null) return;
            locator = Activator.CreateInstance(provider)!;
            services = locator.GetType().InvokeMember("ConnectServer", Invoke, null, locator, [".", @"root\WMI"])!;
            if (Disposed) return;
            events = services.GetType().InvokeMember("ExecNotificationQuery", Invoke, null, services, [Query])!;
            while (!Disposed)
            {
                object? item = null;
                try
                {
                    // A bounded COM wait allows clean disposal; no brightness polling.
                    item = events.GetType().InvokeMember("NextEvent", Invoke, null, events, [EventWaitMs]);
                    if (Disposed || item is null) continue;
                    object? value = item.GetType().InvokeMember("Brightness", BindingFlags.GetProperty, null, item, null);
                    if (value is not null && Convert.ToInt32(value) == 100 && !_dispatcher.HasShutdownStarted)
                        _dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                        {
                            if (!Disposed) _onNotification(100);
                        }));
                }
                catch (Exception ex) when ((ex is TargetInvocationException ? ex.InnerException : ex)?.HResult == WbemTimedOut)
                {
                    // Normal: no notifications arrived during this wait.
                }
                finally { Release(item); }
            }
        }
        catch (Exception ex)
        {
            if (!Disposed) App.Log("brightness notifications unavailable: " + (ex.InnerException ?? ex).Message);
        }
        finally
        {
            Release(events);
            Release(services);
            Release(locator);
        }
    }

    static void Release(object? item)
    {
        if (item is not null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
    }

    public void Dispose() => Interlocked.Exchange(ref _disposed, 1);
}
