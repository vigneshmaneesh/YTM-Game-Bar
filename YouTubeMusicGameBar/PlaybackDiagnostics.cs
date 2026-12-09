using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;

namespace YouTubeMusicGameBar
{
    // Release-build lifecycle breadcrumbs only. Never pass URLs, page content,
    // track names, credentials or exception messages to this log.
    internal static class PlaybackDiagnostics
    {
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static int _pending;

        internal static async void Write(string state)
        {
            await WriteAsync(state);
        }

        internal static async Task WriteAsync(string state)
        {
            if (Interlocked.Increment(ref _pending) > 16)
            {
                Interlocked.Decrement(ref _pending);
                return;
            }

            string line = DateTimeOffset.UtcNow.ToString("O") + " " + state + Environment.NewLine;
            await Gate.WaitAsync();
            try
            {
                StorageFolder folder = ApplicationData.Current.LocalFolder;
                StorageFile file = await folder.CreateFileAsync("playback-diagnostics.log", CreationCollisionOption.OpenIfExists);
                if ((await file.GetBasicPropertiesAsync()).Size >= 64 * 1024)
                {
                    await file.RenameAsync("playback-diagnostics.previous.log", NameCollisionOption.ReplaceExisting);
                    file = await folder.CreateFileAsync("playback-diagnostics.log", CreationCollisionOption.OpenIfExists);
                }
                await FileIO.AppendTextAsync(file, line);
            }
            catch
            {
                // Diagnostics must never interrupt playback (disk full, shutdown).
            }
            finally
            {
                Gate.Release();
                Interlocked.Decrement(ref _pending);
            }
        }

        // Called from the unhandled-exception handler, after which the process
        // usually ends, so this writes synchronously to its own small file rather
        // than queueing behind the asynchronous log. It records the exception type,
        // HRESULT and call stack (code locations only), never the message text.
        internal static void WriteUnhandledException(Exception exception)
        {
            try
            {
                string folder = ApplicationData.Current.LocalFolder.Path;
                string path = Path.Combine(folder, "crash-diagnostics.log");
                FileInfo existing = new FileInfo(path);
                if (existing.Exists && existing.Length >= 64 * 1024)
                {
                    File.Copy(path, Path.Combine(folder, "crash-diagnostics.previous.log"), true);
                    File.Delete(path);
                }

                string stack = exception?.StackTrace ?? "";
                stack = stack.Replace("\r", "").Replace("\n", " | ");
                if (stack.Length > 4000)
                {
                    stack = stack.Substring(0, 4000);
                }

                string line = DateTimeOffset.UtcNow.ToString("O") +
                    " unhandled-exception; type=" + (exception?.GetType().FullName ?? "unknown") +
                    "; hr=0x" + (exception?.HResult ?? 0).ToString("X8") +
                    "; stack=" + stack + Environment.NewLine;
                File.AppendAllText(path, line);
            }
            catch
            {
                // Never let crash logging raise a second exception.
            }
        }
    }
}
