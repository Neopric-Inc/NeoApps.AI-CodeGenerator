"""Builds the NeoApps.AI site pages from one shared header/footer.

Run from the repo root: python3 scripts/build_website.py
Edit the page bodies below, then rebuild; the HTML files are what GitHub Pages serves.
"""
import html as html_lib
import json
import os
import re
from html import escape
from pathlib import Path

import home_sections  # home page animations (hub, app wall, feature slider)

ROOT = Path(__file__).resolve().parent.parent / "website"
CLOUD_URL = "https://cloud.neoapps.ai/mcp"
SIGNUP_URL = "https://cloud.neoapps.ai/signup"
# Software Factory: products, guided setup, custom builds and maintenance (a NeoApps app on its own domain)
FACTORY = "https://appsfactory.neoapps.io"
FACTORY_LINKS = [
    (FACTORY + "/outlet?src=neoapps.ai&from=menu", "Factory Outlet", "Finished business apps to buy and remix"),
    (FACTORY + "/guided-setup?src=neoapps.ai&from=menu", "Guided Setup, from US$499", "Build it with an expert beside you"),
    (FACTORY + "/talk-to-us?kind=custom&src=neoapps.ai&from=menu", "Order a custom application", "We build it to your specification"),
    (FACTORY + "/talk-to-us?kind=maintenance&src=neoapps.ai&from=menu", "Hosting and maintenance", "We keep it running and up to date"),
    (FACTORY + "/join-factory?src=neoapps.ai&from=menu", "Join the factory", "Build apps for NeoApps customers"),
    (FACTORY + "/purchases", "My purchases", "Download what you bought"),
]


def factory_url(path, **params):
    """A Factory link that says where the visitor came from (src, from, recipe); the Factory reads kind and product."""
    from urllib.parse import urlencode
    q = urlencode({**params, "src": "neoapps.ai"})
    return f"{FACTORY}{path}{'&' if '?' in path else '?'}{q}"
_RECIPES = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "recipes.json"), encoding="utf-8"))
RECIPES, RECIPE_COLLECTIONS = _RECIPES["recipes"], _RECIPES["collections"]
DEV_BUILD_INSTRUCTIONS = "Shared build instructions: Inspect the NeoApps repository, README, and relevant docs/ files if they are available; if only the hosted Cloud MCP is connected, inspect its available tools and Cloud guidance instead. Ask me focused discovery questions, then show a blueprint covering roles, data, screens, workflows, permissions, integrations, acceptance checks, and risks; wait for my approval before generating. Use the repository's supported stack and preserve existing data and migration safety when working locally. Enforce permissions in the backend, use synthetic demo data, and record important changes. Treat AI output as advisory, cite source documents for extracted facts, and require authorized human approval for consequential decisions or external actions. Do not invent platform features or integrations: mock unavailable connections and list them as follow-up work. Ask whether I want a local/self-hosted build or managed NeoApps Cloud. For local builds, build and show the app locally first. For managed deployment, guide me to add the connector https://cloud.neoapps.ai/mcp (Claude: one click from https://claude.ai/directory/neoapps; ChatGPT: one click from its plugin directory, https://chatgpt.com/plugins/plugin_asdk_app_6b0db58b86148191b5df4f2601617e38; Codex: codex mcp add neoapps --url https://cloud.neoapps.ai/mcp; Gemini: Connectors → + Custom, then type @NeoApps Cloud in a chat) and create my account there, explain the plans (Free for up to 2 apps with no card; Starter US$15/month for 3 apps; Business US$99/month for 30 apps; hosting and database included; see https://neoapps.ai/pricing.html), and wait for my approval before publishing. Use the region the service offers (US today), verify the returned status, and share the actual app URL. Never ask me for passwords, card numbers or API keys in this chat; AI keys are added on the NeoApps AI settings page. Keep source and application definitions in my Git repository where the selected flow supports it; explain runtime model/API charges separately."
GITHUB = "https://github.com/Neopric-Inc/NeoApps.AI-CodeGenerator"
CHATGPT_URL = "https://chatgpt.com/plugins/plugin_asdk_app_6b0db58b86148191b5df4f2601617e38"

EXTRA_CSS = """
    .dropdown { position: relative; }
    .dropdown > button { background: none; border: 0; font: inherit; color: inherit; cursor: pointer; padding: 6px 0; }
    .dropdown-menu { display: none; position: absolute; top: 100%; left: -14px; min-width: 260px; padding: 8px;
      background: #121317; border: 1px solid #2a2d33; border-radius: 12px; box-shadow: 0 24px 60px rgba(0,0,0,.5); z-index: 40; }
    .dropdown:hover .dropdown-menu, .dropdown:focus-within .dropdown-menu { display: block; }
    .dropdown-menu a { display: block; padding: 8px 12px; border-radius: 8px; color: var(--soft); }
    .dropdown-menu .menu-group { display: block; padding: 10px 12px 4px; color: var(--faint); font-size: .72rem; font-weight: 600; text-transform: uppercase; letter-spacing: .08em; }
    .dropdown-menu .menu-sep { display: block; height: 1px; margin: 6px 8px; background: #2a2d33; }
    .dropdown-menu a:hover { background: #1a1c21; color: var(--ink); }
    .nav-links a[aria-current="page"], .dropdown > button[aria-current="page"] { color: var(--ink); }
    .faq details { border-bottom: 1px solid var(--line); padding: 18px 0; }
    .faq summary { cursor: pointer; font-weight: 500; font-size: 1.04rem; }
    .faq p { color: var(--muted); margin: 10px 0 0; }
    .video-frame video { width: 100%; height: 100%; display: block; object-fit: cover; background: #000; }
    .video-copy ul { color: var(--muted); margin: 12px 0 16px; padding-left: 18px; }
    .video-copy li { margin-bottom: 6px; }
    .hero .trust { justify-content: center; margin-top: 32px; }
    .hero-video { max-width: 960px; margin: 32px auto 0; border-radius: 14px; overflow: hidden; box-shadow: 0 18px 50px rgba(15, 23, 42, .18); }
    .hero h1, .hero .lede { text-wrap: balance; }
    .bridge { margin: -8px 0 28px; color: var(--soft); font-size: 1.02rem; }
"""

SOCIAL = [
    ("LinkedIn", "https://www.linkedin.com/showcase/96656535/",
     '<path d="M20.45 20.45h-3.56v-5.57c0-1.33-.03-3.04-1.85-3.04-1.85 0-2.14 1.45-2.14 2.94v5.67H9.35V9h3.41v1.56h.05c.48-.9 1.64-1.85 3.37-1.85 3.6 0 4.27 2.37 4.27 5.46v6.28zM5.34 7.43a2.06 2.06 0 1 1 0-4.13 2.06 2.06 0 0 1 0 4.13zM7.12 20.45H3.56V9h3.56v11.45zM22.22 0H1.77C.79 0 0 .77 0 1.73v20.54C0 23.23.79 24 1.77 24h20.45c.98 0 1.78-.77 1.78-1.73V1.73C24 .77 23.2 0 22.22 0z"/>'),
    ("YouTube", "https://www.youtube.com/@NeoAppsAI",
     '<path d="M23.5 6.2a3 3 0 0 0-2.1-2.1C19.5 3.6 12 3.6 12 3.6s-7.5 0-9.4.5A3 3 0 0 0 .5 6.2 31 31 0 0 0 0 12a31 31 0 0 0 .5 5.8 3 3 0 0 0 2.1 2.1c1.9.5 9.4.5 9.4.5s7.5 0 9.4-.5a3 3 0 0 0 2.1-2.1A31 31 0 0 0 24 12a31 31 0 0 0-.5-5.8zM9.6 15.6V8.4l6.3 3.6-6.3 3.6z"/>'),
    ("X", "https://x.com/NeoApps_AI",
     '<path d="M18.9 1.2h3.7l-8 9.2L24 22.8h-7.4l-5.8-7.6-6.6 7.6H.5l8.6-9.8L0 1.2h7.6l5.2 6.9 6.1-6.9zm-1.3 19.4h2L6.5 3.3H4.3l13.3 17.3z"/>'),
]


def social_icons(cls):
    return f'<span class="{cls}">' + "".join(
        f'<a href="{u}" target="_blank" rel="noopener" aria-label="NeoApps.AI on {n}" title="{n}"><svg viewBox="0 0 24 24" width="16" height="16" fill="currentColor" aria-hidden="true">{d}</svg></a>'
        for n, u, d in SOCIAL) + "</span>"


NAV = [
    ("index.html", "Home", None),
    ("how-it-works.html", "How it works", None),
    ("use-cases.html", "Use cases", [
        ("#group", "Client and regulated portals"),
        ("use-cases.html#professional", "Accounting and professional services"),
        ("use-cases.html#legal", "Legal"),
        ("use-cases.html#healthcare", "Healthcare and research"),
        ("use-cases.html#insurance", "Insurance"),
        ("#group", "Field and physical operations"),
        ("use-cases.html#field", "Field operations and compliance"),
        ("use-cases.html#manufacturing", "Manufacturing and quality"),
        ("use-cases.html#robotics", "Robotics and automation"),
        ("use-cases.html#property", "Property and real estate"),
        ("#group", "Data and live operations"),
        ("use-cases.html#live", "Live boards, maps and 3D floor plans"),
        ("use-cases.html#on-device", "On-device AI: camera, voice and sound"),
        ("use-cases.html#education", "Education"),
        ("use-cases.html#public", "Nonprofit and government"),
        ("#sep", ""),
        ("recipes.html", "All recipes"),
    ]),
    ("recipes.html", "Recipes", None),
    (FACTORY + "/", "Software Factory", [(h, l + " ↗") for h, l, _ in FACTORY_LINKS]),
    ("pricing.html", "Pricing", None),
    ("docs.html", "Docs", None),
    ("developers.html", "Developers", [
        ("developers.html#open-source", "Open source"),
        ("developers.html#local", "Run it locally"),
        ("developers.html#rules", "Data rules"),
        ("developers.html#extend", "Extend it"),
        ("security.html", "Security"),
        (GITHUB, "GitHub ↗"),
    ]),
]


def header(current):
    items = []
    mobile = []
    for href, label, sub in NAV:
        cur = ' aria-current="page"' if href == current else ""
        mobile.append(f'<a href="{href}"{cur}>{label}</a>')
        if sub:
            links = "".join('<span class="menu-group">' + l + '</span>' if h == "#group" else '<span class="menu-sep"></span>' if h == "#sep"
                            else f'<a href="{h}">{l}</a>' for h, l in sub)
            items.append(f'<div class="dropdown"><button type="button"{cur} onclick="location.href=\'{href}\'">{label} ▾</button>'
                         f'<div class="dropdown-menu">{links}</div></div>')
        else:
            items.append(f'<a href="{href}"{cur}>{label}</a>')
    connect_current = ' aria-current="page"' if current == "get-started.html" else ""
    items.append(social_icons("social"))
    items.append(f'<a class="button small" href="{SIGNUP_URL}">Start free</a>')
    security_current = ' aria-current="page"' if current == "security.html" else ""
    mobile.append(f'<a href="security.html"{security_current}>Security</a>')
    mobile.append(f'<a href="get-started.html"{connect_current}>Setup guide</a>')
    mobile.append(f'<a href="{SIGNUP_URL}">Start free</a>')
    mobile.append(social_icons("social mobile-social"))
    return f"""  <header class="topbar">
    <nav class="nav wrap" aria-label="Main navigation">
      <a class="brand" href="index.html" aria-label="NeoApps.AI home"><span class="brand-mark">N</span>NeoApps.AI</a>
      <div class="nav-links">{''.join(items)}</div>
      <details class="mobile-nav">
        <summary>Menu</summary>
        <div class="mobile-nav-links">{''.join(mobile)}</div>
      </details>
    </nav>
  </header>"""


FOOTER = f"""  <footer>
    <div class="wrap footer-row">
      <a class="brand" href="index.html"><span class="brand-mark">N</span>NeoApps.AI</a>
      <span>Custom software, built by your AI, owned by you.</span>
      <div class="footer-links"><a href="how-it-works.html">How it works</a><a href="get-started.html">Assistant setup guide</a><a href="recipes.html">Recipes</a><a href="pricing.html">Pricing</a><a href="{FACTORY}/">Software Factory</a><a href="docs.html">Docs</a><a href="developers.html">Developers</a><a href="about.html">About</a><a href="compare.html">Compare</a><a href="security.html">Security</a><a href="connector.html">Connector</a><a href="privacy.html">Privacy</a><a href="terms.html">Terms</a><a href="llms.txt">For agents</a><a href="{GITHUB}">GitHub</a><a href="mailto:info@neopric.com">Contact</a></div>
      {social_icons("social")}
    </div>
  </footer>"""


SITE = "https://neoapps.ai/"
PAGES = []  # every page written, for sitemap.xml


def strip_tags(s):
    return re.sub(r"\s+", " ", html_lib.unescape(re.sub(r"<[^>]+>", "", s))).strip()


def faq_ld(pairs):
    """FAQPage structured data from (question, answer-html) pairs."""
    return {"@type": "FAQPage", "mainEntity": [
        {"@type": "Question", "name": strip_tags(q), "acceptedAnswer": {"@type": "Answer", "text": strip_tags(a)}} for q, a in pairs]}


def faq_html(pairs, style=""):
    st = f' style="{style}"' if style else ""
    return f'        <div class="faq"{st}>' + "".join(f"<details><summary>{q}</summary><p>{a}</p></details>" for q, a in pairs) + "</div>"


def page(file, title, description, body, scripts=("assets/site.js",), ld=None):
    js = "".join(f'\n  <script src="{s}"></script>' for s in scripts)
    url = SITE if file == "index.html" else SITE + file
    PAGES.append(url)
    ld_html = ""
    if ld:
        graph = ld if isinstance(ld, list) else [ld]
        data = json.dumps({"@context": "https://schema.org", "@graph": graph}, ensure_ascii=False, indent=1).replace("</", "<\\/")
        ld_html = f'\n  <script type="application/ld+json">\n{data}\n  </script>'
    head_extra = f"""
  <link rel="canonical" href="{url}">
  <meta property="og:type" content="website">
  <meta property="og:site_name" content="NeoApps.AI">
  <meta property="og:title" content="{title}">
  <meta property="og:description" content="{description}">
  <meta property="og:url" content="{url}">
  <meta property="og:image" content="{SITE}icon-512.png">
  <meta name="twitter:card" content="summary">{ld_html}"""
    html = f"""<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="theme-color" content="#0b0c0e">
  <link rel="icon" href="favicon.ico" sizes="any">
  <link rel="icon" href="favicon.svg" type="image/svg+xml">
  <link rel="apple-touch-icon" href="apple-touch-icon.png">
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap">
  <meta name="description" content="{description}">
  <title>{title}</title>{head_extra}
  <link rel="stylesheet" href="assets/site.css">
  <style>{EXTRA_CSS}  </style>
</head>
<body>
{header(file)}
  <main id="top">
{body}
  </main>
{FOOTER}{js}
</body>
</html>
"""
    (ROOT / file).write_text(html.replace("@@CHATGPT_URL@@", CHATGPT_URL))


def prompt_box(text, label="Copy prompt"):
    return (f'<div class="prompt-box"><pre class="copy-text">{text}</pre><div class="copy-row"><span class="copy-status" aria-live="polite"></span>'
            f'<button class="button secondary small copy-button" type="button">{label}</button></div></div>')


def section(id_, kicker, heading, intro, inner, white=False, first=False):
    cls = "section white" if white else "section"
    idattr = f' id="{id_}"' if id_ else ""
    kicker_html = f'          <div class="kicker">{kicker}</div>\n' if kicker else ""
    intro_html = f"          <p>{intro}</p>\n" if intro else ""
    tag = "h1" if first else "h2"
    return f"""    <section class="{cls}"{idattr}>
      <div class="wrap">
        <div class="section-heading">
{kicker_html}          <{tag}>{heading}</{tag}>
{intro_html}        </div>
{inner}
      </div>
    </section>
"""


def cards(items, cls="include", grid="includes"):
    return f'        <div class="{grid}">' + "".join(f'<article class="{cls}"><h3>{h}</h3><p>{p}</p></article>' for h, p in items) + "</div>"


INCLUDES = [
    ("Sign-in and roles", "Your team and your customers each get the right access."),
    ("People see only their own", "Customers see their records. Staff see their work."),
    ("Approvals that lock", "Submitted means submitted. Only approvers change it."),
    ("Audit trail", "Who changed what, and when. Every time."),
    ("Automatic numbers", "INV-2026-00001, by the rules you set."),
    ("Dashboard", "The numbers you run the business on."),
    ("AI that drafts", "It reads documents and proposes. People approve."),
    ("Changes keep your data", "Add a field or a step. Nothing is lost."),
    ("Share a form", "Like Google Forms: applications with a resume, requests, sign-ups. Anyone with the link, or members only."),
    ("Invite by email", "People join from the email with no password, and sign in later with a code."),
]

INDUSTRIES = [
    ("healthcare", "Healthcare and research", [
        ("Patient intake portal", "Clinics, physiotherapy and clinical research intake, with forms, documents and consent."),
        ("Mental health intake and monitoring", "Private practice and campus counselling: intake, check-ins, follow-ups."),
        ("Research data collection", "Study participants, visits, structured data and review status."),
    ]),
    ("legal", "Legal", [
        ("Legal intake and case portal", "Personal injury, medical assessments and legal aid: intake, documents, deadlines."),
        ("Contract review and approvals", "Requests, versions and sign-off, with AI answers about clauses."),
        ("Matter and deadline tracker", "Matters, tasks, court dates and who's on each."),
    ]),
    ("professional", "Accounting and professional services", [
        ("Audit engagements", "Client engagements from planning to sign-off, a client document portal, AI-drafted findings."),
        ("Requests and approvals", "Purchases, time off, IT and expenses. Submit, approve, lock, report."),
        ("R&D tax credit claims (SR&ED)", "Collect project evidence, timesheets and expenses; prepare claims for review."),
        ("Grant applications", "Applications, reviewers, scoring and decisions."),
        ("Hiring and internships", "Post a job, share an apply link with resume upload, get an email for every application, let AI score candidates."),
        ("Personal finance", "Client financial health for advisors and credit unions."),
    ]),
    ("field", "Field operations and compliance", [
        ("Field service", "Dispatch, work orders, technicians, equipment, inventory and invoices."),
        ("Field inspections", "Quality checks, maintenance and construction safety, with photos and sign-off."),
        ("Engineering assessments", "Design reviews, asset inspections and safety audits."),
        ("Compliance audits", "Inspections, evidence, findings and corrective actions."),
        ("Vendor qualification", "Supplier onboarding, documents and periodic reviews."),
    ]),
    ("education", "Education", [
        ("Student intake and support", "Admissions, wellbeing, accessibility and support cases."),
        ("Course and instructor scheduling", "Courses, sections, rooms and instructors."),
        ("Scholarship and bursary applications", "Apply, review, score and award."),
        ("Workshop and class bookings", "A public page of upcoming sessions, paid bookings by card, and instructor applications."),
    ]),
    ("insurance", "Insurance", [
        ("Claims intake", "Customer portal, documents, adjuster review and payout approval. Demo available on request."),
        ("Policy endorsements", "Change requests with review and approval."),
        ("Broker submissions", "Quotes, documents and status in one place."),
    ]),
    ("property", "Property and real estate", [
        ("Maintenance requests", "Tenant portal, work orders and vendor assignment."),
        ("Lease tracking", "Units, tenants, renewals and rent changes."),
        ("Unit inspections", "Move-in and move-out checklists with photos."),
    ]),
    ("public", "Nonprofit and government", [
        ("Case management", "Clients, services and follow-ups, with privacy by role."),
        ("Volunteer coordination", "People, shifts and hours."),
        ("Permit applications", "Submit, review, approve and issue a permit number."),
    ]),
    ("manufacturing", "Manufacturing and quality", [
        ("Non-conformance and corrective action", "Defect, root cause, fix and verification."),
        ("Equipment maintenance", "Assets, schedules and work logs."),
        ("Supplier quality", "Audits, scores and corrective actions."),
    ]),
    ("robotics", "Robotics and automation", [
        ("Model release gates", "Versions, regression results and a pass-rate gate before anything is deployed."),
        ("Fleet and test operations", "Robots, vehicles, test runs and status on a live map."),
        ("Incidents and safety stops", "Report, investigate and close, with sign-off by the right role."),
    ]),
]

