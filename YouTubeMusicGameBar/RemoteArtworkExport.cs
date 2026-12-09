using System;
using Microsoft.Web.WebView2.Core;
using Windows.Data.Json;
using Windows.Storage;
using Windows.UI.Xaml;

namespace YouTubeMusicGameBar
{
    // A single current-track snapshot for the local Remote Media Control app.
    // WebView2 remains the only owner of Windows transport controls.
    internal sealed class RemoteArtworkExport : IDisposable
    {
        private readonly CoreWebView2 _core;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        private string _script;
        private bool _reading;
        private bool _disposed;

        internal RemoteArtworkExport(CoreWebView2 core)
        {
            _core = core;
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private async void OnTick(object sender, object args)
        {
            if (_reading || _disposed) return;
            _reading = true;
            try
            {
                Uri source;
                if (!Uri.TryCreate(_core.Source, UriKind.Absolute, out source)
                    || source.Scheme != "https" || source.Host != "music.youtube.com" || !source.IsDefaultPort) return;
                if (_script == null)
                {
                    StorageFile scriptFile = await Windows.ApplicationModel.Package.Current.InstalledLocation.GetFileAsync("RemoteArtwork.js");
                    _script = await FileIO.ReadTextAsync(scriptFile);
                }
                string result = await _core.ExecuteScriptAsync(_script);
                if (_disposed) return;
                JsonObject snapshot;
                if (result.Length > 12000 || !JsonObject.TryParse(result, out snapshot)) return;
                snapshot["updatedAt"] = JsonValue.CreateNumberValue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                // Atomic replacement prevents readers from observing a half-written JSON file.
                StorageFile temporary = await ApplicationData.Current.LocalFolder.CreateFileAsync(
                    "remote-artwork.tmp", CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(temporary, snapshot.Stringify());
                if (!_disposed) await temporary.RenameAsync("remote-artwork.json", NameCollisionOption.ReplaceExisting);
            }
            catch (Exception)
            {
                // A closed/navigating WebView must never interrupt music playback.
            }
            finally { _reading = false; }
        }

        public void Dispose()
        {
            _disposed = true;
            _timer.Stop();
            _timer.Tick -= OnTick;
        }
    }
}
