using System;
using System.Text;

namespace YouTubeMusicGameBar
{
    // Decides which now-playing reports from the page deserve a Game Bar
    // notification and cleans what the notification shows. Kept free of WinRT
    // so the plain .NET test script can exercise it. Nothing here is stored on
    // disk: the last track lives only in memory for the widget's lifetime.
    internal sealed class NowPlayingTracker
    {
        internal const int TextLimit = 200;
        internal const int ArtworkUriLimit = 1000;

        private string _lastTrackKey;

        // True only the first time a given title and artist pair is reported,
        // so a repeat report (the page's delayed re-read, a reload of the same
        // song, or repeat-one) never produces a second notification.
        internal bool IsNewTrack(string title, string artist)
        {
            string cleanTitle = CleanText(title);
            if (cleanTitle.Length == 0)
            {
                return false;
            }

            string key = cleanTitle + "\u0000" + CleanText(artist);
            if (string.Equals(key, _lastTrackKey, StringComparison.Ordinal))
            {
                return false;
            }

            _lastTrackKey = key;
            return true;
        }

        // Collapses whitespace, drops control characters and caps the length,
        // so page text can never stretch or break the notification.
        internal static string CleanText(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(Math.Min(value.Length, TextLimit));
            bool pendingSpace = false;
            foreach (char character in value)
            {
                if (char.IsControl(character) || char.IsWhiteSpace(character))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    builder.Append(' ');
                    pendingSpace = false;
                }

                builder.Append(character);
                if (builder.Length >= TextLimit)
                {
                    break;
                }
            }

            string result = builder.ToString();
            if (result.Length > TextLimit)
            {
                result = result.Substring(0, TextLimit);
            }

            // Never end on half of a surrogate pair after truncation.
            if (result.Length > 0 && char.IsHighSurrogate(result[result.Length - 1]))
            {
                result = result.Substring(0, result.Length - 1);
            }

            return result;
        }

        // Game Bar, not the widget, downloads the cover image. Only hand it an
        // HTTPS address on YouTube's own image hosts; anything else gets a
        // notification without artwork.
        internal static Uri SafeArtworkUri(string value)
        {
            Uri uri;
            if (string.IsNullOrEmpty(value) || value.Length > ArtworkUriLimit ||
                !Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                return null;
            }

            string host = uri.Host.ToLowerInvariant();
            bool allowed =
                host == "i.ytimg.com" ||
                host.EndsWith(".ytimg.com", StringComparison.Ordinal) ||
                host.EndsWith(".googleusercontent.com", StringComparison.Ordinal) ||
                host.EndsWith(".ggpht.com", StringComparison.Ordinal);
            return allowed ? uri : null;
        }
    }
}