REQ_PROMPT = "Build me a Requests app. Employees submit purchase, equipment, travel and time-off requests. Managers approve or reject them with a note. Employees only see their own requests. Keep a history of every step, and notify the manager when something is submitted and the employee when it's decided."

CLOUD_PROMPT = ("Use the NeoApps connector. I want to build [describe your business app]. Ask me about users, data, approvals and "
                "permissions, then show me the preview and wait for my review. After I approve, publish it, check it's live and give me "
                "the link. Never ask me for passwords, card numbers or API keys in this chat.")


# ---------------------------------------------------------------- Illustrations (HTML/CSS mockups, sample data)
CHECK = '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M3.5 8.5l3 3 6-7" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>'
MOCK_REQUEST = """<div class="mock" role="img" aria-label="Illustration: a request moving from Draft to Submitted to Approved, with who did each step">
  <div class="mock-bar"><span>REQ-2026-00012</span><span class="pill ok">Approved</span></div>
  <div class="mock-body">
    <div class="mock-title">Standing desk for the ops room</div>
    <div class="mock-kv"><span>Requested by</span><b>Emma Clarke</b></div>
    <div class="mock-kv"><span>Amount</span><b>$640.00</b></div>
    <div class="mock-steps"><span class="pill">Draft</span><i></i><span class="pill info">Submitted</span><i></i><span class="pill ok">Approved</span></div>
    <ul class="mock-log"><li><b>Emma</b> submitted<em>9:14 AM</em></li><li><b>Marcus</b> approved: “Order from the usual supplier.”<em>10:02 AM</em></li></ul>
  </div>
</div>"""
MOCK_PORTAL = """<div class="mock" role="img" aria-label="Illustration: a client portal showing the documents requested and the current status">
  <div class="mock-bar"><span>Client portal</span><span class="pill info">In review</span></div>
  <div class="mock-body">
    <div class="mock-title">Document request</div>
    <div class="mock-kv"><span>Engagement letter</span><b>Received</b></div>
    <div class="mock-kv"><span>Supporting documents</span><b>In review</b></div>
    <p class="mock-foot">Your contact will update the status after reviewing your documents.</p>
  </div>
</div>"""
MOCK_INSPECTION = """<div class="mock" role="img" aria-label="Illustration: a site inspection checklist with photos and a supervisor sign-off">
  <div class="mock-bar"><span>INS-2026-00031 · Dock 4</span><span class="pill warn">In review</span></div>
  <div class="mock-body">
    <ul class="mock-check"><li class="done">""" + CHECK + """Guard rails secured</li><li class="done">""" + CHECK + """Fire exits clear</li><li class="fail"><span>!</span>Forklift log missing</li></ul>
    <div class="mock-photos"><span></span><span></span><span></span></div>
    <div class="mock-kv"><span>Corrective action</span><b>Assigned to Ana · due Fri</b></div>
  </div>
</div>"""
MOCK_CONNECT = """<div class="mock wide" role="img" aria-label="Illustration: an assistant's add-connector form with the NeoApps link pasted in">
  <div class="mock-bar"><span>Add custom connector</span><span class="mock-x">×</span></div>
  <div class="mock-body">
    <div class="mock-field"><span>Name</span><b>NeoApps</b></div>
    <div class="mock-field focus"><span>URL</span><b>""" + CLOUD_URL + """</b><em class="mock-callout">Paste this</em></div>
    <div class="mock-actions"><span class="mock-btn ghost">Cancel</span><span class="mock-btn">Add</span></div>
    <p class="mock-foot">Then sign in to NeoApps when asked. Your assistant's screen looks similar.</p>
  </div>
</div>"""
ARCH = """<div class="arch arch-row" role="img" aria-label="Claude, Cursor or Codex drafts a MySQL schema and JSON app configuration. NeoApps validates the plan and generates a .NET 10 API with server-side permissions and audit logging, a MySQL database, and a React web app.">
  <div class="arch-box"><b>LLM / MCP client</b><span>Claude, Cursor, Codex</span></div>
  <div class="arch-arrow" aria-hidden="true"></div>
  <div class="arch-box"><b>Declarative app plan</b><span>MySQL schema + JSON configuration</span></div>
  <div class="arch-arrow" aria-hidden="true"></div>
  <div class="arch-box"><b>NeoApps compiler</b><span>Validate, preview, generate</span></div>
  <div class="arch-arrow" aria-hidden="true"></div>
  <div class="arch-box accent"><b>Generated app</b><span>.NET 10 API · server RBAC · audit log · MySQL · React PWA</span></div>
</div>"""

COMPARE_TABLE = '''        <div class="compare-wrap" role="region" aria-label="Hosting comparison table" tabindex="0"><table class="compare">
          <thead><tr><th scope="col">What to compare</th><th scope="col">NeoApps Cloud</th><th scope="col" class="featured">Private cloud setup</th><th scope="col">Self-hosted</th></tr></thead>
          <tbody>
            <tr><th scope="row">Who runs it</th><td>NeoApps, on Microsoft Azure</td><td class="featured">Your Azure, AWS or Google Cloud account. We set it up and hand it over.</td><td>You, on your own servers</td></tr>
            <tr><th scope="row">Who handles hosting updates</th><td>NeoApps</td><td class="featured">Your team after handover</td><td>Your team</td></tr>
            <tr><th scope="row">Your app's code</th><td>Ask your assistant for the app plan. Use the open-source generator to build the code from it.</td><td class="featured">Your team receives the source code at handover.</td><td>Your team generates and keeps the source code.</td></tr>
            <tr><th scope="row">Your web address</th><td>yourapp.run.neoapps.ai, or your own domain on paid plans</td><td class="featured">Your own domain</td><td>Any domain you set up</td></tr>
            <tr><th scope="row">Your records</th><td>Export any list to CSV</td><td class="featured">In your own database</td><td>In your own database</td></tr>
            <tr><th scope="row">Price</th><td>Free for up to 2 apps, then from US$15/month. 1% of payments if you sell in your app.</td><td class="featured">One-time setup from US$10,000. You pay your cloud provider.</td><td>Free generator. You cover your infrastructure and maintenance.</td></tr>
            <tr><th scope="row">Get started</th><td><a class="text-link" href="https://cloud.neoapps.ai/signup">Start free</a></td><td class="featured"><a class="text-link" href="mailto:info@neopric.com?subject=NeoApps%20deploy%20in%20our%20cloud">Talk to us</a></td><td><a class="text-link" href="developers.html#local">Open the local setup guide</a></td></tr>
          </tbody>
        </table></div>'''

# ---------------------------------------------------------------- Live apps (Starfall Arena trailer)
TRAILER = ('<div class="video-frame"><video controls muted playsinline preload="none" poster="assets/img/starfall-poster.jpg" '
           'aria-label="Starfall Arena trailer: ships fly and fight in a 3D asteroid field">'
           '<source src="assets/video/starfall-trailer.mp4" type="video/mp4">'
           '<a href="assets/video/starfall-trailer.mp4">Download the Starfall Arena trailer (MP4)</a></video></div>')

LIVE_IDEA = ("Help me plan a multiplayer space game for my team. Players sign in, pick a ship and colour, and join a match with a "
             "code. Everyone in the match sees each other fly and fire in real time, with sound and a scoreboard.")


LIVE_IDEAS = [
    ("Live dispatch map", "Jobs and technicians on a map; pins move as people update their status.",
     "Build a field service dispatch app with a live map: jobs and technicians as coloured markers on the built-in map, status changes and technician moves shown to every dispatcher instantly, technicians update from their phone."),
    ("Warehouse 3D view", "Racks and machines in 3D, red, amber or green from their records.",
     "Build a warehouse and equipment tracker with a 3D view: racks drawn in 3D, coloured by the worst status of their equipment, orbit and zoom, click a rack to open its records."),
    ("Classroom quiz", "Students answer from their phones and see a live leaderboard.",
     "Build a classroom quiz game: teachers run a quiz with a join code, students answer from their phones with just a nickname, everyone sees a live leaderboard, final scores are saved."),
    ("Team whiteboard", "Sticky notes and arrows with everyone's cursor, saved automatically.",
     "Build a shared whiteboard: sticky notes, text and arrows, every member sees the others' cursors and changes live, boards save automatically."),
    ("Quote builder with PDF", "Totals update as you go; download a branded quote PDF.",
     "Build a quoting app: customers, products and numbered quotes with line items, totals calculated from saved prices, and a download button for a branded PDF quote."),
    ("Live operations dashboard", "Charts that update the moment an order or ticket changes.",
     "Build an operations dashboard for orders and support tickets with charts (orders per day, revenue this week, open tickets by priority) that refresh for everyone within a second when anything changes."),
]

# ---------------------------------------------------------------- Home
FEATURED = [
    ("client-portal", MOCK_PORTAL, "Client portal",
     "Clients submit documents and see the status of their own requests. Staff can review submissions in one place.",
     "Help me plan a client portal. Clients should upload documents and see only their own requests. "
     "Staff should review submissions and update their status.", "index.html#proof", "See the ClaimKit walkthrough"),
    ("approval-tracker", MOCK_REQUEST, "Internal approval tracker",
     "Employees submit requests. Managers record decisions and employees can see the outcome.",
     "Help me plan an internal approval tracker. Employees should submit purchase requests and see their own requests. "
     "Managers should approve or reject requests and be able to leave a note.", "#professional", "See related workflows"),
    ("field-inspection", MOCK_INSPECTION, "Field inspection checklist",
     "Inspectors record results and photos on site. Supervisors can assign and follow up on corrective actions.",
     "Help me plan a field inspection app. Inspectors should complete checklists, attach photos, and flag issues. "
     "Supervisors should assign corrective actions and track completion.", "#field", "See related field apps"),
]


home_examples = "".join(
    f"""          <article class="featured-card">
            {mockup}
            <div class="featured-content">
              <h3>{title}</h3>
              <p>{description}</p>
              <a class="text-link" href="use-cases.html#{anchor}">View {title.lower()} example →</a>
            </div>
          </article>"""
    for anchor, mockup, title, description, *_ in FEATURED
)

KISS_CSS = """    <style>
      .steps3 { display:grid; grid-template-columns: repeat(3, minmax(0,1fr)); gap:16px; counter-reset: s; }
      .steps3 article { border:1px solid var(--line); border-radius:14px; padding:24px; background: var(--paper); }
      .steps3 .n { display:inline-grid; place-items:center; width:36px; height:36px; border-radius:50%; background: var(--accent); color: var(--accent-ink, #0b0c0e); font-weight:700; margin-bottom:12px; }
      .steps3 h3 { margin:0 0 6px; font-size:1.15rem; }
      .steps3 p { margin:0; color: var(--muted); }
      .say { margin-top:10px; padding:10px 12px; border-left:3px solid var(--accent); background: var(--wash); border-radius:6px; color: var(--ink); font-size:.95rem; }
      .simple-grid { display:grid; grid-template-columns: repeat(auto-fit, minmax(240px,1fr)); gap:16px; }
      .simple-grid article { border:1px solid var(--line); border-radius:14px; padding:20px; background: var(--paper); }
      .simple-grid h3 { margin:0 0 6px; font-size:1.05rem; }
      .simple-grid p { margin:0; color: var(--muted); }
      .two-col { display:grid; grid-template-columns: 1fr 1fr; gap:16px; }
      .two-col article { border:1px solid var(--line); border-radius:14px; padding:24px; background: var(--paper); }
      .two-col h3 { margin:0 0 10px; }
      .two-col ul { margin:0; padding-left:18px; color: var(--muted); }
      .assist { display:grid; grid-template-columns: repeat(auto-fit, minmax(260px,1fr)); gap:16px; }
      .assist article { border:1px solid var(--line); border-radius:14px; padding:24px; background: var(--paper); display:flex; flex-direction:column; gap:10px; }
      .assist h3 { margin:0; }
      .assist ol { margin:0; padding-left:20px; color: var(--muted); }
      .assist .button { align-self:flex-start; }
      @media (max-width: 860px) { .steps3, .two-col { grid-template-columns: 1fr; } }
    </style>
"""

STEPS3 = """        <div class="steps3">
          <article><div class="n">1</div><h3>Connect</h3><p>Add NeoApps to the AI assistant you already use. In Claude and ChatGPT it’s one click.</p></article>
          <article><div class="n">2</div><h3>Describe</h3><p>Say what your team needs, in your own words. No forms, no code, no AI credits to buy.</p><div class="say">“I run an accounting firm. I need a client portal where clients upload tax documents, staff see status by role, and an AI agent pulls invoice totals for my approval.”</div></article>
          <article><div class="n">3</div><h3>Check and publish</h3><p>You see the screens before anything goes live. Say “publish” and your app gets its own link.</p></article>
        </div>
"""

def vs_table(label, cols, rows, featured):
    """Comparison table: cols = column headings after the first, rows = (row heading, [cells]); featured = index of NeoApps column."""
    def cls(i):
        return ' class="featured"' if i == featured else ""
    head = "".join(f'<th scope="col"{cls(i)}>{c}</th>' for i, c in enumerate(cols))
    body = "".join(f'<tr><th scope="row">{h}</th>' + "".join(f"<td{cls(i)}>{c}</td>" for i, c in enumerate(cells)) + "</tr>" for h, cells in rows)
    return (f'        <div class="compare-wrap" role="region" aria-label="{label}" tabindex="0"><table class="compare">'
            f'<thead><tr><th scope="col">What matters</th>{head}</tr></thead><tbody>{body}</tbody></table></div>')


HOME_VS = vs_table("NeoApps compared with typical AI app builders", ["Typical AI app builders", "NeoApps"], [
    ("Where you build", ["Their own web editor, with its own subscription", "Inside Claude, ChatGPT, Gemini, Muse or Codex, through one connector"]),
    ("Paying for AI", ["Credits or tokens for each change you ask for", "No build credits. Your assistant does the AI work; NeoApps is a flat monthly price per number of apps"]),
    ("Who sees what", ["Depends on the code the AI generated, and checking it is up to you", "Roles and row rules enforced by the server on every request. Clients see only their own records"]),
    ("Your data", ["On the builder’s platform", "Locked away per app. Nobody at NeoApps can read it"]),
    ("AI inside the app", ["Connect an AI service yourself", "Built-in agents that prepare the work and wait for a person’s OK, on your own AI key"]),
    ("Where it runs", ["The builder’s cloud, or export the code and host it yourself", "A NeoApps link, your own cloud, or self-hosted with the open-source generator"]),
], 1)

HOME_FAQ = [
    ("Do I need to know how to code?", "No. You talk to your assistant like you would to a person. NeoApps does the building."),
    ("Which assistant do I need?", 'Claude or ChatGPT (one click from their directories), Gemini, Muse or Codex. <a class="text-link" href="how-it-works.html#connect">How to connect yours</a>.'),
    ("Do I pay for AI credits?", "No. Your own assistant plan does the AI work while you build. NeoApps charges a flat monthly price by number of apps, and the first 2 apps are free. AI agents inside your app use your own AI key, billed by your AI provider."),
    ("Will I see the app before it goes live?", "Yes. You see the screens, fields and who can do what. Nothing goes live until you say so."),
    ("Can my app have an AI agent?", "Yes. Ask for one: it can read documents, answer questions about your data, run on a schedule and wait for a person to approve its work. It uses your own AI key."),
    ("How is NeoApps different from Lovable, Replit, Base44 or Bolt?", 'You build inside the assistant you already use, pay a flat price instead of buying AI credits, and every app comes with server-enforced roles and agents that wait for approval. They’re a better fit for custom-designed sites and full coding. <a class="text-link" href="compare.html">See the comparisons</a>.'),
    ("Where does my app live?", "Online, at its own link, hosted by NeoApps in the US, Canada or India. Paid plans can use their own domain, like app.yourcompany.com. Teams can also run it in their own cloud."),
    ("Can I build apps for patient data?", 'Yes. Ask for HIPAA safeguards: two-step sign-in, sign-out when idle, and an access log nobody can erase. We sign a BAA. <a class="text-link" href="security.html#health">See what’s included</a>.'),
    ("What if I get stuck?", f'See the <a class="text-link" href="docs.html#troubleshooting">help page</a>, the open-source code on <a class="text-link" href="{GITHUB}">GitHub</a>, or email <a class="text-link" href="mailto:info@neopric.com">info@neopric.com</a>.'),
]

def choice_card(label, title, rows, price, href, link, featured=False):
    items = "".join(f"<li>{escape(r)}</li>" for r in rows)
    return (f'<article class="path-card{" featured" if featured else ""}"><div class="path-label">{escape(label)}</div><h3>{escape(title)}</h3>'
            f'<ul class="choice-list">{items}</ul><div class="price">{price}</div><a class="button{"" if featured else " secondary"}" href="{href}">{escape(link)}</a></article>')


