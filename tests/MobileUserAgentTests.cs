using System;

namespace YouTubeMusicGameBar
{
    public static class MobileUserAgentTests
    {
        private const string EdgeDesktop =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
            "(KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/130.0.2849.80";

        public static int Run()
        {
            int checks = 0;

            string edge = MobileUserAgent.Build(EdgeDesktop);
            CheckAgent(edge.Contains(" Chrome/131.0.0.0 "), "The Chromium major must follow the runtime: " + edge, ref checks);
            CheckAgent(edge.EndsWith(" EdgA/130.0.0.0", StringComparison.Ordinal), "The Edge major must follow the Edg token, not Chrome: " + edge, ref checks);
            CheckAgent(edge.StartsWith("Mozilla/5.0 (Linux; Android 10; K) ", StringComparison.Ordinal), "The mobile platform must be advertised: " + edge, ref checks);
            CheckAgent(edge.IndexOf("Windows", StringComparison.Ordinal) < 0, "No desktop platform may leak through: " + edge, ref checks);

            string chromeOnly = MobileUserAgent.Build(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.7339.0 Safari/537.36");
            CheckAgent(chromeOnly.Contains(" Chrome/140.0.0.0 ") && chromeOnly.EndsWith(" EdgA/140.0.0.0", StringComparison.Ordinal),
                "Without Edg the Chrome major is reused for EdgA: " + chromeOnly, ref checks);

            string badEdge = MobileUserAgent.Build("Mozilla/5.0 Chrome/131.0.0.0 Safari/537.36 Edg/123456.0");
            CheckAgent(badEdge.EndsWith(" EdgA/131.0.0.0", StringComparison.Ordinal), "An implausible Edg major falls back to Chrome: " + badEdge, ref checks);

            CheckAgent(MobileUserAgent.Build(null) == MobileUserAgent.Fallback, "Null must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build(string.Empty) == MobileUserAgent.Fallback, "Empty must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build(" \t ") == MobileUserAgent.Fallback, "Whitespace must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("not a user agent at all") == MobileUserAgent.Fallback, "Garbage must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/abc Safari/537.36") == MobileUserAgent.Fallback, "A non-numeric version must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/69.0.0.0 Safari/537.36") == MobileUserAgent.Fallback, "A version below 70 must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/9.0.0.0 Safari/537.36") == MobileUserAgent.Fallback, "A single-digit version must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/131000.0.0.0 Safari/537.36") == MobileUserAgent.Fallback, "A six-digit version must use the fallback.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/99999999999999999999.0 Safari/537.36") == MobileUserAgent.Fallback, "An overflowing version must use the fallback without throwing.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 Chrome/١٣١.0.0.0 Safari/537.36") == MobileUserAgent.Fallback, "Non-ASCII digits must not be accepted.", ref checks);
            CheckAgent(MobileUserAgent.Build("Mozilla/5.0 (X11; Linux x86_64) HeadlessChrome/131.0.0.0 Safari/537.36") == MobileUserAgent.Fallback,
                "HeadlessChrome is not the Chrome product token.", ref checks);

            string headlessThenReal = MobileUserAgent.Build("Mozilla/5.0 HeadlessChrome/120.0.0.0 Chrome/131.0.0.0 Safari/537.36");
            CheckAgent(headlessThenReal.Contains(" Chrome/131.0.0.0 "), "Only a standalone Chrome token is read: " + headlessThenReal, ref checks);
            string legacyEdge = MobileUserAgent.Build("Mozilla/5.0 Chrome/131.0.0.0 Safari/537.36 Edge/18.19045");
            CheckAgent(legacyEdge.EndsWith(" EdgA/131.0.0.0", StringComparison.Ordinal), "Legacy EdgeHTML's Edge/ token is not Edg/: " + legacyEdge, ref checks);

            string upper = MobileUserAgent.Build("Mozilla/5.0 Chrome/9999.0.0.0 Edg/70.0");
            CheckAgent(upper.Contains(" Chrome/9999.0.0.0 ") && upper.EndsWith(" EdgA/70.0.0.0", StringComparison.Ordinal), "Range bounds are inclusive: " + upper, ref checks);

            CheckAgent(MobileUserAgent.Fallback.Contains("Mobile") && MobileUserAgent.Fallback.Contains("Android"), "The fallback must be a mobile UA.", ref checks);
            string[] inputs = { EdgeDesktop, null, string.Empty, "garbage", "Chrome/131", "Chrome/131000.0", "Chrome/10.0" };
            foreach (string input in inputs)
            {
                string result = MobileUserAgent.Build(input);
                CheckAgent(result.Contains("Mobile") && result.Contains("Android"), "Every result must be a mobile Android UA: " + result, ref checks);
            }

            return checks;
        }

        private static void CheckAgent(bool condition, string message, ref int checks)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }
    }
}
