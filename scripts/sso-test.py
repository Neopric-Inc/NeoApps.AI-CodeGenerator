#!/usr/bin/env python3
"""
Single sign-on test against a stand-in OpenID Connect provider (no real Microsoft or Google needed).

  python3 scripts/sso-test.py --api http://127.0.0.1:5100 --user admin --password <admin password>

Starts a provider on 127.0.0.1:5199 that signs ID tokens with its own RSA key, sets up SSO in the app (Development mode
lets http://localhost issuers in), then checks: unknown person refused; created with the default role; linked by email;
domain limit; deactivated member refused; tampered state refused; wrong nonce refused; SSO only blocks non-admin passwords
and keeps the admin's.
"""
import argparse, base64, http.cookiejar, json, secrets, sys, threading, time, urllib.parse, urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import jwt
from cryptography.hazmat.primitives.asymmetric import rsa

PORT = 5199
ISSUER = f"http://127.0.0.1:{PORT}"
KEY = rsa.generate_private_key(public_exponent=65537, key_size=2048)
KID = "test-key"
CLIENT_ID, CLIENT_SECRET = "neoapps-test-client", "s3cret-" + secrets.token_hex(8)
codes = {}            # code -> {nonce, challenge, redirect, claims}
NEXT = {"claims": {}, "nonce_override": None}


def b64u(n: int) -> str:
    b = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return base64.urlsafe_b64encode(b).rstrip(b"=").decode()


class Provider(BaseHTTPRequestHandler):
    def log_message(self, *a): pass

    def send_json(self, obj, status=200):
        body = json.dumps(obj).encode()
        self.send_response(status); self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)

    def do_GET(self):
        u = urllib.parse.urlparse(self.path)
        if u.path == "/.well-known/openid-configuration":
            return self.send_json({"issuer": ISSUER, "authorization_endpoint": ISSUER + "/authorize", "token_endpoint": ISSUER + "/token",
                                   "jwks_uri": ISSUER + "/jwks", "response_types_supported": ["code"], "subject_types_supported": ["public"],
                                   "id_token_signing_alg_values_supported": ["RS256"]})
        if u.path == "/jwks":
            pub = KEY.public_key().public_numbers()
            return self.send_json({"keys": [{"kty": "RSA", "kid": KID, "use": "sig", "alg": "RS256", "n": b64u(pub.n), "e": b64u(pub.e)}]})
        if u.path == "/authorize":
            q = dict(urllib.parse.parse_qsl(u.query))
            assert q["client_id"] == CLIENT_ID and q["code_challenge_method"] == "S256", q
            code = secrets.token_urlsafe(16)
            codes[code] = {"nonce": q["nonce"], "challenge": q["code_challenge"], "redirect": q["redirect_uri"], "claims": dict(NEXT["claims"])}
            self.send_response(302)
            self.send_header("Location", q["redirect_uri"] + "?" + urllib.parse.urlencode({"code": code, "state": q["state"]}))
            self.end_headers(); return
        self.send_json({"error": "not found"}, 404)

    def do_POST(self):
        n = int(self.headers.get("Content-Length", 0))
        form = dict(urllib.parse.parse_qsl(self.rfile.read(n).decode()))
        c = codes.pop(form.get("code"), None)
        import hashlib
        if not c or form.get("client_secret") != CLIENT_SECRET or form.get("redirect_uri") != c["redirect"] \
                or base64.urlsafe_b64encode(hashlib.sha256(form["code_verifier"].encode()).digest()).rstrip(b"=").decode() != c["challenge"]:
            return self.send_json({"error": "invalid_grant"}, 400)
        now = int(time.time())
        claims = {"iss": ISSUER, "aud": CLIENT_ID, "iat": now, "exp": now + 300, "nonce": NEXT["nonce_override"] or c["nonce"], **c["claims"]}
        tok = jwt.encode(claims, KEY, algorithm="RS256", headers={"kid": KID})
        self.send_json({"access_token": "x", "token_type": "Bearer", "id_token": tok})


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *a, **k): return None