BUILD_CHOICES = ("""        <style>.choice-list{margin:0;padding-left:18px;color:var(--muted);font-size:.94rem;line-height:1.7}.path-card .price{font-size:1.15rem}</style>
        <div class="paths">"""
    + choice_card("Build it yourself", "Start with a free recipe", ["In your own ChatGPT or Claude", "Live in minutes"], "Free to start", "recipes.html", "Explore recipes", featured=True)
    + choice_card("Buy and remix", "Choose a finished business app", ["With your branding", "Make it yours from your assistant"], "One-time license", factory_url("/outlet", **{"from": "home"}), "Browse the outlet")
    + choice_card("Build with us", "Get expert guidance", ["Your requirements, built with you", "You learn as it's built"], "From US$499", factory_url("/guided-setup", **{"from": "home"}), "See packages")
    + choice_card("Order from us", "We handle production", ["Your specifications", "Hosting and maintenance available"], "Custom quote", factory_url("/talk-to-us?kind=custom", **{"from": "home"}), "Talk to us")
    + "</div>\n")

home = """    <section class="hero">
      <div class="wrap">
""" + KISS_CSS + """        <h1>Turn Claude or ChatGPT into a business app&nbsp;builder.</h1>
        <p class="lede">Describe it in plain words. Get a real app.<br>Share it like a Google Doc.</p>
        <div class="hero-actions">
          <a class="button" href="https://claude.ai/directory/neoapps">Add to Claude</a>
          <a class="button" href="@@CHATGPT_URL@@">Add to ChatGPT</a>
          <a class="button secondary" href="how-it-works.html">How it works</a>
        </div>
        <p class="fine">Free for 2 apps. No card.</p>
        <div class="video-frame hero-video"><video id="hero-video" autoplay muted loop playsinline controls preload="metadata" poster="assets/img/neoapps-home-poster.jpg" style="object-fit:contain" aria-label="From prompt to web app: connect NeoApps to your assistant, describe a facilities inspection app, then use it on the web: a 3D model of the building, compliance reports and work orders"><source src="assets/video/neoapps-home-720.mp4" type="video/mp4" media="(max-width: 800px)"><source src="assets/video/neoapps-home.mp4" type="video/mp4"><a href="assets/video/neoapps-home.mp4">Download the video (MP4)</a></video></div>
        <script>if (matchMedia("(prefers-reduced-motion: reduce)").matches) { const v = document.getElementById("hero-video"); v.removeAttribute("autoplay"); v.pause(); }</script>
      </div>
    </section>
""" + section("build", "", "How would you like to build your app?", "Start from scratch, remix a finished product or work with our team.", BUILD_CHOICES, white=True) \
+ "    <style>" + home_sections.CSS + "    </style>\n" + section("steps", "", "Three steps. That’s it.", None,
    home_sections.steps_grid() + '        <p style="margin-top:20px"><a class="text-link" href="how-it-works.html">How to connect your assistant →</a></p>') \
+ home_sections.hub_section() \
+ section("why", "", "Built to run your business.", None,
    home_sections.why_grid() + '\n        <p style="margin-top:20px"><a class="text-link" href="compare.html">Compare NeoApps with Lovable, Replit, Base44 and Bolt →</a></p>', white=True) \
+ home_sections.wall_section() \
+ home_sections.features_section() \
+ section("price", "", "Free to start", None,
    """        <p style="font-size:1.1rem;max-width:640px">2 apps free, forever. No card. Need more apps? <a class="text-link" href="pricing.html">See plans</a>.</p>""", white=True) \
+ section("faq", "", "Questions", None, faq_html(HOME_FAQ)) + """
    <section class="cta">
      <div class="wrap">
        <h2>Try it now</h2>
        <p>It takes about 3 minutes to get your first app.</p>
        <div class="hero-actions">
          <a class="button" href="https://claude.ai/directory/neoapps">Add to Claude</a>
          <a class="button" href="@@CHATGPT_URL@@">Add to ChatGPT</a>
          <a class="button secondary" href="how-it-works.html#connect">Other assistants</a>
        </div>
      </div>
    </section>
"""
ORG_LD = {"@type": "Organization", "@id": SITE + "#org", "name": "NeoApps.AI", "url": SITE, "logo": SITE + "icon-512.png",
          "parentOrganization": {"@type": "Organization", "name": "Neopric Inc."}, "email": "info@neopric.com", "sameAs": [GITHUB, *(u for _, u, _ in SOCIAL), "https://claude.ai/directory/neoapps", CHATGPT_URL]}
APP_LD = {"@type": "SoftwareApplication", "name": "NeoApps.AI", "url": SITE, "applicationCategory": "BusinessApplication", "operatingSystem": "Web",
          "description": "Turns Claude, ChatGPT, Gemini, Muse or Codex into a business app builder: describe a workflow and get a web app with sign-in, server-enforced roles and approval-gated AI agents.",
          "publisher": {"@id": SITE + "#org"},
          "offers": [{"@type": "Offer", "name": "Free", "price": "0", "priceCurrency": "USD", "description": "Up to 2 apps"},
                     {"@type": "Offer", "name": "Starter", "price": "15", "priceCurrency": "USD", "description": "Up to 3 apps, per month"},
                     {"@type": "Offer", "name": "Business", "price": "99", "priceCurrency": "USD", "description": "Up to 30 apps, per month"}]}
page("index.html", "NeoApps.AI · Turn Claude or ChatGPT into a business app builder",
     "Describe your workflow in Claude, ChatGPT, Gemini, Muse or Codex. NeoApps builds a web app with sign-in, roles and AI agents that wait for your OK. Free for 2 apps, no card.",
     home, ld=[ORG_LD, APP_LD, faq_ld(HOME_FAQ)])

# ---------------------------------------------------------------- Use cases
def starter_card(anchor, mockup, title, description, idea, href, link_label):
    prompt = "Use the NeoApps connector. " + idea + " Show me the screens and access rules before building."
    return f"""          <article id="{anchor}" class="featured-card">
            {mockup}
            <div class="featured-content">
              <h3>{title}</h3>
              <p>{description}</p>
              <a class="text-link" href="{href}">{link_label} →</a>
              <details>
                <summary>Starter prompt</summary>
                {prompt_box(escape(prompt), f"Copy {title.lower()} prompt")}
              </details>
            </div>
          </article>"""


uc = section("app-types", "Use cases", "Start with the kind of app you need.", "Choose a customer portal or an internal workflow, then try a sample prompt.",
    '''        <div class="tiles">
          <article class="tile"><h3>Customer portals</h3><p>Clients submit documents and check progress. Give each client access to their own records.</p><a class="text-link" href="index.html#proof">See the ClaimKit walkthrough →</a> <a class="text-link" href="get-started.html#portal-prompt">Get the portal prompt →</a></article>
          <article class="tile"><h3>Internal workflows</h3><p>Employees submit requests, managers approve them, and each decision is recorded.</p><a class="text-link" href="index.html#how-it-works">See the Requests walkthrough →</a></article>
          <article class="tile"><h3>Live operations boards</h3><p>Dispatch maps, 3D floor plans and dashboards that update the moment a record changes, with the same access rules as the rest of the app.</p><a class="text-link" href="#live">See live operations ideas →</a></article>
          <article class="tile"><h3>Camera, voice and sound</h3><p>Posture and rep counts, hands-free checklists, photo checks and sound alerts that run in the browser, saving only the results.</p><a class="text-link" href="#on-device">See on-device AI ideas →</a></article>
        </div>''', first=True) + section("featured", "Examples", "Three workflows to start with.", "These sample screens show how a NeoApps app can work. Choose an example and copy its prompt to plan your own app.",
    '        <div class="featured-grid">\n' + "\n".join(starter_card(*example) for example in FEATURED)
    + '\n        </div>\n        <p style="margin:20px 0 0"><a class="button" href="' + SIGNUP_URL + '">Start free</a> <a class="text-link" href="recipes.html">Browse all ' + str(len(RECIPES)) + ' recipes →</a></p>')
MANUFACTURING_IDEAS = [
    ("Live press-floor board", "Every press on a 2D or 3D floor plan, coloured by status: running, set-up, down or quality hold. A change shows on every screen within a second.",
     "Build a live production floor board: every injection molding press drawn on a 2D or 3D floor plan, coloured by its status (running, set-up, down, quality hold). Click a press to see the job, mold and part running on it and today's set-up queue. Status changes must appear on every screen within a second. Roles: operator (updates their press), set-up technician, quality (places and releases quality holds), plant manager."),
    ("Mold and tooling tracker", "Where each mold is stored, shot counts, maintenance due and repair history, with reminders before maintenance is due.",
     "Build a mold and tooling tracker: each mold with its storage location, the parts and presses it runs on, shot count, maintenance interval and repair history. Send a reminder to the toolroom when a mold is close to its maintenance count, and keep a log of every repair."),
    ("Setup sheets with change control", "Process settings per part and press, with revisions, approvals and an audit trail. Released sheets can't be edited, only revised.",
     "Build a process setup sheet app: setup sheets per part and press with process settings and notes, a review and approval step by the process engineer and quality, revision letters, released sheets that can't be edited (only revised), and a full audit history of who changed and approved what."),
    ("Customer launch portal", "Each customer sees only their own parts, trial results and approval documents, and can comment or approve.",
     "Build a customer launch portal for new part programs: each part with its milestones, trial runs, sample results and approval documents. Customers sign in and see only their own parts, can download documents and approve or comment. Our team tracks every launch on a dashboard."),
    ("Quote intake with a 3D view", "Customers send part files and requirements through a shared form; the team reviews the 3D model in the browser and builds the quote.",
     "Build a quote request app: customers fill in a shared form with part details, annual volume and material, and upload STEP files. Our team sees each request with a 3D view of the part in the browser, assigns an estimator, and tracks the quote from received to sent to won or lost."),
    ("Machine data from your ERP", "Bring production and machine data from the system you already run into the same app, on a schedule, so boards and dashboards stay current.",
     "Connect to our existing ERP database and bring in production orders, parts and machine data every 15 minutes, read-only, so our floor board and dashboards stay current without retyping anything, and tell me which tables you will read."),
]


def manufacturing_tiles():
    return ('        <h3 style="margin-top:36px">Plant-floor apps you can build today</h3><div class="tiles">' + "".join(
        '<article class="tile"><h3>' + escape(t) + '</h3><p>' + escape(d) + '</p><details><summary>Starter prompt</summary>'
        + prompt_box(escape("Use the NeoApps connector. " + q + " Show me the screens and access rules before building."), "Copy prompt") + '</details></article>'
        for t, d, q in MANUFACTURING_IDEAS) + '</div>')


ROBO_PROMPT = ("Build a robotics fleet and model release app. Robots (AMRs, forklifts, arms) move through zones (warehouse, assembly cell, "
    "charging bay, test track) on a live 3D map, coloured by status: running, charging, observation, fault, safety stop. Track ML model "
    "versions with their regression pass rate, test runs, deployments of models to robots, and incidents. Rules: only the Safety Lead can "
    "approve a release, and only when the regression pass rate is at least 95%; only approved models can be deployed; only the Safety Lead "
    "can clear a safety stop; test runs can't be edited after they are saved; audit every change. Changes must appear for everyone within "
    "a second. Roles: Operator, Test Engineer, ML Engineer, Safety Lead, Program Manager.")
ROBOTICS_IDEAS = [
    ("Experiment and model registry", "Every training run and model version with its dataset, metrics, owner and status, from draft to released.",
     "Build an experiment and model registry: projects, datasets with version and source, training runs with their parameters and metrics, and model versions that move from Draft to Candidate to Approved to Retired. Only a reviewer can approve, and approved versions can't be edited. Dashboard of the latest metrics per model."),
    ("Validation campaign tracker", "Test plans, scenarios and results across simulation, test track and field, with pass rates per release.",
     "Build a validation campaign tracker: test plans per release, scenarios grouped by category, test runs in simulation, on the test track or in the field with pass or fail and notes, and a pass rate per release and category. Test runs are append-only. Engineers record results; the program manager sees a dashboard per release."),
    ("Test vehicle and robot scheduler", "Book vehicles, robots, drivers and track time, with check-out and check-in condition notes.",
     "Build a test fleet scheduler: test vehicles and robots, the test track and bays, and bookings with a driver or operator, date and time slot. No double bookings. Check-out and check-in with battery or fuel level, mileage and condition notes. Fleet managers approve bookings."),
    ("Field issue and log triage", "Field reports with log files and videos attached, triaged by severity and linked to the model version running at the time.",
     "Build a field issue tracker: each issue has the robot or vehicle, site, model version running at the time, severity, attached log files and videos, and status from New to Triaged to Fixed to Verified. Number issues automatically, keep an audit log, and show open issues per model version."),
    ("Robot study and user trials", "Sessions, participants with consent, tasks and observations for human-robot studies.",
     "Build a human-robot study app: studies with protocols, participants with consent status (researchers see only coded IDs), sessions with tasks, observations and ratings, and attachments. Only the study lead can unlock a participant's contact details. Export results per study."),
    ("Build and calibration records", "Serial numbers, part lots, firmware and calibration per unit, for traceability from build to field.",
     "Build a robot build record app: each unit with its serial number, the part lots and firmware installed, calibration results with the technician and date, and its current site. Released build records can't be edited, only revised. Search any part lot to see every unit that contains it."),
]


def robotics_block():
    return ('        <div class="video-grid" style="margin:28px 0 8px"><div class="video-frame"><video controls muted playsinline preload="none" poster="assets/img/robo-ops-poster.jpg" style="object-fit:contain" aria-label="RoboOps sample: a live 3D robot fleet; an operator reports a safety stop, a release below the 95 percent pass rate is refused, a test engineer records a new result, the safety lead approves and deploys the model"><source src="assets/video/robo-ops.mp4" type="video/mp4"><a href="assets/video/robo-ops.mp4">Download the RoboOps video (MP4)</a></video></div>'
        '<div class="video-copy"><h3>RoboOps: robot fleet and model releases</h3><ul>'
        '<li>Robots move through warehouse, assembly, charging and test-track zones on a live 3D map.</li>'
        '<li>An operator reports a safety stop, and it shows on the Safety Lead&rsquo;s screen within a second.</li>'
        '<li>A model release below a 95% regression pass rate is refused, whoever tries.</li>'
        '<li>Only approved models can be deployed, and every change and refusal is in the audit log.</li></ul>'
        '<p class="fine">NeoApps runs the work around your robots: releases, tests, fleet status, incidents and audit. Real-time control and model training stay in your own stack.</p>'
        '<details><summary>Starter prompt</summary>' + prompt_box(escape("Use the NeoApps connector. " + ROBO_PROMPT + " Show me the screens and access rules before building."), "Copy prompt") + '</details>'
        f'<p><a class="text-link" href="{GITHUB}/tree/main/samples/robo-ops">See the open-source sample on GitHub →</a></p></div></div>\n'
        '        <h3 style="margin-top:36px">Robotics and automotive apps you can build today</h3><div class="tiles">' + "".join(
        '<article class="tile"><h3>' + escape(t) + '</h3><p>' + escape(d) + '</p><details><summary>Starter prompt</summary>'
        + prompt_box(escape("Use the NeoApps connector. " + q + " Show me the screens and access rules before building."), "Copy prompt") + '</details></article>'
        for t, d, q in ROBOTICS_IDEAS) + '</div>')


for i, (anchor, name, items) in enumerate(INDUSTRIES):
    inner = cards(items) + ("\n" + manufacturing_tiles() if anchor == "manufacturing" else "\n" + robotics_block() if anchor == "robotics" else "")
    intro = 'Turn on HIPAA safeguards for any health app: two-step sign-in, an access log nobody can erase, and a signed BAA. <a class="text-link" href="security.html#health">How it works →</a>' if anchor == "healthcare" else None
    uc += section(anchor, "Industry", name, intro, inner, white=bool(i % 2))
FACILITY_PROMPT = ("Build a real-time 3D apartment building facility map. Include multiple buildings, floors, apartment units and shared "
    "zones (lobby, laundry room, boiler room) drawn on an interactive 3D floor plan. Colour each unit by its worst open issue: red for a "
    "safety hold (gas leak, fire hazard), orange for an urgent repair (no hot water, broken A/C), yellow for routine maintenance (leaky "
    "faucet), green for all clear. Clicking a unit opens a side panel with its appliances and open tickets. Colour changes must appear "
    "for everyone within a second. Roles: Tenant (own unit only), Handyman (updates repairs), Safety Inspector (the only role that can "
    "clear a safety hold), Property Manager (full admin). Show me the screens and access rules before building.")
LIVE_OPS = [
    ("Document triage queue", "Several reviewers work one queue. Each file shows who is reviewing it right now, an SLA countdown, and status changes the client portal sees instantly.",
     "Build a document triage queue for client KYC and tax documents: several staff review incoming files at once, each file shows who is reviewing it right now so two people don't pick the same one, an SLA countdown per file, and status changes appear instantly in the client portal. Only reviewers see the queue; clients see only their own files."),
    ("Quality hold escalation board", "A flagged defect alerts quality engineers at once, tracks sign-offs across shifts, and keeps the release locked until every required role approves.",
     "Build a quality hold board for a production floor: an operator flags a defect, quality engineers are alerted instantly, each required role (QA, production lead, plant manager) signs off in order across shifts, and the lot stays on hold until all have approved. Keep a full audit history."),
    ("Facility floor plan", "Click a room, warehouse zone or hospital wing on a 2D or 3D plan to see its equipment status, open maintenance tickets and safety holds.",
     "Build a facility map: buildings with rooms and zones drawn on a 3D floor plan, each coloured by its worst open maintenance ticket or safety hold, click a room to see its equipment and tickets, updates appear for everyone within a second."),
]


def idea_tiles(ideas):
    return "".join(
        '<article class="tile"><h3>' + escape(t) + '</h3><p>' + escape(d) + '</p><details><summary>Starter prompt</summary>'
        + prompt_box(escape("Use the NeoApps connector. " + q + " Show me the screens and access rules before building."), "Copy prompt") + '</details></article>'
        for t, d, q in ideas)


