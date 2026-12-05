import http.client, os, tempfile, re, sys, time, urllib.parse, http.cookies
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 5016
class C:
    def __init__(s, src): s.src, s.jar = src, {}
    def do(s, method, path, body=None, headers=None):
        c = http.client.HTTPConnection("127.0.0.1", PORT, source_address=(s.src, 0), timeout=15)
        h = dict(headers or {})
        if s.jar: h["Cookie"] = "; ".join(f"{k}={v}" for k, v in s.jar.items())
        if body is not None:
            body = urllib.parse.urlencode(body).encode(); h["Content-Type"] = "application/x-www-form-urlencoded"; h["Content-Length"] = str(len(body))
        c.putrequest(method, path, skip_accept_encoding=True)
        for k, v in h.items(): c.putheader(k, v)
        c.endheaders(body)
        r = c.getresponse(); data = r.read().decode("utf-8", "replace")
        for k, v in r.getheaders():
            if k.lower() == "set-cookie":
                m = http.cookies.SimpleCookie(v)
                for n, morsel in m.items(): s.jar[n] = morsel.value
        c.close(); return r.status, r.getheader("Location"), data
    def tokens(s, page):
        st, _, html = s.do("GET", page)
        csrf = re.search(r'name="__csrf" value="([^"]+)"', html) or re.search(r'value="([^"]+)"[^>]*name="__csrf"', html)
        ts = re.search(r'name="ts" value="([^"]+)"', html) or re.search(r'value="([^"]+)"[^>]*name="ts"', html)
        return csrf.group(1), (ts.group(1) if ts else None)

mode = sys.argv[2]
if mode == "login":
    for i, v in enumerate(sys.argv[3:]):
        c = C(f"127.0.200.{i+2}"); csrf, _ = c.tokens("/admin/connexion")
        codes = [c.do("POST", v, {"__csrf": csrf, "email": "personne@inexistant.test", "password": "mauvais-mdp"})[0] for _ in range(7)]
        print(f"{v:26} {' '.join(map(str, codes))}")
elif mode == "booking":
    src, path, n = sys.argv[3], sys.argv[4], int(sys.argv[5])
    c = C(src); out = []
    csrf, ts = c.tokens("/reserver"); time.sleep(3.3)
    for i in range(n):
        st, loc, html = c.do("POST", path, {"__csrf": csrf, "ts": ts, "website": "", "fullName": f"Reval {path} {i}", "email": f"reval{i}@example.com",
            "phone": "", "sessionType": "family", "peopleCount": "3", "preferredPeriod": "printemps", "preferredMoment": "weekend",
            "locationType": "outdoor", "locationDetail": "", "budgetRange": "", "source": "", "message": "Test de revalidation", "consent": "true"})
        out.append(f"{st}{'->'+loc if loc else ''}")
    print(path, " ".join(out))
elif mode == "fields":
    # fields src path k=v ...  (one submission, prints status + error snippet)
    src, path = sys.argv[3], sys.argv[4]
    c = C(src); csrf, ts = c.tokens("/reserver" if not path.startswith("/en") else "/en/book"); time.sleep(3.2)
    base = {"__csrf": csrf, "ts": ts, "website": "", "fullName": "Reval Champs", "email": "champs@example.com", "sessionType": "couple",
            "preferredPeriod": "été", "message": "Test", "consent": "true", "budgetRange": "", "source": ""}
    for kv in sys.argv[5:]:
        k, v = kv.split("=", 1); base[k] = v.replace("{5000b}", "b" * 5000)
    st, loc, html = c.do("POST", path, base)
    out = os.path.join(tempfile.gettempdir(), "reval"); os.makedirs(out, exist_ok=True)
    open(os.path.join(out, "last.html"), "w", encoding="utf-8").write(html)
    errs = re.findall(r'id="(?:err|error)-[^"]*"[^>]*>([^<]+)<', html) or re.findall(r'class="[^"]*(?:field-error|error-summary)[^"]*"[^>]*>(.*?)</', html, re.S)
    msg = re.sub(r"<[^>]+>|\s+", " ", " | ".join(errs))[:140]
    print(f"{' '.join(sys.argv[5:])[:45]:45} -> {st}{' '+loc if loc else ''} {msg}")
