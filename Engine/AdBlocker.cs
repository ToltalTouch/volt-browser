namespace Volt;

public static class AdBlocker
{
    public static readonly string[] AdDomains =
    [
        "googlesyndication.com",
        "googleadservices.com",
        "adservice.google.com",
        "doubleclick.net",
        "amazon-adsystem.com",
        "adnxs.com",
        "rubiconproject.com",
        "pubmatic.com",
        "openx.net",
        "criteo.com",
        "criteo.net",
        "taboola.com",
        "outbrain.com",
        "mgid.com",
        "revcontent.com",
        "teads.tv",
        "sharethrough.com",
        "indexww.com",
        "casalemedia.com",
        "contextweb.com",
        "33across.com",
        "yieldmo.com",
        "smartadserver.com",
        "advertising.com",
        "adroll.com",
        "quantserve.com",
        "scorecardresearch.com",
        "moatads.com",
        "adsafeprotected.com",
        "bidswitch.net",
        "demdex.net",
        "krxd.net",
        "bluekai.com",
        "rlcdn.com",
        "tapad.com",
        "media.net",
        "zemanta.com",
        "adcolony.com",
        "applovin.com",
        "unityads.unity3d.com",
        "vungle.com",
        "inmobi.com",
        "chartboost.com",
        "flurry.com",
        "appsflyer.com",
        "adjust.com",
        "propellerads.com",
        "popads.net",
        "popcash.net",
        "exoclick.com",
        "juicyads.com",
        "trafficjunky.net",
        "adsterra.com",
        "hilltopads.net",
        "adform.net",
        "undertone.com",
        "triplelift.com",
        "sovrn.com",
        "lijit.com",
        "spotxchange.com",
        "springserve.com",
        "innovid.com",
        "serving-sys.com",
        "sizmek.com",
        "flashtalking.com",
        "adtechus.com",
        "turn.com",
        "getadmiral.com",
        "blockthrough.com"
    ];

    static readonly HashSet<string> AdDomainSet = new(AdDomains, StringComparer.OrdinalIgnoreCase);

    public static bool IsAdDomain(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        string host = uri.Host;
        if (string.IsNullOrEmpty(host)) return false;

        int dot = 0;
        while (true)
        {
            string candidate = dot == 0 ? host : host[dot..];
            if (AdDomainSet.Contains(candidate)) return true;
            int nextDot = host.IndexOf('.', dot + 1);
            if (nextDot < 0) break;
            dot = nextDot + 1;
        }
        return false;
    }

    public static string BuildPageScript(bool blockAds, bool ignoreAdblockWarnings)
    {
        if (!blockAds) return "";

        string antiAdblockPart = ignoreAdblockWarnings ? """
            try {
                Object.defineProperty(window, 'canRunAds', { get: () => true, set: () => {}, configurable: true });
                Object.defineProperty(window, 'isAdBlockActive', { get: () => false, set: () => {}, configurable: true });
                Object.defineProperty(window, 'adBlockEnabled', { get: () => false, set: () => {}, configurable: true });
                window.google_ad_status = 1;
                if (!window.adsbygoogle) {
                    window.adsbygoogle = { loaded: true, push: function() {} };
                }
                const noopDetector = {
                    onDetected: function() { return this; },
                    onNotDetected: function(cb) { try { if (typeof cb === 'function') cb(); } catch {} return this; },
                    check: function() { return false; },
                    setOption: function() { return this; }
                };
                window.blockAdBlock = noopDetector;
                window.fuckAdBlock = noopDetector;
                window.sniffAdBlock = noopDetector;
                window.FuckAdBlock = function() { return noopDetector; };
                window.BlockAdBlock = function() { return noopDetector; };
            } catch {}

            const antiAdblockPhrases = [
                'bloqueador de anúncios', 'bloqueador de anuncios',
                'desative seu adblock', 'desative o adblock',
                'desabilite seu bloqueador', 'detectamos um bloqueador',
                'disable your ad blocker', 'disable your adblocker',
                'turn off your ad blocker', 'turn off adblock',
                'adblock detected', 'ad blocker detected',
                'please disable adblock', 'whitelist our site'
            ];

            function dismissAntiAdblockOverlays() {
                try {
                    const candidates = document.querySelectorAll('div, section, aside, dialog, [role="dialog"], [class*="adblock"], [id*="adblock"], [class*="fc-ab"], [class*="admiral"]');
                    for (const el of candidates) {
                        if (!el || el === document.body || el === document.documentElement) continue;
                        const style = window.getComputedStyle(el);
                        const isOverlay = style.position === 'fixed' || style.position === 'sticky' || parseInt(style.zIndex || '0', 10) >= 999 || el.getAttribute('role') === 'dialog' || el.tagName === 'DIALOG';
                        if (!isOverlay) continue;
                        const text = (el.innerText || '').toLowerCase();
                        if (text.length > 0 && text.length < 1800 && antiAdblockPhrases.some(p => text.includes(p))) {
                            el.style.setProperty('display', 'none', 'important');
                            el.style.setProperty('visibility', 'hidden', 'important');
                            el.remove();
                            document.documentElement.style.setProperty('overflow', 'auto', 'important');
                            if (document.body) {
                                document.body.style.setProperty('overflow', 'auto', 'important');
                                document.body.classList.remove('modal-open', 'no-scroll', 'overflow-hidden');
                            }
                        }
                    }
                } catch {}
            }

            let scheduled = false;
            function scheduleDismiss() {
                if (scheduled) return;
                scheduled = true;
                setTimeout(() => { scheduled = false; dismissAntiAdblockOverlays(); }, 250);
            }

            if (document.readyState === 'loading') {
                document.addEventListener('DOMContentLoaded', dismissAntiAdblockOverlays, { once: true });
            } else {
                dismissAntiAdblockOverlays();
            }
            window.addEventListener('load', () => {
                dismissAntiAdblockOverlays();
                setTimeout(dismissAntiAdblockOverlays, 1200);
            }, { once: true });

            try {
                const obs = new MutationObserver(scheduleDismiss);
                obs.observe(document.documentElement, { childList: true, subtree: true });
            } catch {}
        """ : "";

        return $$"""
            (() => {
                if (window.__voltAdBlockApplied) return;
                window.__voltAdBlockApplied = true;
                try {
                    const style = document.createElement('style');
                    style.id = 'volt-adblock-css';
                    style.textContent = `
                        ins.adsbygoogle,
                        [id^="google_ads_iframe"],
                        [id^="div-gpt-ad"],
                        [data-google-query-id],
                        iframe[src*="doubleclick.net"],
                        iframe[src*="googlesyndication.com"],
                        .taboola-widget,
                        [id^="taboola-"],
                        .OUTBRAIN,
                        [data-widget-id*="outbrain"],
                        .mgid-widget {
                            display: none !important;
                        }
                    `;
                    (document.head || document.documentElement).appendChild(style);
                } catch {}
                {{antiAdblockPart}}
            })();
        """;
    }
}
