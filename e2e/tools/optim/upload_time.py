# Optimisation (06): admin upload timing (story 7, admin of seed/DevAdmin on 127.0.0.1:5016). usage: python3 -I upload_time.py photo.jpg [...]
# Times one multipart upload of the heavy photos to story 7 through the admin (login + CSRF).
import http.client, re, sys, time, urllib.parse, uuid
jar = {}
def req(method, path, body=None, ctype=None):
    c = http.client.HTTPConnection("127.0.0.1", 5016, timeout=600)
    h = {"Cookie": "; ".join(f"{k}={v}" for k, v in jar.items())} if jar else {}
    if ctype: h["Content-Type"] = ctype
    c.request(method, path, body=body, headers=h); r = c.getresponse(); data = r.read()
    for k, v in r.getheaders():
        if k.lower() == "set-cookie":
            n, val = v.split(";")[0].split("=", 1); jar[n] = val
    return r.status, r.getheader("Location"), data.decode("utf-8", "replace")
csrf = lambda html: re.search(r'name="__csrf" value="([^"]+)"', html).group(1)
_, _, h = req("GET", "/admin/connexion")
st, loc, _ = req("POST", "/admin/connexion", urllib.parse.urlencode({"__csrf": csrf(h), "email": "admin@chouk.test", "password": "TestPassw0rd-Long!"}), "application/x-www-form-urlencoded")
assert st == 302 or st == 303, st
_, _, h = req("GET", "/admin/histoires/7/modifier")
b = uuid.uuid4().hex; parts = [f'--{b}\r\nContent-Disposition: form-data; name="__csrf"\r\n\r\n{csrf(h)}\r\n'.encode()]
for f in sys.argv[1:]:
    parts.append(f'--{b}\r\nContent-Disposition: form-data; name="files"; filename="p.jpg"\r\nContent-Type: image/jpeg\r\n\r\n'.encode() + open(f, "rb").read() + b"\r\n")
body = b"".join(parts) + f"--{b}--\r\n".encode()
t = time.time(); st, loc, _ = req("POST", "/admin/histoires/7/images", body, f"multipart/form-data; boundary={b}")
print(f"{len(sys.argv)-1} photo(s), {len(body)/1e6:.1f} Mo : {st} {loc} en {time.time()-t:.1f} s")
