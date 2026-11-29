#!/usr/bin/env python3
"""RoboOps acceptance test. Run on a FRESH RoboOps database (it adds members and changes records).

  ADMIN_U=<admin> ADMIN_P=<password> API=http://localhost:5100/v1/api python3 samples/robo-ops/acceptance-test.py

Checks the release gate (95% pass rate, Safety Lead only), approved-only deployments, who may close a safety stop,
read-only severity and test runs, incident numbering, the audit log of refusals, and the live room hearing a change
within a second. Needs Python 3.9+ only (no packages); the live check uses Node 22+ (built-in WebSocket) if present.
"""
import json, os, shutil, subprocess, sys, time, urllib.error, urllib.request

API = os.environ.get("API", "http://localhost:5100/v1/api").rstrip("/")
PW = "Passw0rd2026"
passed = failed = 0


def call(method, path, token=None, body=None):
    req = urllib.request.Request(API + path, method=method, data=json.dumps(body).encode() if body is not None else None,
                                 headers={"Content-Type": "application/json", **({"Authorization": "Bearer " + token} if token else {})})
    try:
        with urllib.request.urlopen(req) as r: return r.status, json.loads(r.read() or b"{}")
    except urllib.error.HTTPError as e:
        try: return e.code, json.loads(e.read() or b"{}")
        except Exception: return e.code, {}


def check(name, got, want):
    global passed, failed
    if got == want: passed += 1; print("PASS", name)
    else: failed += 1; print(f"FAIL {name}: got {got!r} want {want!r}")


def ok(resp): return resp[0] < 400 and resp[1].get("code") == 1
def refused(resp): return not ok(resp)
def token(u, p=PW): return call("POST", "/Token", body={"username": u, "password": p})[1]["document"]["accessToken"]
def rows(t, table): return call("GET", f"/{table}?page=1&itemsPerPage=500", t)[1].get("document", {}).get("records", [])
def get(t, table, id_): return call("GET", f"/{table}/{id_}", t)[1].get("document") or {}
def put(t, table, id_, **changes):
    r = get(ADMIN, table, id_); r.update(changes); return call("PUT", f"/{table}/{id_}", t, r)


ADMIN = token(os.environ["ADMIN_U"], os.environ["ADMIN_P"])
roles = {r["role_name"]: r["role_id"] for r in call("GET", "/Access/roles", ADMIN)[1]["document"]}
people = {"maria.ops": "Operator", "tom.test": "Test Engineer", "lena.ml": "ML Engineer", "sam.safety": "Safety Lead", "pat.pm": "Program Manager"}
for u, role in people.items():
    call("POST", "/Access/members", ADMIN, {"username": u, "password": PW, "role_id": roles[role], "tenant_id": 0})
OP, TE, ML, SL, PM = (token(u) for u in people)

models = {f"{m['model_name']} {m['version_label']}": m for m in rows(ADMIN, "Model_versions")}
nav24, grasp, nav23 = models["Navigation v2.4"]["model_version_id"], models["Grasp planner v0.9"]["model_version_id"], models["Navigation v2.3"]["model_version_id"]
flt04 = next(r["robot_id"] for r in rows(ADMIN, "Robots") if r["robot_code"] == "FLT-04")

# --- incidents: operators report, only a Safety Lead clears a safety stop
r = call("POST", "/Incidents", OP, {"robot_id": flt04, "title": "Pallet edge detected late in aisle 3", "severity": "Safety stop", "incident_status": "Open"})
check("operator reports a safety stop", ok(r), True)
inc = next(i for i in rows(ADMIN, "Incidents") if i["title"].startswith("Pallet edge"))
check("incident is numbered", inc["incident_number"], f"INC-{time.strftime('%Y')}-0001")
check("operator can't close it", refused(put(OP, "Incidents", inc["incident_id"], incident_status="Closed")), True)
r = put(TE, "Incidents", inc["incident_id"], incident_status="Closed")
check("test engineer can't close a safety stop", refused(r), True)
check("the refusal names the Safety Lead", "Safety Lead" in json.dumps(r[1]), True)
check("program manager can't close a safety stop", refused(put(PM, "Incidents", inc["incident_id"], incident_status="Closed")), True)
put(SL, "Incidents", inc["incident_id"], severity="Observation")
check("severity can't be downgraded", get(ADMIN, "Incidents", inc["incident_id"])["severity"], "Safety stop")