uc += section("live", "Live boards, maps and 3D", "Operations views that update as the work happens.",
    "When a record changes, every screen that shows it updates within a second. Live views use the same sign-in, roles and audit history as the rest of the app.",
    '        <div class="video-grid" style="margin-bottom:36px"><div class="video-frame"><video controls muted playsinline preload="none" poster="assets/img/apartment-facility-map-poster.jpg" style="object-fit:contain" aria-label="Apartment Facility Map, built in ChatGPT with NeoApps: the prompt, then each floor as a furnished 3D cutaway, an exploded view of the building, and one apartment isolated with its appliances and open tickets"><source src="assets/video/apartment-facility-map.mp4" type="video/mp4"><a href="assets/video/apartment-facility-map.mp4">Download the Apartment Facility Map video (MP4)</a></video></div>'
    '<div class="video-copy"><h3>Apartment Facility Map, built in ChatGPT</h3><ul>'
    '<li>Each floor is a furnished 3D cutaway, every unit coloured by its worst open issue.</li>'
    '<li>Switch buildings and floors, or explode the building to see every floor at once.</li>'
    '<li>Click a unit for its appliances and open tickets; isolate it in 3D and orbit around it.</li>'
    '<li>Tenants, handymen, safety inspectors and managers each see and do only what their role allows.</li></ul>'
    '<details><summary>Starter prompt</summary>' + prompt_box(escape("Use the NeoApps connector. " + FACILITY_PROMPT), "Copy prompt") + '</details>'
    f'<p><a class="text-link" href="{GITHUB}/tree/main/samples/facility-map">See a similar open-source sample on GitHub →</a></p></div></div>\n'
    '        <div class="tiles">' + idea_tiles(LIVE_OPS) + '</div>\n'
    '        <h3 style="margin-top:36px">More ideas you can build today</h3><div class="tiles">' + idea_tiles(LIVE_IDEAS) + '</div>\n'
    '        <p class="fine" style="margin-top:20px">The same live engine also runs a 3D multiplayer game: <a class="text-link" href="assets/video/starfall-trailer.mp4">watch the Starfall Arena trailer (MP4)</a>.</p>')
ON_DEVICE = " Run the camera, microphone and text checks on the device with MediaPipe, ask before turning the camera or microphone on, and save only results, not video or recordings."
ON_DEVICE_GROUPS = [
    ("Field operations, safety and inspections", [
        ("Lifting posture and PPE check", "Workers point their phone at themselves; pose tracking checks lifting posture and a timestamped pass/fail is saved, never the video.",
         "Build a site safety check app: pose tracking checks lifting posture on the worker's phone, the worker confirms hard hat and vest, and a timestamped pass/fail is saved per worker and site. Supervisors see failed checks per site."),
        ("Hands-free maintenance checklist", "Gloved technicians dictate notes and give a thumbs up to the camera to complete a step.",
         "Build a maintenance checklist app where technicians dictate notes (speech-to-text they review) and give a thumbs up to the camera to mark a step done. Managers see work orders and equipment history."),
        ("Machine sound check", "Sound classification lists what it heard (knocking, hissing, squealing); flagged checks become a draft work order a manager approves.",
         "Build a machine sound check app: the phone listens to a machine for ten seconds, sound classification lists what it heard, and a flagged check makes an AI-drafted work order that waits for a manager's approval."),
    ]),
    ("Healthcare and physical therapy", [
        ("Home exercise tracking", "Pose tracking counts reps and joint angles at home; clinicians see sets, reps and range on a dashboard, not video.",
         "Build a home exercise app for a physical therapy clinic: clinicians assign plans, pose tracking counts reps and joint angles in the patient's browser, and clinicians see adherence and progress. Each patient sees only their own plan."),
        ("Dictated patient intake", "Patients speak their symptoms and review the text; a suggested priority sorts the nurse queue, and a nurse decides.",
         "Build a patient intake portal where patients can dictate symptoms (transcribed on the device, reviewed before sending) and intakes go to a nurse queue sorted by a suggested priority that the nurse sets."),
    ]),
    ("Inventory, logistics and quality", [
        ("Visual part and defect check", "The camera image is compared with reference photos on the device; inspectors record pass or the defect, and a live board updates.",
         "Build a visual quality check app: compare the camera image with each product's reference photos on the device, the inspector records pass or the defect, and a live board shows pass rate and defects per shift."),
        ("Tap-to-mark damage", "Claimants or drivers tap the damaged area on a photo; the outlined photo goes to the claim for adjuster sign-off.",
         "Build a damage claim portal where claimants tap the damaged area on each photo, the app outlines it on the device, and adjusters approve or decline the claim. Claimants see only their own claims."),
    ]),
    ("Client portals and field reference", [
        ("Photo check before upload", "Before a client uploads a photo, the browser checks one face is centred and the light is good, so fewer uploads are rejected. It doesn't recognise anyone.",
         "Build a client document portal with a camera check before upload: exactly one face, centred, bright enough, with plain hints. Staff review and accept uploads. Don't use the photo to recognise or verify who the person is."),
        ("Search manuals by meaning", "Staff ask in plain words and the browser finds matching passages in procedures and manuals.",
         "Build a field reference app where staff search procedures and manuals by meaning in the browser, and reporting an out-of-date passage creates a review task for its owner."),
    ]),
]
ON_DEVICE_FIT = [
    ("In the browser: MediaPipe", "Camera, microphone and text are processed on the device in real time, with no AI service needed. Video and audio stay on it."),
    ("In the app: NeoApps", "Results are saved with sign-in, roles, row access rules and an audit history, in the app's own database."),
    ("People decide", "Detections are suggestions. Flagged items wait in a queue, and AI agents' changes wait for a person's approval."),
]
uc += section("on-device", "On-device AI", "Camera, voice and sound checks that stay on the device.",
    "Custom screens can use Google MediaPipe to read the camera, microphone or text in the person's browser. The app saves the structured result, such as a rep count, a pass/fail or a transcribed note, and its roles and approvals take it from there.",
    '        <div class="tiles">' + "".join('<article class="tile"><h3>' + escape(t) + '</h3><p>' + escape(d) + '</p></article>' for t, d in ON_DEVICE_FIT) + '</div>\n'
    + "".join('        <h3 style="margin-top:36px">' + escape(g) + '</h3><div class="tiles">' + idea_tiles([(t, d, q + ON_DEVICE) for t, d, q in ideas]) + '</div>\n' for g, ideas in ON_DEVICE_GROUPS)
    + '        <p class="fine" style="margin-top:20px">Ask before turning on the camera or microphone, and don\'t identify people or guess sensitive traits from faces or voices. Some features need a model the app provides (for example protective-gear detection or an on-device language model). MediaPipe sends Google anonymous usage statistics, not the camera, audio or text. <a class="text-link" href="recipes.html">See the on-device AI recipes →</a></p>', white=True)
uc += section("recipes", "Recipes", f"{len(RECIPES)} ready-made recipes", "Every app idea on this site, plus many more, in one searchable place. Copy a recipe into Claude, ChatGPT, Codex or Gemini.",
    '        <p><a class="button" href="recipes.html">Browse all recipes</a></p>')
page("use-cases.html", "Use cases · NeoApps.AI", "Business apps for healthcare, legal, accounting, field operations and education, with ready-made prompts.", uc)

# ---------------------------------------------------------------- Recipes (scripts/recipes.json is the single source)
RECIPE_TAIL = "\n\nAsk me a few questions, then show me the screens, roles and access rules, and wait for my approval before publishing."
DEV_TAIL = "\n\n" + DEV_BUILD_INSTRUCTIONS


def recipe_text(r):
    t = r["prompt"]
    if r["collection"] != "developers" and "neoapps" not in t.lower():
        t = "Use the NeoApps connector. " + t
    if r.get("test"):
        t += "\n\nAcceptance test: " + r["test"]
    return t + (DEV_TAIL if r["collection"] == "developers" else RECIPE_TAIL)


# Factory Outlet products a recipe leads to (first match on the recipe's title and summary). The Factory reads
# kind and product from the link; src/from/recipe say where the visitor came from.
FACTORY_PRODUCTS = [
    ("ncrportal", "NCR Portal", r"nonconform|\bncr\b|defect|corrective action|\bcapa\b"),
    ("approvalhub", "ApprovalHub", r"approval|purchase request|expense claim|leave request|sign-?off"),
    ("billdesk", "BillDesk", r"invoic|billing|\bdues\b|accounts receivable"),
    ("stockdesk", "StockDesk", r"inventory|stock\b|warehouse|spare parts|supplies"),
    ("rentdesk", "RentDesk", r"rental|equipment (?:loan|checkout|check-out)|loaner"),
    ("leasedesk", "LeaseDesk", r"\blease|tenant|landlord|property manage"),
    ("bookingdesk", "BookingDesk", r"booking|appointment|reservation"),
    ("pipelinedesk", "PipelineDesk", r"\bcrm\b|sales pipeline|deal flow|\bleads?\b"),
    ("sprintdesk", "SprintDesk", r"sprint|backlog|\bagile\b|bug tracker"),
    ("projectdesk", "ProjectDesk", r"project (?:tracker|planner|planning|board|portal)|milestones?"),
    ("workdesk", "WorkDesk", r"work orders?|timesheet"),
    ("coursedesk", "CourseDesk", r"course|academy|classroom"),
    ("learndesk", "LearnDesk", r"training|onboarding|knowledge base|\bsops?\b"),
    ("neoappscareers", "NeoApps Careers", r"hiring|recruit|applicant|job board|careers"),
    ("quaylinefreight", "Quayline Freight", r"freight|shipping|shipment|logistics"),
    ("luminaestore", "Luminae Store", r"online store|e-?commerce|storefront"),
    ("pourdesk", "PourDesk", r"restaurant|\bbar\b|kitchen|cafe|catering"),
    ("listingdesk", "ListingDesk", r"listings?\\b|customer reviews"),
    ("belugameet", "BelugaMeet", r"video meeting|webinar|video recording"),
]


def recipe_product(r):
    text = r["title"].lower()  # the title only: summaries mention approvals and reviews in passing
    for slug, name, pattern in FACTORY_PRODUCTS:
        if re.search(pattern, text):
            return slug, name
    return None


def recipe_factory(r):
    if r["collection"] == "developers":
        return ""
    ref = {"from": "recipes", "recipe": r["id"]}
    found = recipe_product(r)
    links = []
    if found:
        slug, name = found
        links.append(f'<a href="{escape(factory_url("/outlet/" + slug, **ref))}">Finished app: {escape(name)} ↗</a>')
    links.append(f'<a href="{escape(factory_url("/guided-setup", **ref))}">Help me build this ↗</a>')
    links.append(f'<a href="{escape(factory_url("/talk-to-us", kind="customize" if found else "custom", **({"product": found[0]} if found else {}), **ref))}">'
                 f'{"Customize it for me" if found else "Build it for me"} ↗</a>')
    return '<div class="recipe-factory">' + "".join(links) + "</div>"


def recipe_card(r):
    tags = [x for x in (r.get("for"), r.get("access"), "Uses AI" if r.get("ai") else None) if x]
    tag_html = ('<div class="recipe-tags">' + "".join(f"<span>{escape(x)}</span>" for x in tags) + "</div>") if tags else ""
    return (f'<article class="prompt-card recipe" id="r-{r["id"]}" data-collection="{r["collection"]}">'
            f'<h3>{escape(r["title"])}</h3>{tag_html}<p>{escape(r["summary"])}</p>'
            f'<details><summary>Recipe{" and acceptance test" if r.get("test") else ""}</summary>{prompt_box(escape(recipe_text(r)), "Copy recipe")}</details>'
            f'{recipe_factory(r)}</article>')


rc = section(None, "Recipes", f"{len(RECIPES)} ready-made app recipes",
    "Copy a recipe into Claude, ChatGPT, Codex or Gemini with the NeoApps connector. Your assistant asks a few questions and shows you the screens and access rules before anything is built. Many recipes include an acceptance test, so you can check the finished app does what it should.",
    '        <div class="library-tools" role="search"><input id="recipe-search" type="search" placeholder="Search recipes: invoices, volunteers, inspections, 3D…" aria-label="Search recipes">'
    '<select id="recipe-collection" aria-label="Filter by collection"><option value="all">All collections</option>'
    + "".join(f'<option value="{c["id"]}">{escape(c["name"])}</option>' for c in RECIPE_COLLECTIONS) + '</select></div>'
    '<div class="library-meta"><span id="recipe-count" aria-live="polite">' + f'{len(RECIPES)} recipes' + '</span><span>Free to copy and adapt.</span></div>'
    f'<p class="fine" style="margin-top:10px">Rather not build it yourself? <a class="text-link" href="{escape(factory_url("/outlet", **{"from": "recipes"}))}">Buy a finished app</a> · <a class="text-link" href="{escape(factory_url("/guided-setup", **{"from": "recipes"}))}">Build it with an expert</a> · <a class="text-link" href="{escape(factory_url("/talk-to-us?kind=custom", **{"from": "recipes"}))}">Have us build it</a></p>', first=True)
# One open-source sample app per collection, with a short video (samples/<slug> in the generator repo).
COLLECTION_SAMPLES = {
    "industry": ("loan-desk", "LoanDesk: approval limits and escalation", ["An underwriter's approval above her limit goes to the credit committee automatically.", "The committee approves; every status change is in the history and audit log."]),
    "team": ("gear-desk", "GearDesk: team equipment loans", ["Employees see and request only their own loans; dates are checked.", "IT checks gear out; only the IT Lead can retire equipment."]),
    "client": ("client-pulse", "ClientPulse: client status and approvals", ["Clients see only their own projects, never your budget or internal notes.", "They approve deliverables or request changes, with feedback required."]),
    "live": ("dispatch-board", "DispatchBoard: live dispatch", ["Assign a job and it appears on the technician's phone within a second.", "Each tap on the phone updates the office board live."]),
    "field": ("shop-check", "ShopCheck: inspections customers approve", ["Share two fields of an inspection with the customer, no account needed.", "Their decision lands in the app, recorded as made through the share link."]),
    "hospitality": ("table-turn", "TableTurn: QR menu and live kitchen board", ["Guests scan the table's QR code and order without an account.", "The order lands on the kitchen board within a second; prices come from your menu."]),
    "construction": ("punch-walk", "PunchWalk: punch lists on the floor plan", ["The architect drops an item on the plan; it shows on the trade's phone instantly.", "Each trade sees only its own items, marks them fixed, and the architect verifies."]),
    "data": ("hire-pipe", "HirePipe: hiring pipeline", ["Turn a list into a public application form with résumé uploads.", "Recruiters are notified, and each application starts in the pipeline."]),
    "agents": ("invoice-agent", "Invoice Agent: AI reads vendor invoices", ["Drop in a PDF invoice; the agent proposes the vendor, the invoice and every line, with the totals checked.", "Nothing is saved until the clerk reviews and approves the proposal."]),
    "nonprofit": ("volunteer-hours", "VolunteerHours: hours and approvals", ["Volunteers log only their own hours, within a weekly limit.", "Coordinators approve, and approved hours are locked."]),
    "education": ("fair-judge", "FairJudge: science fair judging", ["Judges can score only the projects assigned to them, from 1 to 10.", "A live leaderboard on the hall screen updates the moment a score is saved."]),
    "platform": ("tenant-crm", "TenantCRM: one CRM, many companies", ["Each company sees only its own accounts, contacts and deals.", "Plan limits apply: the free plan stops at five contacts."]),
    "personal": ("reno-budget", "RenoBudget: renovation budget", ["A custom panel shows each room's budget and turns red when it is over.", "Each person picks their language; the whole app switches."]),
    "developers": ("permit-track", "PermitTrack: rules through the API", ["Every table has a REST API with Swagger docs.", "The API refuses what the rules refuse, with a readable message."]),
}


def collection_sample(cid):
    if cid not in COLLECTION_SAMPLES:
        return ""
    slug, title, points = COLLECTION_SAMPLES[cid]
    return ('        <div class="video-grid" style="margin-bottom:28px"><div class="video-frame"><video controls muted playsinline preload="none" '
            f'poster="assets/img/samples/{slug}.jpg" style="object-fit:contain" aria-label="{escape(title)}: sample app video">'
            f'<source src="assets/video/samples/{slug}.mp4" type="video/mp4"><a href="assets/video/samples/{slug}.mp4">Download the video (MP4)</a></video></div>'
            f'<div class="video-copy"><p class="label" style="margin:0 0 6px">Sample app</p><h3>{escape(title)}</h3><ul>'
            + "".join(f"<li>{escape(x)}</li>" for x in points) + '</ul>'
            f'<p><a class="text-link" href="{GITHUB}/tree/main/samples/{slug}">Open the sample on GitHub →</a></p></div></div>\n')


for i, c in enumerate(RECIPE_COLLECTIONS):
    items = [r for r in RECIPES if r["collection"] == c["id"]]
    rc += (f'    <section class="section{" white" if i % 2 == 0 else ""} recipe-collection" id="{c["id"]}">\n      <div class="wrap">\n'
           f'        <div class="section-heading"><h2>{escape(c["name"])} <span class="recipe-n">{len(items)}</span></h2><p>{escape(c["description"])}</p></div>\n'
           + collection_sample(c["id"]) +
           f'        <div class="prompt-library-grid">{"".join(recipe_card(r) for r in items)}</div>\n      </div>\n    </section>\n')
rc += '    <p class="recipe-empty wrap" hidden>No recipe matches. Try another word, or describe your own app to your assistant.</p>\n'
page("recipes.html", f"Recipes · {len(RECIPES)} app recipes · NeoApps.AI",
     f"{len(RECIPES)} ready-made recipes for business apps: client portals, approvals, field and plant-floor apps, live 3D boards, AI agents and more. Copy one into your AI assistant.",
     rc, scripts=("assets/recipes.js", "assets/site.js"))
with open(os.path.join(ROOT, "recipes.txt"), "w", encoding="utf-8") as fh:
    fh.write(f"# NeoApps.AI recipes ({len(RECIPES)})\n\nCopy a recipe into an AI assistant connected to NeoApps (https://cloud.neoapps.ai/mcp). Web page: https://neoapps.ai/recipes.html\n")
    for c in RECIPE_COLLECTIONS:
        fh.write(f"\n## {c['name']}\n\n{c['description']}\n")
        for r in RECIPES:
            if r["collection"] == c["id"]:
                fh.write(f"\n### {r['title']}\n\nhttps://neoapps.ai/recipes.html#r-{r['id']}\n\n{r['summary']}\n\n{recipe_text(r)}\n")

# ---------------------------------------------------------------- Get started
def copy_inline(text):
    return (f'<span class="copy-inline"><code class="copy-text">{text}</code>'
            f'<button class="copy-button" type="button" aria-label="Copy {text}">Copy</button><span class="copy-status sr-only" aria-live="polite"></span></span>')


VIDEOS = {"claude": ("F5h9kZ1KLU8", "Connect Claude to NeoApps Cloud and build your first app"),
          "chatgpt": ("n6QYHnLPEos", "Connect ChatGPT to NeoApps Cloud and build your first app"),
          "gemini": ("E3Nut2jCOcM", "Connect Gemini to NeoApps Cloud and build your first app")}


def yt(key, short=False):
    vid, title = VIDEOS[key]
    return (f'<div class="yt{" yt-short" if short else ""}"><button type="button" class="yt-play" data-yt="{vid}" aria-label="Play video: {escape(title)}">'
            f'<img src="https://i.ytimg.com/vi/{vid}/hqdefault.jpg" alt="" loading="lazy" width="480" height="360" onerror="this.remove()"><span class="yt-icon" aria-hidden="true"></span>'
            f'<span class="yt-title">{escape(title)}</span></button>'
            f'<a class="yt-link" href="https://www.youtube.com/watch?v={vid}">Watch on YouTube</a></div>')


