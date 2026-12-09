using System;

namespace YouTubeMusicGameBar
{
    // Kept free of WinRT so the origin check that gates web messages and script
    // injection can be exercised by the plain .NET test script.
    internal static class MusicOrigin
    {
        internal const string Host = "music.youtube.com";

        internal static bool IsMusicOrigin(string source)
        {
            Uri uri;
            return Uri.TryCreate(source, UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
                string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase);
        }
    }
}
