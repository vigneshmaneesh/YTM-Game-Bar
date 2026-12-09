using System;

namespace YouTubeMusicGameBar
{
    // The fixed destinations of the Home menu. Kept free of WinRT so the plain
    // .NET test script can exercise it. Destinations come only from this list,
    // never from the page.
    internal sealed class QuickLink
    {
        internal QuickLink(string tag, string name, string browseId, string fallbackPath, params string[] pagePaths)
        {
            Tag = tag;
            Name = name;
            BrowseId = browseId;
            FallbackUri = new Uri(new Uri("https://" + MusicOrigin.Host + "/"), fallbackPath);
            PagePaths = pagePaths;
        }

        internal string Tag { get; }
        internal string Name { get; }

        // YouTube Music's own id for the page, as its navigation menu uses it.
        internal string BrowseId { get; }

        // A normal full-page address, used when in-page navigation is not available.
        internal Uri FallbackUri { get; }

        // Path and query of the page once it is showing, in either form.
        internal string[] PagePaths { get; }

        // Asks YouTube Music's own router to open the page inside the current
        // document, exactly as its navigation menu does, so a playing song keeps
        // playing. Returns false where the router is missing, so the caller can
        // fall back to a full navigation.
        internal string BuildInPageNavigationScript()
        {
            return "(() => { " +
                "if (window.top !== window || location.origin !== 'https://" + MusicOrigin.Host + "') return false; " +
                "const app = document.querySelector('ytmusic-app'); " +
                "if (!app) return false; " +
                "app.dispatchEvent(new CustomEvent('yt-navigate', { bubbles: true, composed: true, " +
                "detail: { endpoint: { browseEndpoint: { browseId: '" + BrowseId + "' } } } })); " +
                "return true; })()";
        }

        internal bool IsShowing(string source)
        {
            Uri current;
            if (!MusicOrigin.IsMusicOrigin(source) || !Uri.TryCreate(source, UriKind.Absolute, out current))
            {
                return false;
            }

            string pathAndQuery = current.PathAndQuery;
            foreach (string path in PagePaths)
            {
                if (string.Equals(pathAndQuery, path, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal static class QuickLinks
    {
        internal static readonly QuickLink[] All =
        {
            new QuickLink("home", "Home", "FEmusic_home", "/", "/"),
            new QuickLink("explore", "Explore", "FEmusic_explore", "/explore", "/explore"),
            new QuickLink("library", "Library", "FEmusic_library_landing", "/library", "/library"),
            new QuickLink("liked", "Liked music", "VLLM", "/playlist?list=LM", "/playlist?list=LM", "/browse/VLLM"),
        };

        internal static QuickLink Find(string tag)
        {
            foreach (QuickLink link in All)
            {
                if (string.Equals(link.Tag, tag, StringComparison.Ordinal))
                {
                    return link;
                }
            }

            return null;
        }
    }
}