ADMIN_MESSAGE = ("Hi, could you allow the NeoApps connector for our workspace? It's a remote MCP connector at https://cloud.neoapps.ai/mcp. "
                 "In Claude Team or Enterprise: Organization settings → Connectors → Browse, find NeoApps and allow it (it's in Claude's directory: https://claude.ai/directory/neoapps). In ChatGPT Business or Enterprise: "
                 "allow the NeoApps plugin from ChatGPT's plugin directory (" + CHATGPT_URL + "). Setup guide: https://neoapps.ai/get-started.html")

PORTAL_PROMPT = CLOUD_PROMPT.replace("[describe your business app]", "a client portal where clients upload documents and see their own records. Staff review submissions, record approval decisions and notify the client when the status changes")

gs = section("connect", "", "Plan your first app with NeoApps", "Connect the assistant you already use, check the app plan, and decide when to publish.",
    f"""        <div class="which">
          <h2>Which assistant can I use?</h2>
          <ul class="which-list">
            <li><strong>Claude</strong> on any plan: NeoApps is in <a href="https://claude.ai/directory/neoapps">Claude's connector directory</a>, so you connect it in a click. <span class="pill">Easiest</span></li>
            <li><strong>ChatGPT</strong>: NeoApps is in <a href="{CHATGPT_URL}">ChatGPT's plugin directory</a>, so you add it in a click. On Business or Enterprise, an admin may need to allow it. <span class="pill">Easiest</span></li>
            <li><strong>Codex</strong>: one command in your terminal.</li>
            <li><strong>Gemini</strong> at gemini.google.com.</li>
          </ul>
          <p class="fine">On a work account? Claude Team or Enterprise and ChatGPT Business or Enterprise may need an admin to allow NeoApps first.</p>
          <details class="admin-msg"><summary>Copy a message for your admin</summary>{prompt_box(escape(ADMIN_MESSAGE), "Copy message")}</details>
          <p class="fine">You'll also need a free NeoApps account. Connecting opens NeoApps Cloud so you can sign up or sign in. <a class="text-link" href="pricing.html#faq">Plan details</a>.</p>
        </div>
        <div class="connect-visual"><div class="connect-copy"><h2>Connect your assistant</h2><p>Pick yours. Each one has a short video showing the whole setup and a first app.</p></div>""" + MOCK_CONNECT + f"""</div>
        <div class="connect">
          <details id="claude" name="assistant-setup" open><summary>Claude <span class="pill">Any plan</span></summary><p><a class="button small" href="https://claude.ai/directory/neoapps">Find NeoApps in Claude</a></p><ol><li>Open <a href="https://claude.ai/directory/neoapps">NeoApps in Claude's directory</a> (or in Claude: Settings → Connectors → Browse, and search NeoApps).</li><li>Click Connect and sign in to NeoApps.</li><li>In a new chat, turn NeoApps on from the + menu, then describe your app.</li></ol><p class="fine">On a Claude Team or Enterprise plan, an owner may need to allow NeoApps for the organization first. You can still add it yourself as a custom connector: Settings → Connectors → Add custom connector, and paste {copy_inline(CLOUD_URL)}</p>""" + yt("claude") + f"""</details>
          <details id="chatgpt" name="assistant-setup"><summary>ChatGPT <span class="pill">One click</span></summary><p><a class="button small" href="{CHATGPT_URL}">Add NeoApps to ChatGPT</a></p><ol><li>Open <a href="{CHATGPT_URL}">NeoApps in ChatGPT's plugin directory</a> (or in ChatGPT: Plugins, and search NeoApps).</li><li>Click Add, then sign up or sign in to NeoApps and click Allow.</li><li>In a chat, ask NeoApps to build your app.</li></ol><p class="fine">Can't add it? On a work account your admin may need to allow it. You can also connect it by hand: Settings → Apps &amp; Connectors → Advanced, turn on Developer mode, choose Create and paste {copy_inline(CLOUD_URL)}</p>""" + yt("chatgpt") + f"""</details>
          <details id="codex" name="assistant-setup"><summary>Codex</summary><ol><li>Run {copy_inline("codex mcp add neoapps --url " + CLOUD_URL)}</li><li>Sign in to NeoApps when asked. If it doesn't open, run {copy_inline("codex mcp login neoapps")}</li></ol></details>
          <details id="gemini" name="assistant-setup"><summary>Gemini</summary><ol><li>Open gemini.google.com: Connectors → + Custom. Paste {copy_inline(CLOUD_URL)} and leave Client ID empty.</li><li>Agree, then sign in to NeoApps and click Allow.</li><li>In a chat, type @NeoApps Cloud and describe your app.</li></ol>""" + yt("gemini") + f"""</details>
        </div>
        <p class="fine">Stuck? <a class="text-link" href="docs.html#troubleshooting">Connection and sign-in help</a>.</p>
        <p><a class="text-link" href="#check-connection">Already connected? Check your connection →</a></p>
""", white=True, first=True) \
+ section("check-connection", "", "Check your connection", "Open a chat with NeoApps enabled and ask your assistant to show your NeoApps apps. An empty list is expected for a new account.",
    '        <p><a class="text-link" href="docs.html#troubleshooting">Get help signing in or connecting →</a></p>') \
+ section("prompt", "", "Describe the app you want", 'Start with a task your team repeats. If you’re still choosing an idea, <a class="text-link" href="use-cases.html#featured">try one of the examples</a>.',
    f'        <div style="max-width:860px">{prompt_box(escape(CLOUD_PROMPT))}</div>') \
+ section("portal-prompt", "Starter prompt", "Try a client portal.", "Copy this prompt into your connected assistant to preview a portal with client and staff roles.", f'        <div style="max-width:860px">{prompt_box(PORTAL_PROMPT)}</div>') \
+ section("review-and-publish", "", "Review, approve, and open your app",
    "Check the proposed screens, records, and access rules. Ask for changes if you need them. When the plan is ready, approve it and ask your assistant to publish and share the link.",
    '        <p>Open the link and follow the sign-in instructions. Try the workflow with sample records before you invite your team.</p>'
    '        <p><a class="text-link" href="docs.html#first-app">Read the first-app guide →</a></p>') \
+ section("after", "After it's live", "Invite people. Add AI. Keep improving.", None,
    '        <div class="steps">'
    '<article class="step"><div class="step-num">01</div><h3>Invite people</h3><p>Members → Invite link: type their emails and pick a role. Each person gets a link, joins with no password, and later signs in with a code sent to their email.</p></article>'
    '<article class="step"><div class="step-num">02</div><h3>Turn on AI</h3><p>Ask your assistant for the AI settings link. Paste your own key there, never in a chat.</p></article>'
    '<article class="step"><div class="step-num">03</div><h3>Share a form</h3><p>On any list, Share form gives you a link people outside the app can fill in, with file uploads like a resume. Close it or replace the link any time.</p></article>'
    '<article class="step"><div class="step-num">04</div><h3>Change it</h3><p>Tell your assistant what to change. Review, publish. Your data stays.</p></article>'
    '<article class="step"><div class="step-num">05</div><h3>Forgot your login?</h3><p>Go to <a class="text-link" href="https://cloud.neoapps.ai/recover">cloud.neoapps.ai/recover</a>.</p></article></div>', white=True) \
+ section(None, "Prefer to run it yourself?", "Free and open source.", None,
    '        <p><a class="button secondary" href="developers.html">Developer setup →</a></p>')
page("get-started.html", "Get started · NeoApps.AI", "Connect NeoApps to Claude, ChatGPT, Codex or Gemini and build your first business app.", gs)

# ---------------------------------------------------------------- Start (event / QR landing: one path, one video)
st = section("start", "Start here", "Your first app in about 3 minutes",
    "Use Claude: it works on every plan, including free. Watch once, then follow the three steps.",
    "        " + yt("claude") + f"""
        <ol class="start-steps">
          <li><strong>Add NeoApps to Claude.</strong> In claude.ai or the Claude app: Settings → Connectors → Add custom connector. Name it NeoApps and paste {copy_inline(CLOUD_URL)}</li>
          <li><strong>Sign in.</strong> Click Connect and create your free NeoApps account (or sign in).</li>
          <li><strong>Ask for an app.</strong> In a new chat, turn NeoApps on from the + menu and paste this:</li>
        </ol>
        <div style="max-width:860px">{prompt_box(escape(PORTAL_PROMPT))}</div>
        <p class="fine" style="margin-top:18px">Using ChatGPT, Gemini or Codex instead? <a class="text-link" href="{CHATGPT_URL}">Add to ChatGPT</a> · <a class="text-link" href="get-started.html#gemini">Gemini</a> · <a class="text-link" href="get-started.html#codex">Codex</a> · <a class="text-link" href="recipes.html">More app ideas</a></p>""", first=True)
page("start.html", "Start · NeoApps.AI", "Build your first business app in about 3 minutes: add NeoApps to Claude, sign in, and ask for an app.", st)

# ---------------------------------------------------------------- Pricing
PRICING_FAQ = [
        ("What do I get for free?", "Confirm your email and build up to 2 apps, each with its own live link. No card and no end date."),
        ("What if I need more apps?", "Choose Starter (3 apps, US$15/month) or Business (30 apps, US$99/month). Your apps and data stay as they are."),
        ("Do you take a cut when I sell?", "Only if your customers pay through your app: we keep 1% of each payment, on top of Stripe\'s own fee. Selling nothing costs nothing extra."),
        ("Do I need to code?", "No. You describe your business in Claude, ChatGPT, Codex or Gemini. You review a preview and approve it."),
        ("Is it a prototype or a real app?", "A real app: sign-in, roles, data rules enforced on the server, and an audit trail. Teams run their business on it."),
        ("How do I get a live link?", 'Approve your preview, then ask your assistant to publish it to NeoApps Cloud. Once the app is live, open the link from your assistant. <a class="text-link" href="get-started.html">See the first-app steps</a>.'),
        ("Do I lose data when I change the app?", "No. Ask your assistant for the change and your data stays. If a change would delete something, you're asked first."),
        ("Who sees what?", "You decide by role. Customers can see only their own records. The server enforces it, not just the screen."),
        ("Where is my data?", 'NeoApps Cloud uses Microsoft Azure and encrypts data in transit and at rest. If your organization needs a specific region, <a class="text-link" href="mailto:info@neopric.com?subject=NeoApps%20hosting%20region">ask about hosting options</a> before publishing.'),
        ("What controls can my team review?", 'NeoApps offers server-enforced role permissions, an audit trail and encryption. <a class="text-link" href="security.html">Review the security controls</a> alongside your organization’s requirements.'),
        ("Does AI train on my data?", "No. AI is off until you turn it on. Then it runs on your own AI provider and key, under your provider's terms. We never train on your data."),
        ("What does AI cost?", "Nothing from us. There are no build credits: your own assistant plan does the AI work while you build. AI features inside an app use your own key, and your AI provider bills you for that usage."),
        ("Who owns my data?", "You do. Want everything in your own hands? Build and run the app on your own machine. It's open source: the code, data and servers are all yours."),
        ("Can you deploy it in our cloud?", "Yes. We set it up in your own Azure, AWS or Google Cloud account, inside the security and compliance controls you already have, and hand it over. One-time service, starting at US$10,000. <a class=\"text-link\" href=\"mailto:info@neopric.com?subject=NeoApps%20deploy%20in%20our%20cloud\">Contact us</a>"),
        ("Can I bring my spreadsheet?", "Yes. Give it to your assistant and it loads the rows when it builds your app."),
        ("Does it work on phones?", "Yes. Open the app's link and tap Add to Home Screen. On desktop, click Install."),
        ("Can I use my own domain?", "Yes, on paid plans. Point app.yourcompany.com (or yourcompany.com) at your app with two DNS records. The security certificate is free and renews itself. Ask your assistant for the setup link."),
        ("Can you build it for me?", f'Yes. The <a class="text-link" href="{FACTORY}/">NeoApps Software Factory</a> offers Guided Setup from US$499 (we build it with you), custom development by quote, finished apps in the <a class="text-link" href="{FACTORY}/outlet">Factory Outlet</a>, and hosting and maintenance.'),
        ("What can't it do?", "It's for business records and workflows. It isn't for games, design tools or heavy number-crunching."),
        ("What if I cancel?", "Your apps stay available for 30 days so you can take your data with you. Then they're closed."),
]
pr = section("plans", "Pricing", "Choose where your app runs.", "Use NeoApps Cloud for managed hosting, run the open-source generator yourself, or have NeoApps set it up in your own cloud.",
    """        <div class="paths">
          <article class="path-card"><div class="path-label">NeoApps Cloud</div><h3>Free</h3><div class="price">US$0</div><p>Up to 2 apps, each with its own live link, database and sign-in. No card, no end date.</p><a class="button secondary" href="https://cloud.neoapps.ai/signup">Start free</a></article>
          <article class="path-card featured"><div class="path-label">NeoApps Cloud</div><h3>Starter</h3><div class="price">US$15<small>/month</small></div><p>Up to 3 apps. Hosting, database, sign-in, backups and your own domain included. Built and published from your assistant.</p><a class="button" href="https://cloud.neoapps.ai/signup">Choose Starter</a></article>
          <article class="path-card"><div class="path-label">NeoApps Cloud</div><h3>Business</h3><div class="price">US$99<small>/month</small></div><p>Up to 30 apps, everything in Starter, and help from a person when you need it.</p><a class="button secondary" href="https://cloud.neoapps.ai/signup">Choose Business</a></article>
          <article class="path-card"><div class="path-label">Open source</div><h3>Run it yourself</h3><div class="price">Free</div><p>Generate and host apps on your own machines. You manage hosting and updates.</p><a class="button secondary" href="developers.html">Developer setup</a></article>
          <article class="path-card"><div class="path-label">Private cloud</div><h3>Deploy in your cloud</h3><div class="price">From US$10,000</div><p>One-time setup in your AWS, Azure or Google Cloud account, with handover to your team.</p><a class="button secondary" href="mailto:info@neopric.com?subject=NeoApps%20private%20cloud">Discuss private cloud setup</a></article>
        </div>
        <p style="margin:18px 0 0">Selling something in your app? If your customers pay through your app, we keep 1% of each payment, on top of Stripe's own fee. Selling nothing costs nothing extra.</p>
        <p><a class="text-link" href="#compare">Compare hosting options →</a></p>
        <p style="margin:18px 0 0;color:var(--muted)">Your assistant plan is separate. Optional AI features inside an app use your own Anthropic or OpenAI-compatible key, and your AI provider bills you for that usage.</p>
        <p style="margin:8px 0 0;color:var(--muted)">Need it built for you? See <a class="text-link" href="#help">Guided Setup and custom development</a> from the NeoApps Software Factory.</p>""", white=True, first=True) \
+ section("help", "Software Factory", "Want help building it?", "Hosting is above. When you'd rather not build alone, the NeoApps Software Factory builds with you or for you.",
    f"""        <div class="paths">
          <article class="path-card"><div class="path-label">Do it yourself</div><h3>Hosting</h3><div class="price" style="font-size:1.25rem">Free · US$15 · US$99<small>/month</small></div><p>Build in your own assistant and host on NeoApps Cloud. The plans above.</p><a class="button secondary" href="https://cloud.neoapps.ai/signup">Start free</a></article>
          <article class="path-card featured"><div class="path-label">Build with us</div><h3>Guided Setup</h3><div class="price" style="font-size:1.25rem">US$499 · US$999 · US$2,499</div><p>An expert takes you from requirements to a live app, in your own workspace. Three packages, by size of app.</p><a class="button" href="{escape(factory_url("/guided-setup", **{"from": "pricing"}))}">Book a session</a></article>
          <article class="path-card"><div class="path-label">Order from us</div><h3>Custom development</h3><div class="price" style="font-size:1.25rem">Request an estimate</div><p>A requirements review, then a quote. We build, launch and can run it in managed production.</p><a class="button secondary" href="{escape(factory_url("/talk-to-us?kind=custom", **{"from": "pricing"}))}">Talk to us</a></article>
        </div>
        <p style="margin:18px 0 0">Prefer a finished app? The <a class="text-link" href="{escape(factory_url("/outlet", **{"from": "pricing"}))}">Factory Outlet</a> sells ready-made business apps under a one-time license that you can rebrand and change. Private cloud setup (above) is a separate service.</p>""") \
+ section("compare", "", "Compare hosting options", "See what NeoApps manages, what your team manages, and how you keep your code and records.", COMPARE_TABLE) \
+ section("adopt", "How teams adopt", "Start small. Grow when it sticks.", None,
    '        <ol style="max-width:820px;margin:0;padding-left:20px;line-height:1.9">'
    '<li><b>One team, one workflow.</b> Replace a spreadsheet in a day.</li>'
    '<li><b>Invite the team.</b> Set who sees and changes what.</li>'
    '<li><b>Add the next workflow</b> once the first one sticks.</li></ol>') \
+ section("faq", "FAQ", "Questions people ask.", None, faq_html(PRICING_FAQ, "max-width:820px"))
page("pricing.html", "Pricing · NeoApps.AI", "NeoApps Cloud: free for up to 2 apps, no card. Starter US$15/month for 3 apps, Business US$99/month for 30. If you sell in your app, we keep 1% of each payment. Free and open source to self-host.", pr, ld=faq_ld(PRICING_FAQ))

# ---------------------------------------------------------------- Developers
INSTALL_COMMAND = "curl -fsSL https://raw.githubusercontent.com/Neopric-Inc/NeoApps.AI-CodeGenerator/main/install.sh | bash"
SHELL_CONTINUATION = ' \\\n'
AUDITDESK_INPUTS = SHELL_CONTINUATION.join((
    '  --schema "$HOME/.neoapps/samples/auditdesk/auditdesk.sql"',
    '  --ui "$HOME/.neoapps/samples/auditdesk/auditdesk.ui.json"',
))
PREVIEW_COMMAND = "neoapps preview AuditDesk" + SHELL_CONTINUATION + AUDITDESK_INPUTS
BUILD_COMMAND = "neoapps new AuditDesk" + SHELL_CONTINUATION + AUDITDESK_INPUTS + " --deploy"

CLAUDE_DESKTOP_CONFIG = """{
  "mcpServers": {
    "neoapps": {
      "command": "/absolute/path/to/dotnet",
      "args": ["/Users/you/.neoapps/src/NeoApps.Mcp/bin/Release/net10.0/neoapps-mcp.dll"],
      "env": {
        "NEOAPPS_HOME": "/Users/you/.neoapps",
        "DOTNET_ROOT": "/absolute/path/to/dotnet-directory",
        "PATH": "/absolute/path/to/dotnet-directory:/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"
      }
    }
  }
}"""

