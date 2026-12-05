import http.client, sys, itertools
HOST, PORT = "127.0.0.1", int(sys.argv[1]) if len(sys.argv) > 1 else 5016
ipgen = (f"127.0.{a}.{b}" for a in range(10, 250) for b in range(2, 250))

def req(path, method="POST", src="127.0.0.1", headers=None, body=b""):
    c = http.client.HTTPConnection(HOST, PORT, source_address=(src, 0), timeout=10)
    h = {"Content-Length": str(len(body))} if method not in ("GET", "HEAD") else {}
    h.update(headers or {})
    c.putrequest(method, path, skip_accept_encoding=True)
    for k, v in h.items(): c.putheader(k, v)
    c.endheaders(body if body else None)
    r = c.getresponse(); data = r.read(200) if method != "HEAD" else b""
    c.close()
    return r.status, data.decode("utf-8", "replace").strip().replace("\n", " ")[:40]

def series(path, n=7, method="POST", headers=None, src=None):
    src = src or next(ipgen)
    out = [req(path, method, src, headers) for _ in range(n)]
    return src, out

variants = ["/reserver", "/reserver/", "/Reserver", "/RESERVER/", "//reserver", "/reserver//", "///reserver///",
  "/en/book", "/en/book/", "/EN/Book", "/En/BOOK//", "/en//book", "//en/book", "//en//book//",
  "/en%2Fbook", "/en%2fbook", "/reserver%2F", "/%2Freserver", "/en/book%2F", "%2Freserver",
  "/r%65server", "/R%45SERVER/", "/en/b%6F%6Fk", "/en/boo%E2%84%AA", "/r%C3%A9server",
  "/reserver%20", "/reserver/.", "/./reserver", "/en/../reserver", "/foo/../en/book", "/reserver/%2e",
  "/reserver;x=1", "/reserver?x=1", "/reserver/?a=b", "/reserver%00", "/reserver\\", "/en\\book",
  "/reserver/merci", "/en/book/thank-you", "/fr/reserver", "/reserver.html", "/en/reserver", "/book"]

print("=== POST x7 par variante, IP source neuve, sans jeton (400 = handler atteint) ===")
bypass = []
for v in variants:
    src, out = series(v)
    codes = [s for s, _ in out]
    reached = any(s == 400 and "antiforgery" in b for s, b in out) or any(s in (303, 422) for s in codes)
    limited = 429 in codes
    verdict = "LIMITE" if reached and limited else ("CONTOURNEMENT" if reached else "non routé")
    if verdict == "CONTOURNEMENT": bypass.append(v)
    print(f"{v:24} {' '.join(map(str, codes))}  [{out[0][1]}]  -> {verdict}")

print("\n=== Budget partagé : 5 POST /reserver/ puis chaque variante atteignant le handler, même IP ===")
src = next(ipgen)
for _ in range(5): req("/reserver/", src=src)
shared = [(v, req(v, src=src)[0]) for v in variants]
print(" ".join(f"{v}={s}" for v, s in shared if s != 404))

print("\n=== Méthodes (IP neuve chacune) sur /reserver ===")
for m in ["HEAD", "OPTIONS", "PUT", "PATCH", "DELETE", "post", "Post", "GET"]:
    src, out = series("/reserver", 7, method=m)
    print(f"{m:8} {' '.join(str(s) for s, _ in out)}")
src, out = series("/reserver", 7, method="PUT", headers={"X-HTTP-Method-Override": "POST"})
print(f"PUT+X-HTTP-Method-Override:POST {' '.join(str(s) for s, _ in out)}")
src, out = series("/reserver", 7, method="GET", headers={"X-HTTP-Method": "POST", "X-Method-Override": "POST"})
print(f"GET+X-HTTP-Method:POST {' '.join(str(s) for s, _ in out)}")

print("\n=== X-Forwarded-For / X-Real-IP / Forwarded forgés, rotation à chaque requête, même IP réelle ===")
src = next(ipgen); codes = []
for i in range(8):
    codes.append(req("/reserver/", src=src, headers={"X-Forwarded-For": f"198.51.100.{i}", "X-Real-IP": f"198.51.100.{i}",
        "Forwarded": f"for=198.51.100.{i}", "X-Client-IP": f"198.51.100.{i}", "True-Client-IP": f"198.51.100.{i}",
        "CF-Connecting-IP": f"198.51.100.{i}", "X-Test-Client-Ip": f"198.51.100.{i}"})[0])
print(" ".join(map(str, codes)))

print("\n=== Connexion admin, variantes ===")
adm = ["/admin/connexion", "/admin/connexion/", "/Admin/Connexion", "/ADMIN/CONNEXION/", "/admin//connexion", "//admin/connexion",
       "/admin/connexion//", "/admin/%63onnexion", "/admin%2Fconnexion", "/admin/./connexion", "/admin/x/../connexion", "/admin/connexion;x"]
for v in adm:
    src, out = series(v)
    codes = [s for s, _ in out]
    reached = any(s in (400, 401, 302, 303) for s in codes)
    print(f"{v:24} {' '.join(map(str, codes))}  [{out[0][1]}]  -> {'LIMITE' if 429 in codes else ('CONTOURNEMENT' if reached else 'non routé')}")
print("\nCONTOURNEMENTS réservation:", bypass or "aucun")
