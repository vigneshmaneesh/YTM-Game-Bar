using System;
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
    }
}
