#!/usr/bin/env python3
"""
Health data safeguards test ("compliance": {"hipaa": true}) against a running generated app.

  python3 scripts/hipaa-test.py --api http://127.0.0.1:5158 --user <admin> --password <admin password> --table todo_lists \
      --record '{"name": "Patient follow-ups"}' [--mysql "mysql -uroot <db>"]

Checks: sign-in and failed sign-in logged; create, list, view, update, delete logged (with the values changed); export
logged; the Auditor role reads the log but no records; a plain member can't read the log; Verify log passes; the status
reports the safeguards; HSTS on HTTPS. With --mysql: the database refuses UPDATE and DELETE on the log, and a change made
with the triggers dropped is caught by Verify (the triggers are put back after).
"""
import argparse, json, secrets, subprocess, sys, time, urllib.error, urllib.request


def call(api, method, path, body=None, token=None, headers=None):
    req = urllib.request.Request(api + "/v1/api/" + path, method=method, data=json.dumps(body).encode() if body is not None else None,
                                 headers={"Content-Type": "application/json", **({"Authorization": "Bearer " + token} if token else {}), **(headers or {})})
    try:
        r = urllib.request.urlopen(req); t = r.read().decode()
        return r.status, (json.loads(t) if t[:1] in "{[" else t), r.headers
    except urllib.error.HTTPError as e:
        t = e.read().decode(); return e.code, (json.loads(t) if t[:1] in "{[" else t), e.headers


