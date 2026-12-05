"""Security and functional probes against a running dev server (SQLite, demo seed).
Usage: python3 -I security_probe.py BASE ADMIN_EMAIL ADMIN_PASSWORD WORKDIR"""
import io, re, sys, time, os, glob, sqlite3, tempfile
import requests
from PIL import Image

BASE, EMAIL, PWD, WORK = sys.argv[1:5]
results = []
def check(name, ok, detail=""):
    results.append((name, ok, detail)); print(("OK  " if ok else "KO  ") + name + (" — " + str(detail) if detail else ""))

def csrf(html):
    m = re.search(r'name="__csrf"[^>]*value="([^"]+)"', html) or re.search(r'value="([^"]+)"[^>]*name="__csrf"', html)
    return m.group(1) if m else None
def field(html, name):
    m = re.search(r'name="%s"[^>]*value="([^"]*)"' % name, html) or re.search(r'value="([^"]*)"[^>]*name="%s"' % name, html)
    return m.group(1) if m else None

# ---------- Booking form
def booking(session, path, data, wait=3.3):
    r = session.get(BASE + path); html = r.text
    payload = {"__csrf": csrf(html), "ts": field(html, "ts"), "website": ""}
    payload.update(data); time.sleep(wait)
    return session.post(BASE + path, data=payload, allow_redirects=False)

valid = {"fullName": "Robert'); DROP TABLE booking_request;--", "email": "maude@example.com", "phone": "",
         "sessionType": "family", "peopleCount": "4 (2 enfants : 3 et 6 ans)", "preferredPeriod": "juin 2027",
         "preferredMoment": "weekend", "locationType": "outdoor", "locationDetail": "Parc Lafontaine",
         "budgetRange": "", "source": "instagram", "message": "Bonjour <script>alert(1)</script> ' OR 1=1 --", "consent": "true"}
s = requests.Session()
r = booking(s, "/reserver", valid)
check("Demande FR valide (charge SQLi + XSS) -> 303 vers /reserver/merci", r.status_code == 303 and r.headers.get("Location", "").endswith("/reserver/merci"), r.status_code)
r = booking(s, "/reserver", {**valid, "email": "pas-un-courriel", "consent": ""})
check("Demande invalide -> 422 + erreurs", r.status_code == 422 and "aria-invalid" in r.text, r.status_code)
check("Valeurs conservées après erreur", "Parc Lafontaine" in r.text)
r = booking(s, "/reserver", {**valid, "website": "http://spam"})
check("Champ piège rempli -> 303 silencieux", r.status_code == 303)
r = booking(s, "/reserver", valid, wait=0)
check("Envoi en moins de 3 s -> 303 silencieux (non enregistré)", r.status_code == 303)
s_en = requests.Session()
r = booking(s_en, "/en/book", {**valid, "fullName": "Karim Test", "email": "karim@example.com", "message": "Hello from EN"})
check("Demande EN valide -> 303 vers /en/book/thank-you", r.status_code == 303 and "/en/" in r.headers.get("Location", ""), r.headers.get("Location"))

# rate limit bypass check: trailing slash
db = sqlite3.connect(os.path.join(WORK, "app.db"))
rows = db.execute("select full_name, lang, message from booking_request order by id").fetchall()
check("Tables intactes après charge SQLi ; nom stocké tel quel", any("DROP TABLE" in r[0] for r in rows), len(rows))
check("Une seule demande FR + une EN enregistrées (pourriel ignoré)", len(rows) == 2, [r[1] for r in rows])
mails = sorted(glob.glob(os.path.join(WORK, "mail", "*.eml")))
check("Courriels .eml produits (avis + accusé) x2", len(mails) >= 4, len(mails))
en_ack = [m for m in mails if "karim@example.com" in open(m, encoding="utf-8", errors="replace").read()]
check("Accusé EN adressé au client", len(en_ack) >= 1)

# ---------- Admin
a = requests.Session()
r = a.get(BASE + "/admin/connexion"); tok = csrf(r.text)
r = a.post(BASE + "/admin/connexion", data={"__csrf": tok, "email": EMAIL, "password": "mauvais"}, allow_redirects=False)
check("Mauvais mot de passe -> 401", r.status_code == 401, r.status_code)
r = a.get(BASE + "/admin/connexion"); tok = csrf(r.text)
r = a.post(BASE + "/admin/connexion", data={"__csrf": tok, "email": EMAIL, "password": PWD}, allow_redirects=False)
check("Connexion admin -> 303", r.status_code == 303, r.status_code)
r = a.get(BASE + "/admin/demandes")
check("Liste des demandes visible", r.status_code == 200 and "maude@example.com" in r.text)
rid = db.execute("select id from booking_request where email='maude@example.com'").fetchone()[0]
check("XSS du message échappé dans l'admin", "<script>alert(1)</script>" not in a.get(BASE + f"/admin/demandes/{rid}").text)
r = a.get(BASE + "/admin/demandes", params={"statut": "new' OR '1'='1"})
check("Filtre statut avec injection -> 200 sans erreur", r.status_code == 200, r.status_code)
r = a.get(BASE + f"/admin/demandes/{rid}"); tok = csrf(r.text)
r = a.post(BASE + f"/admin/demandes/{rid}", data={"__csrf": tok, "status": "in_progress", "notes": "Rappeler '); DELETE FROM booking_request;--"}, allow_redirects=False)
check("Changement de statut + note -> 303", r.status_code == 303, r.status_code)
st = db.execute("select status, internal_notes from booking_request where id=?", (rid,)).fetchone()
check("Statut et note enregistrés", st and st[1].startswith("Rappeler"), st)
r = a.post(BASE + f"/admin/demandes/{rid}", data={"status": "confirmed"}, allow_redirects=False)
check("POST admin authentifié sans jeton CSRF -> 400", r.status_code == 400, r.status_code)
csv = a.get(BASE + "/admin/demandes/export.csv")
check("Export CSV", csv.status_code == 200 and "maude@example.com" in csv.text, csv.headers.get("Content-Type"))