# --- releases: 95% pass rate and a Safety Lead
r = put(SL, "Model_versions", nav24, release_status="Approved")
check("approval below 95% is refused", refused(r), True)
check("the refusal gives the threshold", "95%" in json.dumps(r[1]), True)
check("ML engineer can't approve", refused(put(ML, "Model_versions", nav24, release_status="Approved")), True)
check("program manager can't approve", refused(put(PM, "Model_versions", nav24, release_status="Approved")), True)
put(ML, "Model_versions", nav24, pass_rate=99)
check("ML engineer can't change the pass rate", float(get(ADMIN, "Model_versions", nav24)["pass_rate"]), 91.5)
check("test engineer records a test run", ok(call("POST", "/Test_runs", TE, {"model_version_id": nav24, "suite": "Simulation regression", "scenarios": 1200, "passed": 1174, "result_status": "Passed", "run_date": time.strftime("%Y-%m-%d")})), True)
run = [x for x in rows(ADMIN, "Test_runs") if x["model_version_id"] == nav24][-1]
check("test runs can't be edited", refused(put(TE, "Test_runs", run["test_run_id"], passed=1200)), True)
check("test engineer updates the pass rate", ok(put(TE, "Model_versions", nav24, pass_rate=97.8)), True)
check("safety lead approves at 97.8%", ok(put(SL, "Model_versions", nav24, release_status="Approved")), True)

# --- deployments: approved versions only
r = call("POST", "/Deployments", SL, {"robot_id": flt04, "model_version_id": grasp, "deployed_on": time.strftime("%Y-%m-%d"), "deployment_status": "Active"})
check("a draft model can't be deployed", refused(r), True)
check("an approved model deploys", ok(call("POST", "/Deployments", SL, {"robot_id": flt04, "model_version_id": nav24, "deployed_on": time.strftime("%Y-%m-%d"), "deployment_status": "Active"})), True)
check("operator can't deploy", refused(call("POST", "/Deployments", OP, {"robot_id": flt04, "model_version_id": nav23, "deployed_on": time.strftime("%Y-%m-%d"), "deployment_status": "Active"})), True)

# --- live: a listener in room "fleet" hears the Safety Lead's clearance within a second
live_ms = None
if shutil.which("node"):
    body = get(ADMIN, "Incidents", inc["incident_id"]); body.update(incident_status="Closed", root_cause="Sensor recalibrated; reviewed with the operator.")
    js = r"""
const [url, watcher, actor, api, id, body] = process.argv.slice(1);
const ws = new WebSocket(url, { headers: { Authorization: "Bearer " + watcher } }); let t0 = 0;
ws.onmessage = async ev => { const m = JSON.parse(ev.data);
  if (m.t === "welcome") { t0 = Date.now(); await fetch(api + "/Incidents/" + id, { method: "PUT", headers: { "Content-Type": "application/json", Authorization: "Bearer " + actor }, body }); }
  if (m.t === "change" && m.table === "incidents" && String(m.id) === id) { console.log(Date.now() - t0); process.exit(0); } };
setTimeout(() => process.exit(1), 5000);"""
    out = subprocess.run(["node", "-e", js, API.replace("http", "ws", 1) + "/live/fleet", OP, SL, API, str(inc["incident_id"]), json.dumps(body)], capture_output=True, text=True)
    live_ms = int(out.stdout.strip()) if out.returncode == 0 and out.stdout.strip().isdigit() else None
    check("live room hears the change within 1 s", live_ms is not None and live_ms < 1000, True)
    print(f"  (signal arrived {live_ms} ms after the save started)")
else:
    check("safety lead clears the safety stop", ok(put(SL, "Incidents", inc["incident_id"], incident_status="Closed")), True)
check("safety stop is cleared", get(ADMIN, "Incidents", inc["incident_id"])["incident_status"], "Closed")

# --- audit
logs = rows(ADMIN, "Audit_logs")
check("refused approval is audited", any(l["action_code"] == "model_versions.denied" for l in logs), True)
check("refused clearance is audited", any(l["action_code"] == "incidents.denied" and l["actor_ref"] == "tom.test" for l in logs), True)
print(f"passed {passed}, failed {failed}")
sys.exit(1 if failed else 0)