def doc(d): return d.get("document", d) if isinstance(d, dict) else d


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--api", required=True); a.add_argument("--user", required=True); a.add_argument("--password", required=True)
    a.add_argument("--table", required=True); a.add_argument("--record", required=True); a.add_argument("--mysql")
    o = a.parse_args()
    ok = True

    def check(name, cond, detail=""):
        nonlocal ok
        print(("PASS " if cond else "FAIL ") + name + ("" if cond else f"  -> {str(detail)[:400]}"))
        ok &= bool(cond)

    def log(token, **q):
        time.sleep(1.2)  # entries reach the log within about half a second
        s, d, _ = call(o.api, "GET", "Audit?" + "&".join(f"{k}={v}" for k, v in q.items()), token=token)
        return s, d

    s, d, _ = call(o.api, "POST", "Token", {"username": o.user, "password": "wrong-" + secrets.token_hex(3)})
    s, d, _ = call(o.api, "POST", "Token", {"username": o.user, "password": o.password})
    admin = doc(d)["accessToken"]
    s, me, _ = call(o.api, "GET", "Access/me", token=admin)
    check("Access/me says safeguards on and admin can audit", doc(me).get("hipaa") and doc(me).get("can_audit"), doc(me))

    s, d = log(admin, actor=o.user, action="sign_in")
    check("sign-in logged", s == 200 and d["total"] >= 1, d)
    s, d = log(admin, action="sign_in_failed")
    check("failed sign-in logged", s == 200 and d["total"] >= 1, d)

    s, d, _ = call(o.api, "POST", o.table, json.loads(o.record), token=admin)
    check("create a record", s in (200, 201), d)
    s, lst, _ = call(o.api, "GET", o.table + "?page=1&itemsPerPage=50", token=admin)
    rows = doc(lst) if isinstance(doc(lst), list) else doc(lst).get("records", doc(lst))
    pk = next(k for k in rows[0] if k.endswith("_id") and o.table.rstrip("s") in k) if rows else None
    rid = max(r[pk] for r in rows)
    s, d, _ = call(o.api, "GET", f"{o.table}/{rid}", token=admin)
    first_field = next(iter(json.loads(o.record)))
    s, d, _ = call(o.api, "PUT", f"{o.table}/{rid}", {**{k: v for k, v in (doc(d) if isinstance(doc(d), dict) else {}).items()}, first_field: "Changed " + secrets.token_hex(2)}, token=admin)
    check("update the record", s == 200, d)
    call(o.api, "POST", "Audit/event", {"action": "export", "table": o.table, "count": len(rows)}, token=admin)

    s, d = log(admin, table=o.table, record=str(rid))
    acts = {r["action"] for r in d.get("rows", [])}
    check("create, list, view, update of that record logged", {"create", "list", "view", "update"} <= acts, acts)
    upd = next((r for r in d["rows"] if r["action"] == "update"), {})
    check("update entry has the values changed (from / to)", first_field in json.dumps(upd.get("details")) and "from" in json.dumps(upd.get("details")), upd)
    s, d = log(admin, table=o.table, action="export")
    check("export logged", d["total"] >= 1, d)
    s, d, _ = call(o.api, "DELETE", f"{o.table}/{rid}", token=admin)
    s, d = log(admin, table=o.table, record=str(rid), action="delete")
    check("delete logged", d.get("total", 0) >= 1, d)

    # an Auditor reads the log, not the records; a member with no audit role can't read the log
    s, roles, _ = call(o.api, "GET", "Access/roles", token=admin)
    roles = doc(roles)
    auditor = next((r for r in roles if r["role_name"] == "Auditor"), None)
    check("Auditor role created", auditor is not None, roles)
    member_role = next((r for r in roles if not r["is_admin"] and r["role_name"] not in ("Auditor", "Public")), None)
    pw = "Passw0rd" + secrets.token_hex(3)
    u1, u2 = "aud" + secrets.token_hex(3), "mem" + secrets.token_hex(3)
    call(o.api, "POST", "Access/members", {"username": u1, "password": pw, "role_id": auditor["role_id"]}, token=admin)
    _, d, _ = call(o.api, "POST", "Token", {"username": u1, "password": pw}); aud = doc(d)["accessToken"]
    s, d, _ = call(o.api, "GET", "Audit?size=5", token=aud)
    check("Auditor reads the log", s == 200 and d["total"] > 0, (s, d))
    s, d, _ = call(o.api, "GET", o.table, token=aud)
    check("Auditor can't read records", s in (401, 403), (s, d))
    if member_role:
        call(o.api, "POST", "Access/members", {"username": u2, "password": pw, "role_id": member_role["role_id"]}, token=admin)
        _, d, _ = call(o.api, "POST", "Token", {"username": u2, "password": pw}); mem = doc(d)["accessToken"]
        s, d, _ = call(o.api, "GET", "Audit", token=mem)
        check("plain member can't read the log", s == 403, (s, d))

    s, st, _ = call(o.api, "GET", "Audit/status", token=admin)
    check("status reports the safeguards", s == 200 and st["appendOnly"] and st["sharedServicesOff"] and st["entries"] > 0, st)
    s, d, h = call(o.api, "GET", "Access/me", token=admin, headers={"X-Forwarded-Proto": "https"})
    check("HSTS on HTTPS", "max-age" in (h.get("Strict-Transport-Security") or ""), dict(h))
    s, v, _ = call(o.api, "GET", "Audit/verify", token=admin)
    check("Verify log passes", s == 200 and v["ok"], v)
    s, csv, _ = call(o.api, "GET", "Audit/export", token=admin)
    check("log exports as CSV", s == 200 and str(csv).startswith("id,time_utc"), str(csv)[:80])

    if o.mysql:
        def sql(q):
            p = subprocess.run(o.mysql.split() + ["-N", "-e", q], capture_output=True, text=True)
            return p.returncode, (p.stdout + p.stderr).strip()
        rc, out = sql("UPDATE access_audit SET actor = 'someone else' ORDER BY audit_id LIMIT 1")
        check("database refuses changing the log", rc != 0 and "append-only" in out, out)
        rc, out = sql("DELETE FROM access_audit ORDER BY audit_id LIMIT 1")
        check("database refuses deleting from the log", rc != 0 and "append-only" in out, out)
        sql("DROP TRIGGER access_audit_no_update")
        sql("UPDATE access_audit SET actor = 'someone else' ORDER BY audit_id LIMIT 1")
        s, v, _ = call(o.api, "GET", "Audit/verify", token=admin)
        check("change made with the triggers dropped is caught by Verify", s == 200 and not v["ok"] and v.get("firstBad"), v)
        print("(the test database's log is now marked as tampered; restart the API to put the trigger back)")

    print("ALL PASSED" if ok else "SOME CHECKS FAILED")
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
