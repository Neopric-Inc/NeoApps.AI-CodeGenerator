#!/usr/bin/env python3
"""Checks the frame of a running app (menu, header, footer, custom layout) at desktop, tablet and phone sizes.

usage: ./neoapps layout-check <App> [--url http://localhost:3100] [--pages /,/r/tasks] [--rtl] [--public /book]
Signs in as the app's admin (workspace/<App>/project.json) unless NEOAPPS_LAYOUT_USER / NEOAPPS_LAYOUT_PASSWORD are set,
runs the in-app check (window.__neoappsLayoutCheck) on each page and size, and saves a screenshot of each to
workspace/<App>/layout-check/. Writes report.json there. Exit code 1 when any page has an error.
Needs Playwright: pip install playwright && python3 -m playwright install chromium
"""
import argparse, asyncio, json, os, re, shutil, sys

SIZES = [("desktop", 1440, 900), ("tablet", 1024, 768), ("phone", 390, 844)]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("app")
    ap.add_argument("--url")
    ap.add_argument("--pages", default="")
    ap.add_argument("--public", default="", help="comma-separated public pages (no sign-in), e.g. /book")
    ap.add_argument("--rtl", action="store_true", help="also check right-to-left (Arabic)")
    a = ap.parse_args()
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    ws = os.path.join(root, "workspace", a.app)
    proj = {}
    try:
        proj = json.load(open(os.path.join(ws, "project.json")))
    except OSError:
        pass
    url = (a.url or (f"http://localhost:{proj['WebPort']}" if proj.get("WebPort") else "")).rstrip("/")
    if not url:
        print("No app address: pass --url (e.g. http://localhost:3100).", file=sys.stderr)
        return 2
    user = os.environ.get("NEOAPPS_LAYOUT_USER") or proj.get("AdminUsername")
    pwd = os.environ.get("NEOAPPS_LAYOUT_PASSWORD") or proj.get("AdminPassword")
    pages = [p for p in a.pages.split(",") if p] or default_pages(ws)
    public = [p for p in a.public.split(",") if p]
    try:
        from playwright.async_api import async_playwright  # noqa: F401
    except ImportError:
        print("Playwright is missing: pip install playwright && python3 -m playwright install chromium", file=sys.stderr)
        return 2
    out = os.path.join(ws, "layout-check")
    shutil.rmtree(out, ignore_errors=True)
    os.makedirs(out)
    report = asyncio.run(run(url, user, pwd, pages, public, ["en", "ar"] if a.rtl else [None], out))
    json.dump(report, open(os.path.join(out, "report.json"), "w"), indent=1)
    errors = sum(1 for r in report for i in r["issues"] if i.get("severity") == "error")
    warnings = sum(1 for r in report for i in r["issues"] if i.get("severity") != "error")
    for r in report:
        for i in r["issues"]:
            print(f"{i.get('severity','error'):7} {r['page']:<22} {r['size']:<7}{(' ' + r['lang']) if r['lang'] else ''}  {i.get('message')}{('  [' + i['element'] + ']') if i.get('element') else ''}")
    print(json.dumps({"checked": len(report), "errors": errors, "warnings": warnings, "screenshots": out}))
    return 1 if errors else 0


def default_pages(ws: str) -> list:
    """The dashboard and the first table in the menu."""
    pages = ["/"]
    try:
        cfg = json.load(open(os.path.join(ws, "ui.config.json")))
        for g in cfg.get("menu") or []:
            for item in g.get("items") or []:
                if not str(item).startswith("/"):
                    return pages + [f"/r/{item}"]
        sql = open(os.path.join(ws, "schema.sql")).read()
        m = re.search(r"CREATE TABLE\s+`?(\w+)", sql, re.I)
        if m:
            pages.append(f"/r/{m.group(1)}")
    except OSError:
        pass
    return pages


async def run(url, user, pwd, pages, public, langs, out):
    from playwright.async_api import async_playwright
    report = []
    async with async_playwright() as pw:
        try:
            browser = await pw.chromium.launch()
        except Exception:
            browser = await pw.chromium.launch(executable_path="/usr/bin/google-chrome", args=["--no-sandbox"])
        for lang in langs:
            for size, w, h in SIZES:
                ctx = await browser.new_context(viewport={"width": w, "height": h}, locale=("ar" if lang == "ar" else "en-US"))
                if lang:
                    await ctx.add_init_script(f"try{{localStorage.setItem('neoapps.language','{lang}')}}catch(e){{}}")
                page = await ctx.new_page()
                crashes = []
                page.on("pageerror", lambda e: crashes.append(str(e)))
                for p in public:
                    report.append(await check(page, url, p, size, lang, out, crashes))
                if pages and user and pwd:
                    await page.goto(f"{url}/login")
                    await page.wait_for_timeout(600)
                    await page.locator("input").nth(0).fill(user)
                    await page.locator("input[type=password]").fill(pwd)
                    await page.keyboard.press("Enter")
                    await page.wait_for_timeout(1500)
                    for p in pages:
                        report.append(await check(page, url, p, size, lang, out, crashes))
                await ctx.close()
        await browser.close()
    return report


async def check(page, url, path, size, lang, out, crashes):
    await page.goto(url + path + ((("&" if "?" in path else "?") + "lang=" + lang) if lang else ""))
    await page.wait_for_timeout(1800)
    res = await page.evaluate("window.__neoappsLayoutCheck ? window.__neoappsLayoutCheck() : null")
    name = re.sub(r"[^a-z0-9]+", "_", path.lower()).strip("_") or "home"
    shot = os.path.join(out, f"{name}_{size}{'_' + lang if lang else ''}.png")
    await page.screenshot(path=shot)
    issues = list(res["issues"]) if res else [{"severity": "error", "check": "loaded", "message": "The page didn't load the app (no layout check found). Is the address right and the app running?"}]
    issues += [{"severity": "error", "check": "crash", "message": f"Script error: {c[:200]}"} for c in crashes]
    crashes.clear()
    return {"page": path, "size": size, "lang": lang, "issues": issues, "regions": (res or {}).get("regions"), "screenshot": shot}


if __name__ == "__main__":
    sys.exit(main())
