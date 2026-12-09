using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace YouTubeMusicGameBar
{
    // The mobile layout needs an Android identity, but a hard-coded engine version
    // drifts away from the WebView2 runtime as it auto-updates. A stale or mismatched
    // browser identity is exactly what Google sign-in treats as suspicious, so the
    // advertised versions are derived from the runtime's genuine default user agent.
    // UA client hints (Sec-CH-UA-Platform and friends) still report the real Windows
    // desktop platform; the app has no way to override those, only the UA string.
    internal static class MobileUserAgent
    {
        internal const string Fallback =
            "Mozilla/5.0 (Linux; Android 10; K) " +
            "AppleWebKit/537.36 (KHTML, like Gecko) " +
            "Chrome/151.0.0.0 Mobile Safari/537.36 EdgA/151.0.0.0";

        private const int MinimumMajor = 70;
        private const int MaximumMajor = 9999;

        // Tokens must start the string or follow whitespace so that "HeadlessChrome/",
        // "EdgA/" or any vendor prefix glued to the name is never mistaken for the real
        // product token; a headless-only UA therefore falls back instead of being trusted.
        // [0-9] rather than \d because .NET's \d also accepts non-ASCII Unicode digits.
        private static readonly Regex ChromeToken =
            new Regex(@"(?:^|\s)Chrome/([0-9]+)", RegexOptions.CultureInvariant);
        private static readonly Regex EdgeToken =
            new Regex(@"(?:^|\s)Edg/([0-9]+)", RegexOptions.CultureInvariant);

        internal static string Build(string defaultUserAgent)
        {
            if (string.IsNullOrWhiteSpace(defaultUserAgent))
            {
                return Fallback;
            }

            int chrome;
            if (!TryReadMajor(ChromeToken, defaultUserAgent, out chrome))
            {
                return Fallback;
            }

            // Edge ships on the Chromium major it was built from, so the Chrome major is
            // the closest truthful substitute when the Edg token is absent or implausible.
            int edge;
            if (!TryReadMajor(EdgeToken, defaultUserAgent, out edge))
            {
                edge = chrome;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Mozilla/5.0 (Linux; Android 10; K) " +
                "AppleWebKit/537.36 (KHTML, like Gecko) " +
                "Chrome/{0}.0.0.0 Mobile Safari/537.36 EdgA/{1}.0.0.0",
                chrome,
                edge);
        }

        private static bool TryReadMajor(Regex token, string userAgent, out int major)
        {
            major = 0;
            Match match = token.Match(userAgent);
            if (!match.Success)
            {
                return false;
            }

            string digits = match.Groups[1].Value;
            // Length is checked before parsing so absurd values cannot overflow, and
            // the range rejects versions too old for WebView2 to have ever reported.
            return digits.Length >= 2 && digits.Length <= 4 &&
                int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out major) &&
                major >= MinimumMajor && major <= MaximumMajor;
        }
    }
}