def browser():
    jar = http.cookiejar.CookieJar()
    return jar, urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar), NoRedirect())


def get(opener, url):
    try:
        r = opener.open(url); return r.status, r.headers, r.read().decode()
    except urllib.error.HTTPError as e:
        return e.code, e.headers, e.read().decode()


def sso_sign_in(api, claims, tamper_state=False, nonce_override=None):
    """Runs the whole flow like a browser. Returns (final redirect location, cookie jar)."""
    NEXT["claims"], NEXT["nonce_override"] = claims, nonce_override
    jar, op = browser()
    cb = api + "/v1/api/public/sso/callback"
    s, h, _ = get(op, api + "/v1/api/public/sso/start?" + urllib.parse.urlencode({"callback": cb, "ui": api, "returnTo": "/r/tasks"}))
    assert s == 302, (s, _)
    s, h, _ = get(op, h["Location"])            # provider -> back to the app
    assert s == 302, s
    back = h["Location"]
    if tamper_state:
        back = back.replace("state=", "state=x")
    s, h, body = get(op, back)
    return (h.get("Location") if s == 302 else body), jar


def api_call(api, method, path, body=None, token=None, jar=None):
    req = urllib.request.Request(api + "/v1/api/" + path, method=method, data=json.dumps(body).encode() if body is not None else None,
                                 headers={"Content-Type": "application/json", **({"Authorization": "Bearer " + token} if token else {})})
    op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar)) if jar is not None else urllib.request.build_opener()
    try:
        r = op.open(req); t = r.read().decode(); return r.status, json.loads(t) if t else None
    except urllib.error.HTTPError as e:
        t = e.read().decode(); return e.code, (json.loads(t) if t.startswith("{") else t)


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--api", default="http://127.0.0.1:5100"); a.add_argument("--user", default="admin"); a.add_argument("--password", required=True)
    o = a.parse_args()
    srv = ThreadingHTTPServer(("127.0.0.1", PORT), Provider)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    ok = True

    def check(name, cond, detail=""):
        nonlocal ok
        print(("PASS " if cond else "FAIL ") + name + ("" if cond else f"  -> {detail}"))
        ok &= bool(cond)

    s, d = api_call(o.api, "POST", "Token", {"username": o.user, "password": o.password})
    admin = d["document"]["accessToken"]
    s, roles = api_call(o.api, "GET", "Access/roles", token=admin)
    role = next(r for r in (roles.get("document") if isinstance(roles, dict) else roles) if not r["is_admin"])
    base = {"enabled": True, "issuer": ISSUER, "client_id": CLIENT_ID, "client_secret": CLIENT_SECRET, "button_label": "Sign in with Test"}

    s, d = api_call(o.api, "PUT", "Access/sso", base, token=admin)
    check("admin saves settings (provider discovered)", s == 200 and d["enabled"] and d["has_secret"] and "client_secret" not in json.dumps(d), (s, d))
    s, d = api_call(o.api, "PUT", "Access/sso", {**base, "issuer": "http://127.0.0.1:1"}, token=admin)
    check("unreachable issuer refused", s == 400, (s, d))
    s, d = api_call(o.api, "PUT", "Access/sso", {**base, "default_role_id": 1}, token=admin)
    check("admin role as default refused", s == 400, (s, d))
    s, d = api_call(o.api, "GET", "public/sso")
    check("sign-in page sees the button", d == {"enabled": True, "label": "Sign in with Test", "ssoOnly": False}, d)

    u = secrets.token_hex(4)
    loc, _ = sso_sign_in(o.api, {"sub": "s-" + u, "email": f"newbie{u}@acme.test", "email_verified": True})
    check("unknown person refused without a default role", "sso_error=" in loc and "invite" in urllib.parse.unquote(loc), loc)

    api_call(o.api, "PUT", "Access/sso", {**base, "default_role_id": role["role_id"], "allowed_domains": "acme.test"}, token=admin)
    loc, jar = sso_sign_in(o.api, {"sub": "s-" + u, "email": f"newbie{u}@acme.test", "email_verified": True})
    s, me = api_call(o.api, "GET", "Access/me", jar=jar)
    check("new person created with the default role and signed in", loc.endswith("/r/tasks") and s == 200, (loc, s, me))
    loc2, jar2 = sso_sign_in(o.api, {"sub": "s-" + u, "email": f"newbie{u}@acme.test"})
    check("same person signs in again (linked by provider ID)", loc2.endswith("/r/tasks"), loc2)

    loc, _ = sso_sign_in(o.api, {"sub": "x-" + u, "email": f"someone{u}@other.test", "email_verified": True})
    check("other email domain refused", "sso_error=" in loc, loc)
    loc, _ = sso_sign_in(o.api, {"sub": "y-" + u, "email": f"fake{u}@acme.test", "email_verified": False})
    check("unverified email refused", "sso_error=" in loc, loc)
    loc, _ = sso_sign_in(o.api, {"sub": "s-" + u, "email": f"newbie{u}@acme.test"}, tamper_state=True)
    check("tampered state refused", "expired" in loc, loc)
    loc, _ = sso_sign_in(o.api, {"sub": "s-" + u, "email": f"newbie{u}@acme.test"}, nonce_override="wrong")
    check("wrong nonce refused", "sso_error=" in loc, loc)
    s, h, _ = get(browser()[1], o.api + "/v1/api/public/sso/start?" + urllib.parse.urlencode(
        {"callback": "https://evil.example/v1/api/public/sso/callback", "ui": o.api}))
    check("callback on another site refused", s == 400, s)

    # an existing member linked by sign-in email
    s, members = api_call(o.api, "GET", "Access/members", token=admin)
    mlist = members.get("document") if isinstance(members, dict) else members
    pw = "Passw0rd" + secrets.token_hex(3)
    s, d = api_call(o.api, "POST", "Access/members", {"username": f"maya{u}", "password": pw, "role_id": role["role_id"]}, token=admin)
    s, members = api_call(o.api, "GET", "Access/members", token=admin)
    maya = next(m for m in (members.get("document") if isinstance(members, dict) else members) if m["username"] == f"maya{u}")
    mid = maya.get("user_id") or maya.get("id")
    api_call(o.api, "PUT", f"Access/members/{mid}/email", {"email": f"maya{u}@acme.test"}, token=admin)
    loc, jar = sso_sign_in(o.api, {"sub": "m-" + u, "email": f"maya{u}@acme.test", "email_verified": True})
    s, me = api_call(o.api, "GET", "Access/me", jar=jar)
    check("existing member linked by sign-in email", loc.endswith("/r/tasks") and s == 200 and json.dumps(me).find(f"maya{u}") >= 0, (loc, me))

    # SSO only: non-admin password refused, admin keeps it
    api_call(o.api, "PUT", "Access/sso", {**base, "default_role_id": role["role_id"], "allowed_domains": "acme.test", "sso_only": True}, token=admin)
    time.sleep(0.5)
    s, d = api_call(o.api, "POST", "Token", {"username": f"maya{u}", "password": pw})
    check("SSO only: member's password refused", s == 403, (s, d))
    s, d = api_call(o.api, "POST", "Token", {"username": o.user, "password": o.password})
    check("SSO only: administrator keeps password", s == 200, (s, d))

    # deactivated member refused
    s, d = api_call(o.api, "PUT", f"Access/members/{mid}", {"isActive": 0, "role_id": role["role_id"]}, token=admin)
    loc, _ = sso_sign_in(o.api, {"sub": "m-" + u, "email": f"maya{u}@acme.test", "email_verified": True})
    check("deactivated member refused", "sso_error=" in loc, (s, d, loc))

    api_call(o.api, "PUT", "Access/sso", {**base, "enabled": False}, token=admin)
    s, d = api_call(o.api, "GET", "public/sso")
    check("turned off: no button", d.get("enabled") is False, d)
    srv.shutdown()
    print("ALL PASSED" if ok else "SOME CHECKS FAILED")
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