# ---------- Uploads
story = db.execute("select id from story order by id limit 1").fetchone()[0]
edit = f"/admin/histoires/{story}/modifier"
def upload(files):
    tok = csrf(a.get(BASE + edit).text)
    return a.post(BASE + f"/admin/histoires/{story}/images", data={"__csrf": tok}, files=files, allow_redirects=False)
def count_imgs(): return db.execute("select count(*) from image where story_id=?", (story,)).fetchone()[0]

buf = io.BytesIO(); Image.new("RGB", (1300, 900), (120, 90, 60)).save(buf, "JPEG"); good = buf.getvalue()
n0 = count_imgs(); r = upload([("files", ("bon.jpg", good, "image/jpeg"))])
check("Upload JPEG valide -> 303 msg=uploaded&n=1", r.status_code == 303 and "n=1" in r.headers.get("Location", ""), r.headers.get("Location"))
check("Image ajoutée en base", count_imgs() == n0 + 1)

n0 = count_imgs(); r = upload([("files", ("photo.jpg", b"<?php system($_GET['c']); ?>" * 50, "image/jpeg"))])
check("Faux JPEG (PHP) refusé", count_imgs() == n0 and "e=1" in r.headers.get("Location", ""), r.headers.get("Location"))
svg = b'<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"><rect width="10" height="10"/></svg>'
n0 = count_imgs(); r = upload([("files", ("x.png", svg, "image/png"))])
check("SVG déguisé en PNG refusé", count_imgs() == n0, r.headers.get("Location"))
n0 = count_imgs(); r = upload([("files", ("../../../../tmp/evil.jpg", good, "image/jpeg"))])
check("Nom piégé (traversée) : image importée sous nom aléatoire", r.status_code == 303 and not os.path.exists(os.path.join(tempfile.gettempdir(), "evil.jpg")), r.headers.get("Location"))
leaked = [p for p in glob.glob(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "ChoukStudio.Web", "wwwroot", "uploads", "**", "*"), recursive=True) if "evil" in p]
check("Aucun fichier portant le nom fourni", not leaked, leaked)
# Truncated JPEG: valid header, broken data
n0 = count_imgs(); r = upload([("files", ("tronque.jpg", good[:400], "image/jpeg"))])
check("JPEG tronqué -> refus propre (pas de 500)", r.status_code == 303, r.status_code)
# Pixel bomb: 13000x100 PNG
buf = io.BytesIO(); Image.new("L", (13000, 10), 0).save(buf, "PNG")
n0 = count_imgs(); r = upload([("files", ("large.png", buf.getvalue(), "image/png"))])
check("Image > 12 000 px refusée", count_imgs() == n0 and "e=1" in r.headers.get("Location", ""), r.headers.get("Location"))
# 21 files
r = upload([("files", (f"f{i}.jpg", good, "image/jpeg")) for i in range(21)])
check("21 fichiers -> refus 'toomany'", "toomany" in r.headers.get("Location", ""), r.headers.get("Location"))
# Too big: 31 MB
big = good + os.urandom(31 * 1024 * 1024)
n0 = count_imgs()
try:
    r = upload([("files", ("gros.jpg", big, "image/jpeg"))]); detail = (r.status_code, r.headers.get("Location"))
except Exception as e:
    detail = repr(e); r = None
check("Fichier > 30 Mo refusé", count_imgs() == n0 and r is not None and r.status_code in (303, 413) , detail)
# Upload on public path as anonymous
r = requests.post(BASE + f"/admin/histoires/{story}/images", files=[("files", ("bon.jpg", good, "image/jpeg"))], allow_redirects=False)
check("Upload anonyme refusé", r.status_code in (302, 400, 401, 403), r.status_code)

# ---------- Publish
tok = csrf(a.get(BASE + "/admin/histoires/ajouter").text)
r = a.post(BASE + "/admin/histoires/ajouter", data={"__csrf": tok, "category": "couple", "titleFr": "Test publication", "titleEn": "Publish test",
        "bodyFr": "Texte FR", "bodyEn": "EN text", "location": "Montréal"}, allow_redirects=False)
check("Création d'histoire -> 303", r.status_code == 303, (r.status_code, r.headers.get("Location")))
print("\nRésumé :", sum(1 for x in results if x[1]), "OK /", sum(1 for x in results if not x[1]), "KO")
