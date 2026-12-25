using System;

namespace Vexus.Viewer.World
{
    /// <summary>The ads' links (v6 Phase 5; kam, 2026-12-09: "make the ads clickable ... open a
    /// target blank url with all securiyt ocnsideration in a new page (not tab)"): only an absolute
    /// `https` address with a host is opened; anything else (`javascript:`, `data:`, `http:`, a
    /// relative path, credentials in the address) is no link.</summary>
    public static class AdLinks
    {
        /// <summary>Every ad spot's link for now (kam, 2026-12-10: "also all ad spots must be
        /// clickable, all open https://www.google.com for now."), whatever it shows.</summary>
        public const string ForNow = "https://www.google.com";

        public static string Safe(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
            if (u.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(u.Host)) return null;
            if (!string.IsNullOrEmpty(u.UserInfo)) return null;
            return u.AbsoluteUri;
        }
    }
}
