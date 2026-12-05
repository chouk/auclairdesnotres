"""Crawls the public site from / and /en, checks every internal link and asset."""
import re, sys, urllib.request, urllib.error
from html.parser import HTMLParser
from urllib.parse import urljoin, urlparse

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5016"

class P(HTMLParser):
    def __init__(self):
        super().__init__(); self.links = []; self.assets = []; self.h1 = 0; self.lang = None; self.title = None; self._t = False
        self.alts_missing = 0; self.hreflang = []; self.canonical = None; self.desc = None
    def handle_starttag(self, tag, a):
        a = dict(a)
        if tag == "html": self.lang = a.get("lang")
        if tag == "a" and a.get("href"): self.links.append(a["href"])
        if tag in ("img", "script") and a.get("src"): self.assets.append(a["src"])
        if tag == "img" and "alt" not in a: self.alts_missing += 1
        if tag == "source" and a.get("srcset"):
            self.assets += [s.strip().split(" ")[0] for s in a["srcset"].split(",")]
        if tag == "img" and a.get("srcset"):
            self.assets += [s.strip().split(" ")[0] for s in a["srcset"].split(",")]
        if tag == "link" and a.get("href"):
            rel = a.get("rel", "")
            if rel in ("stylesheet", "icon", "preload", "manifest", "apple-touch-icon"): self.assets.append(a["href"])
            if rel == "alternate" and a.get("hreflang"): self.hreflang.append((a["hreflang"], a["href"]))
            if rel == "canonical": self.canonical = a["href"]
        if tag == "meta" and a.get("name") == "description": self.desc = a.get("content")
        if tag == "h1": self.h1 += 1
        if tag == "title": self._t = True
    def handle_data(self, d):
        if self._t: self.title = (self.title or "") + d
    def handle_endtag(self, tag):
        if tag == "title": self._t = False

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *a, **k): return None
opener = urllib.request.build_opener(NoRedirect)

def get(url):
    try:
        r = opener.open(url, timeout=20); return r.status, r.read(), r.headers
    except urllib.error.HTTPError as e:
        return e.code, e.read(), e.headers

seen, queue, broken, pages, checked_assets = set(), ["/", "/en"], [], {}, {}
while queue:
    path = queue.pop(0)
    if path in seen: continue
    seen.add(path)
    st, body, hd = get(BASE + path)
    if st in (301, 302, 303, 307, 308):
        loc = urlparse(urljoin(BASE + path, hd["Location"])).path
        pages[path] = (st, None); queue.append(loc); continue
    pages[path] = (st, None)
    if st != 200: broken.append((path, st, "page")); continue
    if "text/html" not in hd.get("Content-Type", ""): continue
    p = P(); p.feed(body.decode("utf-8", "replace"))
    pages[path] = (st, p)
    for href in p.links:
        u = urlparse(urljoin(BASE + path, href))
        if u.scheme in ("mailto", "tel"): continue
        if u.netloc and u.netloc != urlparse(BASE).netloc: continue
        if u.path.startswith("/admin"): continue
        if u.path not in seen: queue.append(u.path)
    for a in p.assets:
        u = urlparse(urljoin(BASE + path, a))
        if u.netloc != urlparse(BASE).netloc: continue
        key = u.path + ("?" + u.query if u.query else "")
        if key not in checked_assets:
            checked_assets[key] = get(BASE + key)[0]
            if checked_assets[key] != 200: broken.append((key, checked_assets[key], "asset on " + path))

print(f"Pages visitées : {len(pages)} ; ressources vérifiées : {len(checked_assets)}")
for path, (st, p) in sorted(pages.items()):
    if p: print(f"{st} {path} lang={p.lang} h1={p.h1} imgSansAlt={p.alts_missing} hreflang={len(p.hreflang)} canon={'o' if p.canonical else 'N'} desc={'o' if p.desc else 'N'} | {p.title}")
    else: print(f"{st} {path}")
print("CASSÉS :", broken if broken else "aucun")
