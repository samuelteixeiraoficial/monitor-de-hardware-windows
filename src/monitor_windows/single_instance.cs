using System.Runtime.InteropServices;

namespace MonitorWindows;

internal sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Global\MonitorDeHardware_SingleInstance_v1";
    private const string ActivateEventName = @"Global\MonitorDeHardware_Activate_v1";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activateEvent;
    private readonly bool _isOwner;
    private CancellationTokenSource? _watchCts;
    private Task? _watchTask;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle activateEvent, bool isOwner)
    {
        _mutex = mutex;
        _activateEvent = activateEvent;
        _isOwner = isOwner;
    }

    public bool IsPrimaryInstance => _isOwner;

    public static SingleInstanceGuard Acquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        var activateEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, ActivateEventName);
        return new SingleInstanceGuard(mutex, activateEvent, createdNew);
    }

    public void SignalExistingInstance()
    {
        try
        {
            _activateEvent.Set();
        }
        catch
        {
            // Ignore if existing instance exited concurrently.
        }
    }

    public void StartActivationListener(Form form)
    {
        _watchCts = new CancellationTokenSource();
        CancellationToken ct = _watchCts.Token;
        _watchTask = Task.Run(() =>
        {
            WaitHandle[] handles = [_activateEvent, ct.WaitHandle];
            while (!ct.IsCancellationRequested)
            {
                int index = WaitHandle.WaitAny(handles);
                if (index != 0 || ct.IsCancellationRequested)
                    break;

                if (form.IsDisposed || !form.IsHandleCreated)
                    continue;

                try
                {
                    form.BeginInvoke(() =>
                    {
                        if (form.IsDisposed)
                            return;
                        if (!form.Visible)
                            form.Show();
                        if (form.WindowState == FormWindowState.Minimized)
                            form.WindowState = FormWindowState.Normal;
                        form.Activate();
                        SetForegroundWindow(form.Handle);
                    });
                }
                catch
                {
                    // Ignore shutdown races.
                }
            }
        }, CancellationToken.None);
    }

    public static void FocusForm(Form form)
    {
        form.Activate();
        SetForegroundWindow(form.Handle);
    }

    public void Dispose()
    {
        if (_watchCts is not null)
        {
            _watchCts.Cancel();
            try
            {
                _watchTask?.Wait(TimeSpan.FromSeconds(1));
            }
            catch
            {
                // Ignore shutdown races.
            }
            _watchCts.Dispose();
        }

        _activateEvent.Dispose();
        if (_isOwner)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if already abandoned.
            }
        }
        _mutex.Dispose();
    }
}