dev = f"""    <section class="hero" id="open-source">
      <div class="wrap">
        <h1>Deterministic compilation for probabilistic AI.</h1>
        <p class="lede">Stop debugging hallucinated auth middleware and leaky SQL queries. Let LLMs generate declarative app plans while NeoApps compiles the server-enforced backend, RBAC, and UI.</p>
        <div class="hero-actions">
          <a class="button secondary" href="{GITHUB}#readme">Read the technical docs</a>
          <a class="button secondary" href="{GITHUB}">Star on GitHub</a>
          <a class="button secondary" href="#setup-paths">Choose a setup</a>
        </div>
      </div>
    </section>
""" + section("setup-paths", "Setup", "Choose where to build.",
    "Start with your assistant on NeoApps Cloud or use the open-source tooling on your own machine.",
    f"""        <div class="tiles">
          <article class="tile">
            <h3>Connect to NeoApps Cloud</h3>
            <p>Use the hosted connector in your assistant to plan and publish a managed app.</p>
            <a class="text-link" href="get-started.html#connect">See setup by assistant →</a>
          </article>
          <article class="tile">
            <h3>Run the generator locally</h3>
            <p>Use the CLI directly or let a coding agent call the local MCP server over standard input and output (stdio).</p>
            <a class="text-link" href="#local">Run the local quickstart</a> · <a class="text-link" href="#mcp">Connect a local agent →</a>
          </article>
        </div>
        <p><a class="text-link" href="llms.txt">Read the agent index</a> · <a class="text-link" href="{GITHUB}/blob/main/AGENTS.md">Read repository agent instructions</a> · <a class="text-link" href="{GITHUB}/blob/main/docs/CLOUD.md">Read Cloud integration details</a></p>""") + f"""    <section class="section" id="local">
      <div class="wrap">
        <div class="section-heading">
          <h2>Run your first app locally</h2>
          <p>Requires Git, the .NET 10 SDK, and Docker. AuditDesk uses sample data. <a class="text-link" href="{GITHUB}/tree/main/samples/auditdesk">Browse its schema and configuration</a>.</p>
        </div>
        <div class="includes">
          <article class="include">
            <h3>Install the CLI</h3>
            <p>The installer puts <code>neoapps</code> in <code>~/.local/bin</code>. If needed, add it to your shell’s <code>PATH</code> as directed by the installer.</p>
            {prompt_box(escape(INSTALL_COMMAND), "Copy install command")}
          </article>
          <article class="include">
            <h3>Preview the app plan</h3>
            <p>Open the preview path printed by the CLI to review the schema, screens, roles, and workflow rules.</p>
            {prompt_box(escape(PREVIEW_COMMAND), "Copy preview command")}
          </article>
          <article class="include">
            <h3>Generate and run AuditDesk</h3>
            <p>Once you’ve reviewed the plan, run the app in Docker. The CLI prints the local app URL and sign-in details.</p>
            {prompt_box(escape(BUILD_COMMAND), "Copy build command")}
          </article>
        </div>
      </div>
    </section>
""" + section("how", "Architecture", "How the compiler works",
    "The assistant proposes a plan. The open-source compiler turns the approved schema and configuration into an application.",
    "        " + ARCH + '\n        <div id="rules" class="compiler-rules">' + cards([
        ("Plan-First Execution", "The assistant drafts the schema and configuration. The preview checks the plan and shows the data model, role permissions, and allowed state transitions."),
        ("Zero-Trust API Layer", "The generated API enforces role permissions, tenant and row scopes, and configured lifecycle rules on the server. The UI follows the same rules."),
        ("Append-Only Audit Trail", "When auditing is configured, tracked changes record the actor, time, action, and changed fields. Password-verified sign-offs can record who signed, when, and the statement they signed."),
    ]) + "</div>") \
+ section("mcp", "Local agent integration", "Connect a local MCP client.",
    "Add the local NeoApps MCP server to a supported client, such as Claude Desktop or Cursor. Your coding agent can inspect schemas, preview permission rules, and plan updates to existing apps.",
    f"""        <p>The installer registers NeoApps in Claude Desktop when it’s installed. Restart Claude Desktop after installation. For manual setup, merge the <code>neoapps</code> entry into <code>mcpServers</code> in <code>claude_desktop_config.json</code>. Use the absolute paths printed by the installer in place of the example paths.</p>
        {prompt_box(escape(CLAUDE_DESKTOP_CONFIG), "Copy MCP configuration")}
        <p><a class="text-link" href="{GITHUB}#coding-agents-mcp">Read the setup guide for Cursor and other MCP clients</a> · <a class="text-link" href="get-started.html">Connect to NeoApps Cloud</a></p>""") \
+ section("extend", "Extensibility", "No walled gardens. Extend everything with standard code.",
    "Keep custom React and C# code alongside your app plan so the generator can include it in the next build.",
    cards([
        ("Custom Screens and Integrations", "Extend the React UI with custom pages and actions. On self-hosted deployments, add C# jobs or endpoints and use configured outbox events to drive integrations such as webhooks."),
        ("Direct Database Access", "When you self-host, connect existing BI tools, ETL pipelines, or SQL clients to your MySQL instance with credentials you manage."),
        ("Eject Anytime", "Keep the schema and UI configuration in your repository. Use the open-source generator to rebuild and run the app in your own environment."),
    ]) + f'\n        <p id="build-yourself"><a class="text-link" href="{GITHUB}/tree/main/samples">Explore app samples and extension code</a></p>') \
+ section("faq", "Developer FAQ", "Building, updating, and versioning apps",
    "How to work with a generated application over time.",
    '        <div class="faq" style="max-width:820px">' + "".join(
        f"<details><summary>{question}</summary><p>{answer}</p></details>" for question, answer in [
            ("What stack does NeoApps generate?", "A .NET 10 Web API with role-based permissions and Swagger, a React 19 and Material UI frontend, and a MySQL database. The local Docker setup also provides Redis and RabbitMQ for background jobs."),
            ("How do schema migrations work when my AI updates an app?", f"Run <code>neoapps evolve AuditDesk --plan</code> to compare the proposed schema with the live database and inspect the generated FluentMigrator migration. NeoApps backs up the database before applying changes. Drops require explicit opt-in, and renames need a mapping. <a class='text-link' href='{GITHUB}#changing-a-running-app-migrations'>Read the migration guide</a>."),
            ("Can I version-control my app plans in Git?", "Yes. Commit the SQL schema, UI configuration, and any migrations or custom code to your own repository. Review changes in pull requests and run approved builds and migrations in your CI/CD pipeline. Store deployment credentials in the pipeline’s secret store."),
        ]) + "</div>")
page("developers.html", "Developers · NeoApps.AI",
     "Use NeoApps to preview declarative app plans and generate a .NET 10 API, MySQL database and React UI. Start with the CLI or connect an MCP client.", dev)


# ---------------------------------------------------------------- How it works
TUTOR_PROMPT = ("Use NeoApps to build a client portal for my accounting firm. Clients upload tax documents and see only their own files and status. "
                "Staff see the clients assigned to them. An AI agent reads each uploaded invoice, fills in the vendor and total, and waits for my approval. "
                "Show me the plan before you publish.")
hiw = section(None, "How it works", "From an idea to a working app, in plain words.",
    "You talk. Your AI assistant asks questions and writes the plan. NeoApps builds the app, puts it online and keeps it safe.",
    KISS_CSS + STEPS3, first=True) \
+ section("connect", "Step 1", "Connect your assistant", "Do this once. Pick the assistant you already use.",
    f"""        <div class="assist">
          <article><h3>Claude</h3><p class="fine" style="margin:0">Any plan, including free. One click.</p><ol><li>Open NeoApps in Claude’s directory.</li><li>Click <b>Connect</b>.</li><li>Sign up or sign in to NeoApps, then click <b>Allow</b>.</li></ol><a class="button small" href="https://claude.ai/directory/neoapps">Add to Claude</a></article>
          <article><h3>ChatGPT</h3><p class="fine" style="margin:0">Listed in ChatGPT’s plugin directory. Easiest.</p><ol><li>Open NeoApps in ChatGPT’s plugin directory.</li><li>Click <b>Add</b>, then sign up or sign in to NeoApps and click <b>Allow</b>.</li><li>In a chat, ask NeoApps to build your app.</li></ol><a class="button small" href="{CHATGPT_URL}">Add to ChatGPT</a></article>
          <article><h3>Gemini</h3><p class="fine" style="margin:0">At gemini.google.com.</p><ol><li>Connectors → <b>+ Custom</b>.</li><li>Paste {copy_inline(CLOUD_URL)}</li><li>Sign in to NeoApps and click <b>Allow</b>.</li></ol><a class="button small secondary" href="get-started.html#gemini">Step-by-step with video</a></article>
          <article><h3>Muse</h3><p class="fine" style="margin:0">Meta’s assistant, at muse.ai.</p><ol><li>In a chat, ask Muse: <i>Add a custom connector for NeoApps at</i> {copy_inline(CLOUD_URL)}</li><li>Sign up or sign in to NeoApps, then click <b>Allow</b>.</li><li>Ask Muse to use NeoApps to build your app.</li></ol></article>
          <article><h3>Codex</h3><p class="fine" style="margin:0">One command in your terminal.</p><ol><li>Run {copy_inline("codex mcp add neoapps --url https://cloud.neoapps.ai/mcp")}</li><li>Sign in to NeoApps when asked.</li></ol><a class="button small secondary" href="get-started.html#codex">More help</a></article>
        </div>
        <p class="fine" style="margin-top:16px">No NeoApps account yet? You make one while connecting. It’s free.</p>""", white=True) \
+ section("describe", "Step 2", "Describe your app", "Say who uses it, what it keeps track of, and who can see what. Your assistant will ask if anything is missing.",
    f'        <div style="max-width:860px">{prompt_box(TUTOR_PROMPT)}</div>\n'
    '        <p class="fine" style="margin-top:12px">Not sure what to build? <a class="text-link" href="recipes.html">Pick a ready-made idea</a>.</p>') \
+ section("check", "Step 3", "Check the plan", "Before anything goes live, you see a simple preview.",
    """        <div class="simple-grid">
          <article><h3>The screens</h3><p>Lists and forms, like Clients, Documents and Invoices.</p></article>
          <article><h3>The fields</h3><p>What each record keeps: name, tax year, status, total.</p></article>
          <article><h3>Who can do what</h3><p>Staff review their clients. Each client sees only their own files.</p></article>
        </div>
        <p style="margin-top:16px">Want a change? Just say it: <span class="say" style="display:inline-block;margin:0">“Add a due date to each document request.”</span></p>""", white=True) \
+ section("publish", "Step 4", "Publish and share", None,
    """        <div class="simple-grid">
          <article><h3>Say “publish”</h3><p>In a few minutes your app is online with its own link.</p></article>
          <article><h3>Sign in</h3><p>Use your NeoApps username and password. You’re the admin.</p></article>
          <article><h3>Invite people</h3><p>Send invite links from the app. Each person gets the role you choose.</p></article>
        </div>""") \
+ section("change", "Step 5", "Change it any time", "Ask your assistant, the same way you started. Your data is kept.",
    '        <div class="say" style="max-width:640px">“Add a dashboard count of documents still waiting for review, then publish it.”</div>\n        <div class="say" style="max-width:640px;margin-top:12px">“Every Monday, remind clients who still owe documents.”</div>', white=True) \
+ section("who-does-what", "", "Who does what", None,
    """        <div class="two-col">
          <article><h3>Your AI assistant</h3><ul><li>Listens and asks questions</li><li>Writes the plan for your app</li><li>Shows you the preview</li></ul></article>
          <article><h3>NeoApps</h3><ul><li>Builds the app from the plan</li><li>Puts it online and keeps it running</li><li>Enforces who can see what, every time</li><li>Keeps your data private, even from us</li></ul></article>
        </div>
        <p style="margin-top:16px"><a class="text-link" href="security.html">How we keep it safe →</a></p>""") \
+ """    <section class="cta">
      <div class="wrap">
        <h2>Ready?</h2>
        <p>Connect your assistant and describe your first app.</p>
        <div class="hero-actions">
          <a class="button" href="https://claude.ai/directory/neoapps">Add to Claude</a>
          <a class="button" href="@@CHATGPT_URL@@">Add to ChatGPT</a>
          <a class="button secondary" href="#connect">Other assistants</a>
        </div>
      </div>
    </section>
"""
page("how-it-works.html", "How it works · NeoApps.AI",
     "How NeoApps works, in plain words: connect your AI assistant, describe your app, check the plan, publish and share. Steps for Claude, ChatGPT, Gemini, Muse and Codex.", hiw)

# ---------------------------------------------------------------- Security
SEC_ROWS = [
    ("Someone opens another person's records by changing an id",
     "Every query passes one checkpoint (DataGuard) that applies roles, tenants and row rules. A request for a record you may not see is refused."),
    ("Keys and passwords end up in the browser",
     "The web app never holds the sign-in token: it lives in an HttpOnly cookie. AI keys are typed on a NeoApps page and stay on the server. Each app gets its own random signing secret."),
    ("No limits on sign-in, no checks on input",
     "Sign-in is rate-limited per address, with lockout and password rules. Field rules (formats, ranges, totals) are checked on the server, not only in the form."),
    ("SQL injection and cross-site scripting",
     "Values are always parameters; column names must be plain names or the request is refused. The API only answers in JSON and React escapes what it shows."),
    ("Shared links and invites that anyone can guess or reuse",
     "Form, record and invite links are signed with the app's own secret and can be closed, limited, given an end date or replaced. Email invites work once, and sign-in codes expire in 10 minutes after 5 tries."),
    ("Code that calls packages that don't exist",
     "The AI writes a plan, not code. Custom screens can only import a short list of pinned, vetted packages."),
]
SEC_TABLE = '        <div class="compare-wrap"><table class="compare"><thead><tr><th scope="col">Where AI-built apps usually break</th><th scope="col">What NeoApps does</th></tr></thead><tbody>' + "".join(
    f"<tr><th scope=\"row\">{a}</th><td>{b}</td></tr>" for a, b in SEC_ROWS) + "</tbody></table></div>\n"

sec = section(None, "Security", "How NeoApps protects access to your apps.",
    "Your assistant writes a plan: tables, roles and rules. The same open-source generator turns every plan into code, so the parts that usually go wrong are written once and tested.",
    SEC_TABLE, first=True) \
+ section("access", "Access and permissions", "Who can see and change your records?",
    "Review access in the app plan before publishing and assign each person the right role when you invite them.",
    cards([
        ("Roles inside your app", "Roles decide who can view, add, change, or delete records. For example, a client portal can give each client access to their own requests and let staff review submissions."),
        ("Access from your assistant", "When you connect an assistant, review the permissions shown on the NeoApps Cloud sign-in screen. Those permissions cover what the assistant can do in your Cloud account. Each published app has its own roles for its users."),
    ]) + '\n        <p><a class="text-link" href="get-started.html#connect">See how assistant setup works →</a></p>') \
+ section("health", "Health data", "Build health apps with HIPAA safeguards.",
    "Clinics, therapy practices and research teams turn on one switch. Every health app then gets these, with nothing to set up.",
    cards([
        ("Two-step sign-in", "A code from an authenticator app at every sign-in. Lost phone? One-time recovery codes."),
        ("Auto sign-out", "Signed out after 15 minutes without activity."),
        ("Access log", "Every view, list, change, export, download, AI question and sign-in: who, what and when."),
        ("Can't be erased", "Log entries can't be edited or deleted, and each is chained to the last. Verify log shows if anything changed."),
        ("Auditor role", "Reads the access log and nothing else."),
        ("Encrypted", "HTTPS (TLS 1.2+) in transit. AES-256 at rest for the database and files."),
        ("Your own services", "The app uses your own AI key and email sender. No shared NeoApps services touch patient data."),
        ("A signed BAA", "NeoApps signs a business associate agreement. Our host, Microsoft Azure, is covered by Microsoft's BAA."),
    ]) + """
        <h3 style="margin:32px 0 8px">What's still on you</h3>
        <ul class="plain-list">
          <li>HIPAA covers your whole practice, not just software: your policies, training and risk assessment.</li>
          <li>Give each person the least access they need, and review the access log.</li>
          <li>Sign a BAA with every vendor that touches patient data, including your AI and email providers.</li>
        </ul>
        <p>Need a BAA? Email <a class="text-link" href="mailto:info@neopric.com?subject=BAA">info@neopric.com</a> with \"BAA\" in the subject. Developers: <a class="text-link" href="https://github.com/Neopric-Inc/NeoApps.AI-CodeGenerator/blob/main/docs/HIPAA.md">HIPAA.md</a>.</p>
""", white=True) \
+ section("tested", "What we tested", "54 checks on a real app. All pass.",
    "The 16 Nov 2026 test run covered a generated QuickNotes app running in production mode.",
    """        <div class="includes">
          <article class="include"><h3>Access</h3><p>Viewers can't write. Members can't delete, read user or permission tables, or make themselves admin. Signed-out sessions stop working.</p></article>
          <article class="include"><h3>Injection</h3><p>Attacks through sort order, search, filters and ids are refused or treated as plain text. Tables stay intact.</p></article>
          <article class="include"><h3>Sign-in</h3><p>Weak passwords refused. Repeated wrong passwords are blocked. Forged tokens refused. Cookies are HttpOnly and SameSite.</p></article>
          <article class="include"><h3>Packages and code</h3><p>No known-vulnerable NuGet or npm packages. A static scan with the open Semgrep rules, then a manual review of what it flagged.</p></article>
        </div>
        <h3 style="margin:32px 0 8px">What we found and fixed</h3>
        <ul class="plain-list">
          <li>Search could show deleted records.</li>
          <li>The built-in users endpoint showed password hashes to admins.</li>
          <li>A logging library had a known moderate issue. Updated.</li>
          <li>Cloud app pages were missing some browser security headers.</li>
        </ul>
        <p style="color:var(--muted)">See the <a class="text-link" href="https://github.com/Neopric-Inc/NeoApps.AI-CodeGenerator/blob/main/scripts/security-probe.py">test script</a> for the checks behind these results.</p>
""") \
+ section("careful", "Where to be careful", "What we can't check for you.", None,
    """        <ul class="plain-list">
          <li>Code you add yourself (custom screens) is yours to review.</li>
          <li>Roles do what you set. Give people the least access they need.</li>
          <li>AI features run on your own key. Keep it on the AI settings page, never in a chat.</li>
        </ul>
        <p>Found a problem? Email <a class="text-link" href="mailto:info@neopric.com?subject=Security">info@neopric.com</a> with \"Security\" in the subject.</p>
""", white=True)
page("security.html", "Security · NeoApps.AI", "How NeoApps closes the holes AI-built apps usually have, the checks we ran to prove it, and HIPAA safeguards for health apps.", sec)

