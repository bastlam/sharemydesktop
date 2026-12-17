using System.Runtime.InteropServices;
using static ShareMyDesktop.Core.Platform.NativeMethods;

namespace ShareMyDesktop.Core.Platform;

// Fenêtre cachée de premier niveau, sur un fil dédié avec sa propre boucle de messages.
// Elle reçoit les messages diffusés (veille, affichage), les notifications de session
// et les raccourcis globaux, sans dépendre du fil de l'interface.
public sealed class MessageWindow : IDisposable
{
    private static int s_classCounter;

    private readonly Func<uint, nint, nint, bool> _handler;
    private readonly Action<nint>? _onCreated;
    private readonly Action<nint>? _onDestroying;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly string _className;
    private WndProc? _wndProc; // gardé en champ : le délégué ne doit pas être collecté
    private nint _hwnd;
    private Exception? _startError;

    // handler(message, wParam, lParam) : renvoie vrai si le message est traité.
    public MessageWindow(string name, Func<uint, nint, nint, bool> handler, Action<nint>? onCreated = null, Action<nint>? onDestroying = null)
    {
        _handler = handler;
        _onCreated = onCreated;
        _onDestroying = onDestroying;
        _className = $"ShareMyDesktop.{name}.{Environment.ProcessId}.{Interlocked.Increment(ref s_classCounter)}";
        _thread = new Thread(Run) { IsBackground = true, Name = $"MessageWindow {name}" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
        if (_startError is not null)
        {
            throw new InvalidOperationException($"Message window '{name}' could not be created.", _startError);
        }
    }

    public nint Handle => _hwnd;

    // Exécute une action sur le fil de la fenêtre (RegisterHotKey doit être appelé sur ce fil).
    public T Invoke<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Environment.CurrentManagedThreadId == _thread.ManagedThreadId)
        {
            return action();
        }

        var pending = new PendingCall(() => action());
        var gc = GCHandle.Alloc(pending);
        try
        {
            PostMessage(_hwnd, WM_USER + 1, GCHandle.ToIntPtr(gc), 0);
            pending.Done.Wait();
            if (pending.Error is not null)
            {
                throw new InvalidOperationException("Call on message window thread failed.", pending.Error);
            }

            return (T)pending.Result!;
        }
        finally
        {
            gc.Free();
        }
    }

    private void Run()
    {
        try
        {
            _wndProc = WindowProc;
            nint instance = GetModuleHandle(0);
            nint classNamePtr = Marshal.StringToHGlobalUni(_className);
            try
            {
                var wc = new WndClassEx
                {
                    Size = (uint)Marshal.SizeOf<WndClassEx>(),
                    WndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                    Instance = instance,
                    ClassName = classNamePtr,
                };
                if (RegisterClassEx(ref wc) == 0)
                {
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
                }
            }
            finally
            {
                Marshal.FreeHGlobal(classNamePtr);
            }

            // Fenêtre popup jamais affichée : de premier niveau pour recevoir les diffusions.
            _hwnd = CreateWindowEx(0, _className, _className, 0x80000000 /* WS_POPUP */, 0, 0, 0, 0, 0, 0, instance, 0);
            if (_hwnd == 0)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            }

            _onCreated?.Invoke(_hwnd);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _startError = ex;
            _ready.Set();
            return;
        }

        _ready.Set();
        while (GetMessage(out Msg msg, 0, 0, 0) > 0)
        {
            TranslateMessage(msg);
            DispatchMessage(msg);
        }

        UnregisterClass(_className, GetModuleHandle(0));
    }

    private nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_USER + 1)
        {
            var pending = (PendingCall)GCHandle.FromIntPtr(wParam).Target!;
            try
            {
                pending.Result = pending.Action();
            }
#pragma warning disable CA1031 // L'erreur est transmise à l'appelant.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                pending.Error = ex;
            }

            pending.Done.Set();
            return 0;
        }

        if (msg == WM_CLOSE)
        {
            _onDestroying?.Invoke(hwnd);
            DestroyWindow(hwnd);
            return 0;
        }

        if (msg == WM_DESTROY)
        {
            PostQuitMessage(0);
            return 0;
        }

        try
        {
            if (_handler(msg, wParam, lParam))
            {
                return msg == WM_POWERBROADCAST ? 1 : 0;
            }
        }
#pragma warning disable CA1031 // Aucune exception ne doit traverser la procédure de fenêtre.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Logging.FileLog.Shared.Error("Message window handler failed", ex);
        }

        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hwnd != 0)
        {
            PostMessage(_hwnd, WM_CLOSE, 0, 0);
            _thread.Join(TimeSpan.FromSeconds(2));
            _hwnd = 0;
        }

        _ready.Dispose();
    }

    private sealed class PendingCall(Func<object?> action)
    {
        public Func<object?> Action { get; } = action;

        public object? Result { get; set; }

        public Exception? Error { get; set; }

        public ManualResetEventSlim Done { get; } = new();
    }
}
