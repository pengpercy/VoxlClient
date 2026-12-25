using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Threading;

namespace VoxlClient.Services;

/// <summary>
/// Cross-platform single-instance guard (follows avalonia-12-desktop-chrome skill):
/// - Windows: named local Mutex.
/// - macOS / Linux: exclusive kernel flock (FileShare.None) — never suffers from Linux named-Mutex bugs
///   or stale lock files after SIGKILL.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    private readonly Mutex? _windowsMutex;
    private readonly FileStream? _unixLockStream;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Action? _activateHandler;

    private SingleInstanceService(Mutex? windowsMutex, FileStream? unixLockStream, string pipeName)
    {
        _windowsMutex = windowsMutex;
        _unixLockStream = unixLockStream;
        _pipeName = pipeName;
        _ = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    public static bool TryCreate(string appId, out SingleInstanceService? instance)
    {
        var pipeName = BuildPipeName(appId);

        if (OperatingSystem.IsWindows())
        {
            var mutex = new Mutex(true, $@"Local\{pipeName}", out var createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                instance = null;
                return false;
            }

            instance = new SingleInstanceService(mutex, null, pipeName);
            return true;
        }

        try
        {
            var lockDir = Path.Combine(Path.GetTempPath(), appId);
            Directory.CreateDirectory(lockDir);
            var lockPath = Path.Combine(lockDir, $"{pipeName}.lock");
            var stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            instance = new SingleInstanceService(null, stream, pipeName);
            return true;
        }
        catch (IOException)
        {
            instance = null;
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // Unwritable temp dir: run anyway instead of refusing to start
            instance = new SingleInstanceService(null, null, pipeName);
            return true;
        }
    }

    public static bool NotifyExisting(string appId)
    {
        var pipeName = BuildPipeName(appId);
        var deadline = Environment.TickCount64 + 2000;
        while (Environment.TickCount64 < deadline)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
                client.Connect(150);
                var payload = Encoding.UTF8.GetBytes("activate");
                client.Write(payload);
                client.Flush();
                return true;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }

        return false;
    }

    public void SetActivateHandler(Action handler) => _activateHandler = handler;

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                var buf = new byte[32];
                var read = await server.ReadAsync(buf, ct);
                if (read > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (OperatingSystem.IsMacOS())
                            MacBringToFront();
                        _activateHandler?.Invoke();
                    });
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                try { await Task.Delay(200, ct); } catch { break; }
            }
        }
    }

    private static string BuildPipeName(string appId)
    {
        var user = Sanitize(Environment.UserName);
        return $"{appId}-{user}";
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "user";
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '_');
        return sb.ToString();
    }

    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjcLib)]
    private static extern IntPtr objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern void SendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.U1)] bool arg);

    private static void MacBringToFront()
    {
        try
        {
            var nsApp = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            if (nsApp == IntPtr.Zero) return;
            Send(nsApp, sel_registerName("unhide:"));
            SendBool(nsApp, sel_registerName("activateIgnoringOtherApps:"), true);
        }
        catch { }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        _cts.Dispose();
        _unixLockStream?.Dispose();
        if (_windowsMutex is not null)
        {
            try { _windowsMutex.ReleaseMutex(); } catch { }
            _windowsMutex.Dispose();
        }
    }
}
