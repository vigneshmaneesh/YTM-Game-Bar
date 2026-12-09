using System;

namespace YouTubeMusicGameBar
{
    public static class NowPlayingTrackerTests
    {
        public static int Run()
        {
            int checks = 0;

            // One notification per track; repeats and empty titles never count.
            NowPlayingTracker tracker = new NowPlayingTracker();
            Check(tracker.IsNewTrack("Song A", "Artist"), "First track is new", ref checks);
            Check(!tracker.IsNewTrack("Song A", "Artist"), "Same track again is not new", ref checks);
            Check(!tracker.IsNewTrack("  Song   A ", "Artist\t"), "Whitespace differences are the same track", ref checks);
            Check(tracker.IsNewTrack("Song A", "Other artist"), "Same title by another artist is new", ref checks);
            Check(tracker.IsNewTrack("Song B", "Other artist"), "Next track is new", ref checks);
            Check(tracker.IsNewTrack("Song A", "Artist"), "Returning to an earlier track is new again", ref checks);
            Check(!tracker.IsNewTrack(null, "Artist"), "Missing title is ignored", ref checks);
            Check(!tracker.IsNewTrack("   \t\n ", "Artist"), "Blank title is ignored", ref checks);
            Check(!tracker.IsNewTrack("Song A", "Artist"), "Ignored reports do not reset the last track", ref checks);
            Check(tracker.IsNewTrack("Title only", null), "Missing artist is allowed", ref checks);
            Check(!tracker.IsNewTrack("Title only", ""), "Null and empty artist are the same track", ref checks);

            // Text cleaning.
            Check(NowPlayingTracker.CleanText(null) == string.Empty, "Null cleans to empty", ref checks);
            Check(NowPlayingTracker.CleanText("  a \t b\r\nc  ") == "a b c", "Whitespace collapses and trims", ref checks);
            Check(NowPlayingTracker.CleanText("a\u0000\u0007b") == "a b", "Control characters become one space", ref checks);
            Check(NowPlayingTracker.CleanText("Beyoncé — 夜に駆ける") == "Beyoncé — 夜に駆ける", "Unicode text is kept", ref checks);
            string longText = NowPlayingTracker.CleanText(new string('x', 1000));
            Check(longText.Length == NowPlayingTracker.TextLimit, "Long text is capped at the limit", ref checks);
            string emoji = new string('x', NowPlayingTracker.TextLimit - 1) + "\U0001F3B5";
            string cleanedEmoji = NowPlayingTracker.CleanText(emoji);
            Check(cleanedEmoji.Length <= NowPlayingTracker.TextLimit, "Capped text stays within the limit", ref checks);
            Check(!char.IsHighSurrogate(cleanedEmoji[cleanedEmoji.Length - 1]), "Truncation never leaves half a surrogate pair", ref checks);

            // Artwork addresses Game Bar may download.
            string[] allowed =
            {
                "https://i.ytimg.com/vi/abc/hqdefault.jpg",
                "https://lh3.googleusercontent.com/abc=w544-h544",
                "https://yt3.ggpht.com/abc",
                "https://i9.ytimg.com/vi/abc/maxres.jpg",
            };
            foreach (string uri in allowed)
            {
                Check(NowPlayingTracker.SafeArtworkUri(uri) != null, "Must allow " + uri, ref checks);
            }

            string[] rejected =
            {
                null,
                "",
                "http://i.ytimg.com/vi/abc/hqdefault.jpg",
                "https://i.ytimg.com:8443/vi/abc.jpg",
                "https://user:pass@lh3.googleusercontent.com/abc",
                "https://googleusercontent.com.evil.test/abc",
                "https://evilgoogleusercontent.com/abc",
                "https://ytimg.com.evil.test/abc",
                "https://example.com/cover.jpg",
                "file:///C:/Windows/win.ini",
                "ms-appx:///Assets/StoreLogo.png",
                "//i.ytimg.com/vi/abc.jpg",
                "not a url",
                "https://i.ytimg.com/" + new string('a', NowPlayingTracker.ArtworkUriLimit),
            };
            foreach (string uri in rejected)
            {
                Check(NowPlayingTracker.SafeArtworkUri(uri) == null, "Must reject " + (uri ?? "null"), ref checks);
            }

            return checks;
        }

        private static void Check(bool condition, string message, ref int checks)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Now-playing check failed: " + message);
            }

            checks++;
        }
    }
}