# ---------------------------------------------------------------- About (team)
TEAM_FOUNDER = ("Kaival Patel", "KP", "Founder, Neopric Inc.",
    "Kaival, a Canadian citizen, founded Neopric and leads the technical direction of NeoApps.AI. His work also includes Clinexa for patient intake and OctopusLM for medical record review.",
    "https://www.linkedin.com/in/kaival-p-46bb1374/")
TEAM = [
    ("Rajal Patel", "RP", "2021–present", "Software engineering",
     "Rajal has been a software engineer at Neopric since 2021, working from Saint John, New Brunswick. She is also a co-founder of OctopusLM, which builds AI for independent medical examinations, personal injury, workers’ compensation and insurance. She studied at the Maharaja Sayajirao University of Baroda.",
     "https://www.linkedin.com/in/rajal-patel-2b65ba105/"),
    ("Nirav Jivani", "NJ", "2023–2024", "Drag-and-drop designer",
     "Nirav helped build the designer that lets people arrange app screens visually. He also worked on the services behind the platform using RabbitMQ and Kubernetes.",
     "https://www.linkedin.com/in/niravjivani/"),
    ("Arshit Kakadiya", "AK", "2022–2024", "Backend generation and workflows",
     "Arshit built a tool that generates a backend from a database schema. He connected Node-RED and RabbitMQ so actions in an app could trigger automated workflows.",
     "https://www.linkedin.com/in/arshit-kakadiya-160632244/"),
    ("Neer Patel", "NP", "2024–2025", "Code generator",
     "Neer helped develop the NeoApps.AI code generator. He went on to pursue an M.Tech at IIT Madras and gained engineering experience at Atlassian and Walmart Global Tech India.",
     "https://www.linkedin.com/in/neer-patel11/"),
    ("Keval Zalavadiya", "KZ", "2024–2025", "Software engineering internship",
     "Keval interned at Neopric from December 2024 to April 2025, working remotely on NeoApps.AI while finishing his computer engineering degree at Dharmsinh Desai University. He went on to join Mastercard as a software engineer.",
     "https://www.linkedin.com/in/keval-zalavadiya-766134244/"),
    ("Jeelesh Darji", "JD", "2022–2023", "Full-stack development",
     "Jeelesh built reusable interface components and APIs for the low-code platform during his Neopric internship. He also automated parts of the deployment process.",
     "https://www.linkedin.com/in/jeelesh-darji-9209341bb/"),
    ("Anish Giri", "AG", "2023–2024", "Software engineering internship",
     "Anish interned in software engineering at Neopric while studying computer engineering at Dharmsinh Desai University. He went on to join Mastercard as a software engineer.",
     "https://www.linkedin.com/in/anish-giri-262a3a204/"),
    ("Vivek Sonani", "VS", "2023", "Software development",
     "Vivek worked on NeoApps.AI with C# and .NET Core during his Neopric internship. He later earned a master’s in applied computer science at Dalhousie University.",
     "https://www.linkedin.com/in/vivek-sonani-75323b215/"),
]
ABOUT_CSS = """    <style>
      .about-hero { display:grid; grid-template-columns: 1.1fr 1fr; gap:48px; align-items:center; padding:96px 0 64px; }
      .about-hero h1 { font-size: clamp(2.6rem, 5vw, 4rem); line-height:1.02; letter-spacing:-0.04em; margin:0 0 20px; }
      .about-hero h1 span { color: var(--accent); }
      .about-hero .lede { color: var(--muted); font-size:1.1rem; max-width:34rem; margin:0 0 28px; }
      .person { border:1px solid var(--line); border-radius: var(--radius); background: var(--raised); padding:24px; display:flex; flex-direction:column; gap:12px; }
      .person-head { display:flex; gap:16px; align-items:center; }
      .avatar { flex:none; width:72px; height:72px; border-radius:14px; display:grid; place-items:center; font-weight:700; letter-spacing:0.02em;
                background: rgba(122,162,255,0.12); color: var(--accent); border:1px solid var(--line-strong); }
      .avatar.photo { width:72px; height:72px; object-fit:cover; padding:0; }
      .person.founder .avatar { width:112px; height:112px; font-size:1.6rem; border-radius:18px; }
      .person h3 { margin:0; font-size:1.15rem; }
      .person .role { color: var(--muted); font-size:0.9rem; margin:2px 0 0; }
      .person .when { color: var(--faint); font-size:0.85rem; }
      .person p { margin:0; color: var(--muted); }
      .person a.li { font-size:0.9rem; margin-top:auto; }
      .team-grid { display:grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap:16px; }
      .principles { display:grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap:16px; }
      .principles article { border:1px solid var(--line); border-radius: var(--radius); padding:24px; background: var(--raised); }
      .principles h3 { margin:0 0 8px; font-size:1.05rem; }
      .principles p { margin:0; color: var(--muted); }
      @media (max-width: 860px) { .about-hero { grid-template-columns:1fr; padding:64px 0 40px; gap:32px; } }
    </style>
"""

TEAM_PHOTOS = {"Kaival Patel": "kaival", "Rajal Patel": "rajal", "Keval Zalavadiya": "keval", "Nirav Jivani": "nirav", "Arshit Kakadiya": "arshit", "Neer Patel": "neer", "Anish Giri": "anish"}

def person_card(name, initials, role, text, link, when=None, founder=False):
    when_html = f'<div class="when">{when}</div>' if when else ""
    photo = TEAM_PHOTOS.get(name)
    avatar = (f'<img class="avatar photo" src="assets/img/team/{photo}.webp" alt="{name}" width="320" height="320" loading="lazy">' if photo
              else f'<div class="avatar" aria-hidden="true">{initials}</div>')
    return (f'<article class="person{" founder" if founder else ""}"><div class="person-head">{avatar}'
            f'<div><h3>{name}</h3><p class="role">{role}</p>{when_html}</div></div><p>{text}</p>'
            f'<a class="text-link li" href="{link}">LinkedIn</a></article>')

PRINCIPLES = [
    ("Your assistant plans. Our engine builds.",
     "The AI never writes your app’s code from scratch. It writes a plan: tables, screens, roles and rules. Our open-source generator, in development since 2022, turns every plan into the same tested .NET and React code."),
    ("Security is designed in, not prompted in",
     "Every request passes one server-side checkpoint that enforces roles, tenants and row rules, and refused attempts are audited. We publish the test suite and its results."),
    ("Nobody at NeoApps can read your data",
     "Each app runs under its own identity, with its own database and secrets kept in a vault our platform can write to but not read. Every database sign-in is logged and alerts us if it isn’t the app itself."),
    ("Privacy by default",
     "Passwords, API keys and bank details are never typed into a chat. They go on NeoApps pages or the payment provider’s own forms. Your data stays in the region you choose, and you can export or delete it any time."),
    ("Open and yours to keep",
     "The runtime is open source. Run the same apps in your own cloud, keep the plan in your own repository and rebuild without us."),
    ("Reviewed, not just launched",
     "NeoApps is listed in Claude’s connector directory after Anthropic’s review, and we publish how it handles data, access and payments."),
]

about = f"""    <section class="section" style="padding-top:0">
      <div class="wrap">
{ABOUT_CSS}        <div class="about-hero">
          <div>
            <div class="kicker">About</div>
            <h1>The people behind <span>NeoApps.AI</span></h1>
            <p class="lede">An engineering team that has spent years building code generators, workflow engines and app designers, so that apps made with an AI assistant are as safe and dependable as software built by hand.</p>
            <div class="hero-actions" style="justify-content:flex-start"><a class="button" href="#how-we-build">How we build</a><a class="button secondary" href="#contributors">Meet the contributors</a></div>
          </div>
          {person_card(*TEAM_FOUNDER, founder=True)}
        </div>
      </div>
    </section>
""" \
+ section("how-we-build", "How we build", "Engineering first. AI where it helps.",
    "Assistants make it fast to describe software. We make sure what gets built is secure, private and easy to live with.",
    '        <div class="principles">' + "".join(f"<article><h3>{h}</h3><p>{p}</p></article>" for h, p in PRINCIPLES) + "</div>\n"
    + '        <p style="margin-top:24px"><a class="text-link" href="security.html">See the security controls and test results →</a> · <a class="text-link" href="privacy.html">Read the privacy policy →</a></p>', white=True) \
+ section("contributors", "Team", "Engineering contributors",
    "The engineers who helped turn a code generator into a platform for building and running web apps.",
    '        <div class="team-grid">' + "".join(person_card(n, i, r, t, l, when=w) for n, i, w, r, t, l in TEAM) + "</div>") \
+ """    <section class="cta">
      <div class="wrap">
        <h2>Talk to us</h2>
        <p>Questions about security, privacy or running NeoApps in your own cloud? Email us and a person on the team will reply.</p>
        <div class="hero-actions">
          <a class="button" href="mailto:info@neopric.com?subject=NeoApps">Email info@neopric.com</a>
          <a class="button secondary" href="security.html">Security</a>
        </div>
      </div>
    </section>
"""
page("about.html", "About · NeoApps.AI", "The engineering team behind NeoApps.AI and how we build: security designed in, privacy by default, nobody at NeoApps can read your data.", about)

# ---------------------------------------------------------------- Compare (hub + one page per alternative)
# Facts about other products come from their own pricing pages and docs, read on COMPARE_CHECKED. Keep them neutral and
# dated, link every source, and re-check before changing a row. Never state figures we can't link to.
COMPARE_CHECKED = "3 December 2026"
COMPARE_ROWS = ["Where you build", "How you pay for AI", "Database and hosting", "Who sees what", "AI inside your app", "Your code and data", "Best for"]
NEO_VS = [
    "Inside Claude, ChatGPT, Gemini, Muse or Codex, through one connector. No new editor to learn.",
    "No build credits. Your own assistant plan does the AI work. NeoApps is a flat price by number of apps: free for 2, US$15/month for 3, US$99/month for 30.",
    "Included: sign-in, database and hosting on Microsoft Azure, with backups and your own domain on paid plans. Or run it in your own cloud.",
    "Roles and row rules are part of the app plan and enforced by the server on every request (for example, clients see only their own records). Nobody at NeoApps can read your data.",
    "Built-in agents that read documents, answer questions about your data or run on a schedule, and wait for a person’s approval. They use your own AI key.",
    "The app plan rebuilds the app with the open-source generator, which you can run yourself. Export any list to CSV. Changes keep your data, and you’re asked before anything would be deleted.",
    "Client portals, approvals, inspections, document intake and internal operations.",
]
COMPETITORS = [
    {"slug": "lovable", "name": "Lovable",
     "intro": "Lovable is an AI app builder with its own web editor, a built-in backend and Git sync. NeoApps works inside the assistant you already use and focuses on business workflows with server-enforced roles.",
     "cells": [
         "Lovable’s own web editor, by chatting with Lovable.",
         "One credit balance covers building, chatting, hosting on Lovable Cloud and AI features in your app. Paid plans start at US$25/month.",
         "Built-in backend (Lovable Cloud) by default, or connect your own Supabase project.",
         "Set up in the generated app and its backend. Lovable’s security center helps review them on some plans.",
         "AI features in your app draw on your Lovable credit balance.",
         "Two-way sync with GitHub, GitLab or Bitbucket. Download the code on paid plans.",
         "Custom-designed web apps and product prototypes, with code your developers keep in Git.",
     ],
     "choose_them": ["You want pixel-level control of the look and feel.", "Your developers will take the code into their own Git workflow.", "You’re building a marketing site or a consumer product."],
     "sources": [("Lovable pricing", "https://lovable.dev/pricing"), ("Lovable plans and credits", "https://docs.lovable.dev/introduction/plans-and-credits"),
                 ("Lovable Git sync", "https://docs.lovable.dev/integrations/git-sync-overview"), ("Lovable and Supabase", "https://docs.lovable.dev/integrations/supabase")]},
    {"slug": "replit", "name": "Replit",
     "intro": "Replit is a cloud coding workspace with an AI agent, a full editor, shell and packages. NeoApps is for teams who want a business app without touching code or servers.",
     "cells": [
         "Replit’s browser workspace: Agent plus a code editor, shell and packages.",
         "A subscription plus Agent work priced by effort: bigger requests cost more. Replit asks before paid work starts.",
         "Separate development and production PostgreSQL databases. Production database and hosting usage are billed by use.",
         "Written into the app’s code, by Agent or by you.",
         "Any AI service your code calls, which you set up.",
         "The full source is in your workspace, in any language Replit supports.",
         "Developers and technical builders who want a full coding environment.",
     ],
     "choose_them": ["You or your team write and maintain code.", "You need a specific language, package or server setup.", "You want a terminal and full control of the runtime."],
     "sources": [("Replit AI billing", "https://docs.replit.com/billing/ai-billing"), ("Replit production databases", "https://docs.replit.com/features/data-and-storage/production-databases"),
                 ("Replit pricing", "https://replit.com/pricing")]},
    {"slug": "base44", "name": "Base44",
     "intro": "Base44 is an all-in-one AI app builder, owned by Wix since June 2025 and run as a separate product. NeoApps works inside your assistant and can also run in your own cloud.",
     "cells": [
         "Base44’s own web builder.",
         "Plans with monthly message credits for building and integration credits for your app’s AI and integrations.",
         "A managed backend on Base44: database, sign-in and hosting included.",
         "Set with Base44’s app and table permissions.",
         "Integrations and AI features use integration credits.",
         "Export the code as a ZIP or sync it with GitHub on higher plans. The managed backend runs on Base44.",
         "Fast all-in-one apps when you’re happy to stay on one platform.",
     ],
     "choose_them": ["You want everything in one hosted builder.", "You don’t need to run the app in your own cloud.", "You already use Wix and like its tools."],
     "sources": [("Base44 billing and plans", "https://docs.base44.com/Account-and-billing/Billing-and-plans"), ("Base44 credits explained", "https://base44.com/guides/how-much-does-base44-cost"),
                 ("Base44 developer tools and export", "https://docs.base44.com/documentation/building-your-app/developer-tools"),
                 ("Wix announcement (June 2025)", "https://www.wix.com/press-room/home/post/wix-further-expands-into-vibe-coding-with-acquisition-of-base44-a-hyper-growth-startup-that-simplif")]},
    {"slug": "bolt", "name": "Bolt",
     "intro": "Bolt (bolt.new, by StackBlitz) builds web apps in an in-browser editor, with Bolt Cloud for hosting and databases. NeoApps works inside your assistant and focuses on business workflows.",
     "cells": [
         "Bolt’s in-browser editor, with a code view.",
         "Tokens. Free includes 1M a month with a daily limit; Pro is US$25/month for 10M with rollover.",
         "Bolt Cloud: hosting on a .bolt.host address and built-in databases, or connect Supabase. Custom domains on paid plans.",
         "Written into the app’s code and database rules; Bolt offers a security check you can run.",
         "Any AI service your code calls, which you set up.",
         "Two-way GitHub sync. Publish with Bolt hosting, Netlify or another host.",
         "Developers prototyping custom front ends who want to see and edit the code.",
     ],
     "choose_them": ["You want to see and edit the generated code as you go.", "You’re building a custom front end or a website.", "You’re happy to manage database rules yourself."],
     "sources": [("Bolt pricing", "https://bolt.new/pricing"), ("Bolt Cloud and databases", "https://support.bolt.new/building/intro-bolt"),
                 ("Bolt GitHub integration", "https://support.bolt.new/integrations/git"), ("Bolt project security", "https://support.bolt.new/building/security")]},
]
CHOOSE_NEO = ["You want to build from the assistant you already use.", "You need roles, client-only views and an audit trail from day one.",
              "You want agents that wait for a person’s approval.", "You want a flat price, not a credit meter."]
COMPARE_CSS = """    <style>
      .vs-choose { display:grid; grid-template-columns: 1fr 1fr; gap:16px; }
      .vs-choose article { border:1px solid var(--line); border-radius:14px; padding:24px; background: var(--paper); }
      .vs-choose article.neo { border-color: var(--accent); }
      .vs-choose h3 { margin:0 0 10px; }
      .vs-choose ul { margin:0; padding-left:18px; color: var(--muted); line-height:1.7; }
      .vs-sources { color: var(--muted); font-size:.92rem; }
      .vs-sources a { color: var(--muted); }
      @media (max-width: 860px) { .vs-choose { grid-template-columns: 1fr; } }
    </style>
"""


def vs_faq(c):
    n = c["name"]
    return [
        (f"Is NeoApps a {n} alternative?", f"For business apps, yes. Both turn a description into a working app. {n} gives you its own editor and the generated code; NeoApps works inside Claude, ChatGPT, Gemini, Muse or Codex and gives every app server-enforced roles and approval-gated AI agents."),
        (f"Is NeoApps cheaper than {n}?", f"It depends on how you build. NeoApps has no build credits: your assistant plan does the AI work and NeoApps charges a flat price by number of apps (free for 2). {n}’s current prices are on its own pricing page."),
        ("Can I move an existing app to NeoApps?", 'Yes, if it has a database. NeoApps can read an existing MySQL, PostgreSQL, SQL Server or SQLite database and build an app on it. <a class="text-link" href="developers.html">See the developer guide</a>.'),
        ("Is my data safe on NeoApps?", 'Each app keeps its own data and keys locked away. Nobody at NeoApps can read them, and every database sign-in is logged. <a class="text-link" href="security.html">How we keep it safe</a>.'),
    ]


def vs_sources(c):
    links = " · ".join(f'<a href="{u}" rel="nofollow noopener">{t}</a>' for t, u in c["sources"])
    return (f'        <p class="vs-sources" style="margin-top:14px">Facts about {c["name"]} come from its own pricing page and docs, checked on {COMPARE_CHECKED}. '
            f'Plans change, so check their site for current details. Sources: {links}. Spot something out of date? '
            f'<a href="mailto:info@neopric.com?subject=Comparison%20correction">Tell us</a> and we’ll fix it.</p>')


CTA_BLOCK = """    <section class="cta">
      <div class="wrap">
        <h2>Try it on your own workflow</h2>
        <p>2 apps free, forever. No card. About 3 minutes to your first app.</p>
        <div class="hero-actions">
          <a class="button" href="https://claude.ai/directory/neoapps">Add to Claude</a>
          <a class="button" href="@@CHATGPT_URL@@">Add to ChatGPT</a>
          <a class="button secondary" href="how-it-works.html#connect">Other assistants</a>
        </div>
      </div>
    </section>
"""

