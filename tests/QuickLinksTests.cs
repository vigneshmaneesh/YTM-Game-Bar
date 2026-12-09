using System;
using System.Text.RegularExpressions;

namespace YouTubeMusicGameBar
{
    public static class QuickLinksTests
    {
        public static int Run()
        {
            int checks = 0;

            string[] tags = { "home", "explore", "library", "liked" };
            foreach (string tag in tags)
            {
                QuickLink link = QuickLinks.Find(tag);
                Check(link != null, "Quick link exists: " + tag, ref checks);
                Check(link.FallbackUri.Scheme == Uri.UriSchemeHttps, tag + " falls back over HTTPS", ref checks);
                Check(MusicOrigin.IsMusicOrigin(link.FallbackUri.AbsoluteUri), tag + " falls back to music.youtube.com", ref checks);
                Check(link.IsShowing(link.FallbackUri.AbsoluteUri), tag + " recognises its own fallback page", ref checks);
                // The browse id is spliced into a script, so it must be a plain identifier.
                Check(Regex.IsMatch(link.BrowseId, "^[A-Za-z0-9_]+$"), tag + " has a plain browse id", ref checks);
                string script = link.BuildInPageNavigationScript();
                Check(script.Contains("'" + link.BrowseId + "'"), tag + " script carries its browse id", ref checks);
                Check(script.Contains("location.origin !== 'https://music.youtube.com'"), tag + " script checks the origin", ref checks);
                Check(script.Contains("window.top !== window"), tag + " script runs only in the top frame", ref checks);
                Check(!string.IsNullOrEmpty(link.Name), tag + " has a display name", ref checks);
            }

            Check(QuickLinks.Find(null) == null, "Missing tag finds nothing", ref checks);
            Check(QuickLinks.Find("HOME") == null, "Tags are case-sensitive", ref checks);
            Check(QuickLinks.Find("https://evil.test/") == null, "Arbitrary text finds nothing", ref checks);

            QuickLink home = QuickLinks.Find("home");
            QuickLink library = QuickLinks.Find("library");
            QuickLink liked = QuickLinks.Find("liked");
            Check(home.IsShowing("https://music.youtube.com/"), "Home matches the root", ref checks);
            Check(!home.IsShowing("https://music.youtube.com/library"), "Home does not match Library", ref checks);
            Check(!home.IsShowing("https://music.youtube.com/?cbrd=1"), "Home with a query is a different page", ref checks);
            Check(library.IsShowing("https://music.youtube.com/library"), "Library matches /library", ref checks);
            Check(!library.IsShowing("https://music.youtube.com/library/playlists"), "Library sub-pages are not the landing page", ref checks);
            Check(liked.IsShowing("https://music.youtube.com/browse/VLLM"), "Liked music matches its in-page address", ref checks);
            Check(liked.IsShowing("https://music.youtube.com/playlist?list=LM"), "Liked music matches its playlist address", ref checks);
            Check(!liked.IsShowing("https://music.youtube.com/playlist?list=LM2"), "Other playlists do not match", ref checks);
            Check(!library.IsShowing("https://evil.test/library"), "Other sites never match", ref checks);
            Check(!library.IsShowing("http://music.youtube.com/library"), "Plain HTTP never matches", ref checks);
            Check(!library.IsShowing(null), "Missing source never matches", ref checks);

            return checks;
        }

        private static void Check(bool condition, string message, ref int checks)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Quick-link check failed: " + message);
            }

            checks++;
        }
    }
}
