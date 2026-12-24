using System.Security.Principal;

namespace TempDesk.Services;

internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private RegisteredWaitHandle? _listener;
    public bool Primary { get; }

    public SingleInstance()
    {
        string name = @"Local\TempDesk_" + WindowsIdentity.GetCurrent().User!.Value;
        _mutex = new Mutex(true, name, out bool primary);
        Primary = primary;
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + "_activate");
        if (!primary) _signal.Set();
    }

    public void Listen(Action activate) =>
        _listener = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => activate(), null, Timeout.Infinite, false);

    public void Dispose()
    {
        _listener?.Unregister(null);
        _signal.Dispose();
        if (Primary) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