for c in COMPETITORS:
    n = c["name"]
    table = vs_table(f"NeoApps compared with {n}", [n, "NeoApps"], [(r, [a, b]) for r, a, b in zip(COMPARE_ROWS, c["cells"], NEO_VS)], 1)
    choose = ('        <div class="vs-choose">'
              f'<article><h3>Choose {n} if</h3><ul>' + "".join(f"<li>{x}</li>" for x in c["choose_them"]) + "</ul></article>"
              '<article class="neo"><h3>Choose NeoApps if</h3><ul>' + "".join(f"<li>{x}</li>" for x in CHOOSE_NEO) + "</ul></article></div>")
    faq = vs_faq(c)
    body = section(None, "Compare", f"NeoApps vs {n}", c["intro"], KISS_CSS + COMPARE_CSS + choose, first=True) \
        + section("side-by-side", "", f"{n} and NeoApps, side by side", None, table + "\n" + vs_sources(c), white=True) \
        + section("different", "", "What NeoApps does differently", None, cards([
            ("Build where you already work", "Add NeoApps to Claude or ChatGPT in one click, or connect Gemini, Muse or Codex. Describe the app in the same chat you use every day."),
            ("Access rules you can see", "Before anything goes live you see who can do what. The server enforces it on every request, not just the screen."),
            ("Agents with a brake pedal", "AI agents prepare the work, like reading an invoice, and wait for an authorized person to approve it."),
         ], cls="include", grid="simple-grid")) \
        + section("faq", "", "Questions", None, faq_html(faq, "max-width:820px"), white=True) \
        + '        <div class="wrap" style="padding:8px 0 0"><p><a class="text-link" href="compare.html">All comparisons →</a></p></div>\n' \
        + CTA_BLOCK
    page(f"vs-{c['slug']}.html", f"NeoApps vs {n}: an AI app builder for business workflows · NeoApps.AI",
         f"NeoApps vs {n}, compared side by side: where you build, how you pay for AI, hosting, access rules, AI agents and code ownership. Sources checked {COMPARE_CHECKED}.",
         body, ld=faq_ld(faq))

HUB_ROWS = ["Where you build", "How you pay for AI", "Your code and data"]
hub_table = vs_table("NeoApps compared with Lovable, Replit, Base44 and Bolt", ["NeoApps"] + [c["name"] for c in COMPETITORS],
    [(r, [NEO_VS[COMPARE_ROWS.index(r)]] + [c["cells"][COMPARE_ROWS.index(r)] for c in COMPETITORS]) for r in HUB_ROWS], 0)
HUB_FAQ = [
    ("What is NeoApps?", "NeoApps turns Claude, ChatGPT, Gemini, Muse or Codex into a business app builder. You describe a workflow in plain words; NeoApps builds a web app with sign-in, server-enforced roles and AI agents that wait for approval, and hosts it or runs it in your own cloud."),
    ("How is NeoApps different from other AI app builders?", "You build inside the assistant you already use instead of a separate editor, there are no build credits, and every app gets access rules enforced by the server and agents that need a person’s approval."),
    ("When is another builder a better fit?", "When you want pixel-level design control, a marketing site, or full access to write and run your own code. NeoApps is built for business records and workflows."),
]
hub = section(None, "Compare", "How NeoApps compares", "NeoApps is for business apps built from the assistant you already use. Here’s how it differs from popular AI app builders, with sources for every claim.",
    KISS_CSS + COMPARE_CSS + cards([(f'<a class="text-link" href="vs-{c["slug"]}.html">NeoApps vs {c["name"]} →</a>', c["intro"]) for c in COMPETITORS], cls="include", grid="simple-grid"), first=True) \
    + section("summary", "", "At a glance", None, hub_table + f'\n        <p class="vs-sources" style="margin-top:14px">Checked against each product’s own pricing page and docs on {COMPARE_CHECKED}. Full sources are on each comparison page.</p>', white=True) \
    + section("faq", "", "Questions", None, faq_html(HUB_FAQ, "max-width:820px")) + CTA_BLOCK
page("compare.html", "Compare NeoApps with Lovable, Replit, Base44 and Bolt · NeoApps.AI",
     "How NeoApps compares with Lovable, Replit, Base44 and Bolt: where you build, how you pay for AI, and who owns the code. Sources linked and dated.", hub, ld=faq_ld(HUB_FAQ))

# ---------------------------------------------------------------- Docs
first_app_guide = """
    <section class="hero">
      <div class="wrap">
        <h1>Build your first app with NeoApps</h1>
        <p class="lede">Start with a workflow you know. This guide takes you from describing it in your assistant to opening the app your team can use.</p>
        <div class="hero-actions">
          <a class="button" href="#first-app">Follow the guide</a>
          <a class="button secondary" href="#troubleshooting">Find help</a>
        </div>
      </div>
    </section>
""" + section("first-app", "First app", "From idea to app link",
    "Try the client portal with sample records. Once you’ve checked who can see and change each record, you can start working with real documents.",
    cards([
        ("Choose an example", 'Start with a <a class="text-link" href="get-started.html#portal-prompt">client portal</a> or <a class="text-link" href="use-cases.html#featured">browse examples</a>. Write down what people need to submit, who reviews it, and what they need to see.'),
        ("Connect your assistant", 'Choose your assistant on <a class="text-link" href="get-started.html#connect">Get Started</a> and follow its connection steps. In a new chat, ask your assistant to use NeoApps to show your apps. An empty list is expected when you’re new.'),
        ("Review the plan", "Paste the starter prompt into the connected assistant. Check the proposed screens, the information they collect, and what clients and staff can do. Ask for changes and review the revised plan before approving it."),
        ("Publish and open the app", "Ask your assistant to publish the approved plan and share the app link when it is ready. Open the link, follow the sign-in instructions, and test a submission and review with sample data."),
    ]), white=True) \
+ section("troubleshooting", "Troubleshooting", "What to do when you get stuck", None,
    """        <div class="faq">
          <details><summary>I can’t find the connector settings</summary><p>Watch the video for your assistant: <a class="text-link" href="get-started.html#claude">Claude</a>, <a class="text-link" href="get-started.html#chatgpt">ChatGPT</a> or <a class="text-link" href="get-started.html#gemini">Gemini</a>. In ChatGPT the setting only exists on Plus, Pro, Business and Enterprise, on the web; on the free plan, use Claude instead. On a work account, an administrator may need to allow custom connectors first (the setup guide has a message you can send them). If you’re working in a local coding environment, see <a class="text-link" href="developers.html#local">the local quickstart</a>.</p></details>
          <details><summary>My assistant shows the wrong NeoApps account or no apps</summary><p>The connector stays linked to the NeoApps account that signed in first. Remove NeoApps from your assistant's connector settings, add it again, and sign in with the account that owns your apps. Then ask: “Which apps are in my NeoApps account?”</p></details>
          <details><summary>NeoApps asks me to sign in again</summary><p>Reconnect NeoApps through your assistant’s settings and use the account that owns your app. Then reopen the conversation and ask the assistant to check for the existing app or plan.</p></details>
          <details><summary>The preview needs changes</summary><p>Tell the assistant which screen, field, or access rule should change. Ask it to show the revised plan before you approve publishing.</p></details>
          <details><summary>Publishing failed or I don’t have a link yet</summary><p>Ask your assistant to check the status of the same publish attempt. If it failed, ask what needs to change. After you address the reported issue, ask the assistant to retry the existing app.</p></details>
        </div>""") \
+ section("agent-docs", "For agents", "Give your coding agent the setup guide",
    'The <a class="text-link" href="llms.txt">agent index</a> links to the Cloud connector workflow, repository instructions, and a local sample.',
    "        " + prompt_box(
        "Use the NeoApps guide at https://neoapps.ai/llms.txt to help me plan a business app. Ask who will use it and what they need to do. Show me the proposed screens and access rules before I decide whether to publish."
    ))
page("docs.html", "First app guide · NeoApps.AI",
     "Choose an example, connect an assistant, review your plan, and publish your first NeoApps application.", first_app_guide)

# ---------------------------------------------------------------- Connector, privacy, terms (directory listings link here)
UPDATED = "30 November 2026"
CONNECTOR_TOOLS = [
    ("List my apps", "my_apps", "Reads", "Your apps: name, status, web address, region, storage used; your plan."),
    ("Get app link", "open_app", "Reads", "The link to one app and how to sign in."),
    ("Get app design rules", "start_here", "Reads", "The rules your assistant follows to design an app. No account data."),
    ("Save app plan", "save_app_plan", "Writes", "Saves the plan your assistant wrote (requirements, tables, screens, roles) and returns a preview. Nothing goes live."),
    ("Get app plan", "get_app_plan", "Reads", "Your saved plan, to make changes."),
    ("List plan versions", "plan_history", "Reads", "Earlier versions of a plan."),
    ("Restore plan version", "restore_plan", "Writes", "Makes an earlier version current again. Nothing goes live."),
    ("Publish app", "publish_app", "Writes, can delete", "Builds the plan and puts it live, or updates the live app keeping its data. Only deletes data if you agreed to the listed loss."),
    ("Check publish progress", "publish_status", "Reads", "Progress of a publish or a data copy."),
    ("Connect existing database", "connect_database", "Reads", "Whether a database is connected, and the NeoApps page where you connect it. You type the password there, never in the chat."),
    ("Find database tables", "find_tables", "Reads", "Table and column names and sizes of your connected database."),
    ("Import database into plan", "import_database", "Writes", "Turns your connected database's tables into an app plan."),
    ("Copy data into app", "copy_data", "Writes", "Copies rows from your connected database into the live app (adds and updates; never deletes)."),
    ("Delete app", "delete_app", "Deletes", "Deletes an app and its data after you type its name to confirm. A final backup is kept 30 days."),
    ("Open billing page", "billing", "Reads", "A link to your billing page."),
    ("Check app secret settings", "secret_settings", "Reads", "Names of your app's secret settings and where to set them. Never the values."),
    ("Check app AI settings", "ai_settings", "Reads", "Whether an app's AI is on, and the page where you add your own key."),
]
con_rows = "".join(f'<tr><th scope="row">{t}<br><code>{n}</code></th><td>{k}</td><td>{d}</td></tr>' for t, n, k, d in CONNECTOR_TOOLS)
con = section(None, "Connector", "The NeoApps Cloud connector",
    "Use NeoApps from Claude or ChatGPT: describe an app, review the plan, publish it and change it later, all in the conversation.",
    """        <p>In Claude, NeoApps is in the <a href="https://claude.ai/directory/neoapps">connector directory</a>. For other assistants, see <a href="get-started.html">Get started</a>.</p>
        <div class="hero-actions"><a class="button" href="get-started.html#connect">Connect it</a><a class="button secondary" href="#tools">What it can do</a></div>
""", first=True) \
+ section("setup", "Set up", "Add it to your assistant", None,
    cards([
        ("Server address", "<code>https://cloud.neoapps.ai/mcp</code>. Sign-in is OAuth: your assistant opens the NeoApps sign-in page and never sees your password."),
        ("Who it's for", "Anyone with a NeoApps Cloud account. The free plan needs no card."),
        ("Try it", "Ask: “Use NeoApps to build a client portal where clients send requests and staff review them.” Then: “Publish it.”"),
    ]), white=True) \
+ section("tools", "Tools", "What the connector can do", "Each tool is marked in your assistant as reading, writing or deleting. Your assistant asks before deleting.",
    '        <div class="compare-wrap"><table class="compare"><thead><tr><th scope="col">Tool</th><th scope="col">Effect</th><th scope="col">What it does</th></tr></thead><tbody>' + con_rows + "</tbody></table></div>\n") \
+ section("data", "Your data", "What the connector sends to your assistant", None,
    """        <ul class="plain-list">
          <li>Your app names, status, web addresses, region, storage used, and your plan.</li>
          <li>App plans you or your assistant wrote: requirements, table and field names, screens, roles.</li>
          <li>Table and column names and sizes of a database you connected, and counts of copied rows.</li>
          <li>Never: passwords, card numbers, API keys, secret values, or the records inside your apps.</li>
        </ul>
        <p>Details: <a class="text-link" href="privacy.html">Privacy policy</a>.</p>
""", white=True) \
+ section("support", "Support", "Get help", None,
    """        <p>Email <a class="text-link" href="mailto:info@neopric.com?subject=Connector">info@neopric.com</a>. Troubleshooting: <a class="text-link" href="docs.html#troubleshooting">First app guide</a>.</p>
""")
page("connector.html", "Connector · NeoApps.AI", "Use NeoApps Cloud from Claude or ChatGPT: what the connector does, what data it shares, and how to get help.", con)

priv = section(None, "Privacy", "Privacy policy", "Last updated 4 December 2026. This policy covers NeoApps Cloud (cloud.neoapps.ai), the NeoApps connector for AI assistants, and this website. NeoApps is run by Neopric Inc. (“we”).",
    "", first=True) \
+ section("collect", "", "What we collect", None,
    """        <ul class="plain-list">
          <li><strong>Account:</strong> company name, email, username, a password hash (never the password), plan and billing status.</li>
          <li><strong>Payments:</strong> handled by Stripe. We keep the Stripe customer and subscription ids, not card numbers.</li>
          <li><strong>App plans:</strong> requirements, table and field names, screens and roles you or your assistant save.</li>
          <li><strong>App data:</strong> the records, files and secret settings in apps you publish. You control this data; we host it for you.</li>
          <li><strong>Connected databases:</strong> the connection you enter on our page (stored encrypted) and the rows you choose to copy.</li>
          <li><strong>Usage and logs:</strong> sign-ins, publishes, errors, IP addresses, and storage used, to run, secure and bill the service.</li>
        </ul>
""", white=True) \
+ section("connector", "", "The connector and your assistant", None,
    """        <p>When you connect NeoApps to an AI assistant (such as Claude or ChatGPT), the connector returns to the assistant: app names, status, web addresses, region and storage used; your plan; app plans (requirements, table and field names, screens, roles); and table and column names, sizes and copy counts of a database you connected. It never returns passwords, card numbers, API keys, secret values or the records in your apps. What the assistant does with that information is covered by its provider's privacy policy.</p>
""") \
+ section("use", "", "How we use it", None,
    """        <ul class="plain-list">
          <li>To build, host, back up and bill your apps, and to keep the service secure.</li>
          <li>To email you about your account (sign-in help, billing, service changes).</li>
          <li>We don't sell personal data and don't use your app data to train AI models. (If an app owner turns on demo AI, see NVIDIA below.)</li>
        </ul>
""", white=True) \
+ section("access", "", "Who can access app data", None,
    """        <p>Each serverless app reads its own database, files and secrets with its own identity. Our control plane can create, update and delete apps but has no right to read their databases, files or secrets, and every database sign-in is logged. See <a class="text-link" href="security.html">Security</a>.</p>
""") \
+ section("share", "", "Who we share it with", None,
    """        <ul class="plain-list">
          <li><strong>Microsoft Azure:</strong> hosting, databases, storage and email delivery, in the region you choose.</li>
          <li><strong>Stripe:</strong> payments. For apps that take card payments, the app owner's business, ID and bank details are entered in Stripe's own form and go to Stripe, not to us; we keep only their Stripe account id and whether it can take payments, and we keep 1% of each card payment.</li>
          <li><strong>AI providers you choose:</strong> only when you turn on AI in an app with your own key; the app sends the data its AI features need to that provider.</li>
          <li><strong>NVIDIA (demo AI only):</strong> if an app owner turns on NeoApps demo AI instead of adding their own key, the questions and files people send to that app's AI go to NVIDIA's free trial service, which may use them to improve its products. The owner agrees to this first, and the app shows a notice to everyone using its AI. Demo AI isn't meant for confidential or personal information; adding your own key replaces it.</li>
          <li>When the law requires it.</li>
        </ul>
""", white=True) \
+ section("keep", "", "How long we keep it", None,
    """        <p>Account and app data are kept while your account is open. When you delete an app, a final backup is kept 30 days, then deleted. When you close your account, your apps are paused and closed after 30 days. Billing records are kept as tax law requires.</p>
""") \
+ section("rights", "", "Your choices", None,
    """        <p>You can view, export and delete your apps and their data, and ask us to access, correct or delete your account data, by emailing <a class="text-link" href="mailto:info@neopric.com?subject=Privacy">info@neopric.com</a>. We answer within 30 days.</p>
        <p>NeoApps is a business service for adults: you must be at least 18 to open an account, and we don't knowingly collect personal information from anyone under 18. If you think someone under 18 has given us personal information, email us and we'll delete it.</p>
        <p>We'll post changes here and email account owners about important ones.</p>
""", white=True)
page("privacy.html", "Privacy · NeoApps.AI", "How NeoApps Cloud and the NeoApps connector handle your data.", priv)

terms = section(None, "Terms", "Terms of service", f"Last updated {UPDATED}. These terms cover NeoApps Cloud (cloud.neoapps.ai) and the NeoApps connector, run by Neopric Inc. The open-source generator is covered by its own license on GitHub.",
    "", first=True) \
+ section("account", "", "Your account", None,
    """        <ul class="plain-list">
          <li>Keep your sign-in safe. You're responsible for what happens in your account and in the apps you publish.</li>
          <li>NeoApps is a business service for adults. It isn't intended for children, and you must be at least 18 to open an account.</li>
          <li>Paid plans renew until cancelled. You can cancel any time from the billing page; the plan runs to the end of the period you paid for.</li>
        </ul>
""", white=True) \
+ section("content", "", "Your apps and data", None,
    """        <ul class="plain-list">
          <li>You own your plans, apps and data. You give us the rights needed to host, build and back them up for you.</li>
          <li>Only copy data into NeoApps that you're allowed to use.</li>
          <li>Don't use NeoApps for anything illegal, to harm others, to send spam, or to attack other systems.</li>
          <li>AI assistants and AI features can make mistakes. Review plans and results before you rely on them.</li>
        </ul>
""") \
+ section("service", "", "The service", None,
    """        <ul class="plain-list">
          <li>We work to keep NeoApps available and your data backed up, but the service is provided “as is”, without warranties to the extent the law allows.</li>
          <li>To the extent the law allows, our liability is limited to the amount you paid us in the 12 months before the claim.</li>
          <li>We may suspend accounts that break these terms or don't pay, after notice where we can give it.</li>
          <li>We may change these terms; we'll post the new version here and email account owners about important changes.</li>
        </ul>
        <p>Questions: <a class="text-link" href="mailto:info@neopric.com?subject=Terms">info@neopric.com</a>.</p>
""", white=True)
page("terms.html", "Terms · NeoApps.AI", "The terms for using NeoApps Cloud and the NeoApps connector.", terms)

(ROOT / "sitemap.xml").write_text('<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n'
    + "".join(f"  <url><loc>{u}</loc></url>\n" for u in PAGES) + "</urlset>\n")
(ROOT / "robots.txt").write_text(f"User-agent: *\nAllow: /\n\nSitemap: {SITE}sitemap.xml\n")
print("built", [p.name for p in ROOT.glob("*.html")])
