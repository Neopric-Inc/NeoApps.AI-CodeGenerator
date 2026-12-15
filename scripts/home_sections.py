"""Home page sections for neoapps.ai: the hub animation, the app wall and the feature slider.

Imported by build_website.py. Plain HTML, CSS and a little JavaScript (no libraries); every animation stops for
people who turn off motion. The data below is the same as the design canvas these were drawn on.
"""
import json
from html import escape

DATA = json.loads(r"""{
"cards": [
{
"title": "App from a plan",
"desc": "Describe it to Claude, ChatGPT or Gemini. Get a real app.",
"bg": "linear-gradient(160deg,#1b2f72,#3b5bdb)",
"chat": [
{
"me": true,
"x": "Track claims, adjusters and photos.",
"them": false
},
{
"me": false,
"x": "Planned: 6 tables, 14 screens, 3 roles.",
"them": true
}
],
"rows": [],
"hasHead": false,
"hasBig": false,
"hasChat": true,
"hasRows": false,
"head": "",
"big": "",
"sub": ""
},
{
"title": "See it first",
"desc": "Every screen, field and permission before anything is built.",
"bg": "linear-gradient(160deg,#3b1f57,#7b4fa0)",
"head": "Plan preview",
"rows": [
{
"l": "Claims list",
"r": "Ready",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Claim form",
"r": "Ready",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Who can do what",
"r": "Ready",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Issues to fix",
"r": "0",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": true,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"big": "",
"sub": ""
},
{
"title": "Change it anytime",
"desc": "Add a field, a table or a rule. Every record stays.",
"bg": "linear-gradient(160deg,#163d2e,#2f6b4f)",
"head": "Add “Severity” to Claims",
"big": "1,284",
"sub": "records kept",
"rows": [
{
"l": "Backup",
"r": "Done",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Update",
"r": "Done",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": true,
"hasBig": true,
"hasChat": false,
"hasRows": true
},
{
"title": "Your look, any device",
"desc": "Your layout and colors. Installs on phones and desktops.",
"bg": "linear-gradient(160deg,#6b2e14,#b5653a)",
"rows": [
{
"l": "Menu",
"r": "Top bar",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Theme",
"r": "Dark",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Install",
"r": "Phone · Desktop",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Custom screens",
"r": "3",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
},
{
"title": "Hosted and secure",
"desc": "One click to go live, on your own domain if you like. Data in the US, Canada or India.",
"bg": "linear-gradient(160deg,#0f3d4a,#2a7f8f)",
"rows": [
{
"l": "Sign-in",
"r": "Lockout · safe sessions",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Database",
"r": "MySQL · Azure SQL",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Region",
"r": "United States",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Address",
"r": "app.yourcompany.com",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
},
{
"title": "Health data, protected",
"desc": "HIPAA safeguards with one switch. We sign a BAA.",
"bg": "linear-gradient(160deg,#2b1f4f,#5b4bb0)",
"head": "Access log",
"rows": [
{
"l": "Dr. Lee viewed",
"r": "Patient #12",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Nurse Kim updated",
"r": "Visit #48",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Two-step sign-in",
"r": "On",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Verify log",
"r": "All intact",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": true,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"big": "",
"sub": ""
},
{
"title": "Data and dashboards",
"desc": "Tables, forms and numbers at a glance. Excel in and out.",
"bg": "linear-gradient(160deg,#163d2e,#2f6b4f)",
"head": "Revenue this month",
"big": "$48,210",
"sub": "+18% vs last month",
"rows": [
{
"l": "Import from Excel",
"r": "1,204 rows",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Export",
"r": "CSV",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": true,
"hasBig": true,
"hasChat": false,
"hasRows": true
},
{
"title": "Approvals and signatures",
"desc": "Steps before anything is done, signed by the right person.",
"bg": "linear-gradient(160deg,#1b2f72,#3b5bdb)",
"head": "EXP-2026-00418 · $1,240",
"rows": [
{
"l": "Submitted",
"r": "Maya",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Manager",
"r": "Signed",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Finance",
"r": "Waiting",
"t": "warn",
"ok": false,
"warn": true,
"dark": false,
"plain": false
},
{
"l": "Paid",
"r": "",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": true,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"big": "",
"sub": ""
},
{
"title": "The right people, the right data",
"desc": "Roles, customer portals and separate customers.",
"bg": "linear-gradient(160deg,#3b1f57,#7b4fa0)",
"rows": [
{
"l": "Admin",
"r": "Everything",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Adjuster",
"r": "Own claims",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Customer",
"r": "Own orders only",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Hidden from staff",
"r": "Salary",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
},
{
"title": "Rules that hold",
"desc": "Spending limits, automatic numbers and an audit trail.",
"bg": "linear-gradient(160deg,#6b2e14,#b5653a)",
"rows": [
{
"l": "Sales budget",
"r": "$2,480 / $2,500",
"t": "warn",
"ok": false,
"warn": true,
"dark": false,
"plain": false
},
{
"l": "Next invoice",
"r": "INV-2026-00045",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Sam changed the price",
"r": "1h",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Ana was refused",
"r": "2h",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
},
{
"title": "AI agents",
"desc": "They read documents, draft records and wait for your OK.",
"bg": "linear-gradient(160deg,#5e1726,#b23a4d)",
"head": "Resume · Jordan Lee",
"big": "82",
"sub": "/ 100 fit, drafted by AI",
"rows": [
{
"l": "",
"r": "Approve",
"t": "dark",
"ok": false,
"warn": false,
"dark": true,
"plain": false
},
{
"l": "Edit",
"r": "",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": true,
"hasBig": true,
"hasChat": false,
"hasRows": true
},
{
"title": "Voice agents",
"desc": "An AI interviewer asks out loud. People talk, tap or type.",
"bg": "linear-gradient(160deg,#163d2e,#2f6b4f)",
"head": "Listening… 3 of 12",
"chat": [
{
"me": false,
"x": "What happened?",
"them": true
},
{
"me": true,
"x": "A pipe burst in the kitchen on Tuesday.",
"them": false
}
],
"rows": [],
"hasHead": true,
"hasBig": false,
"hasChat": true,
"hasRows": false,
"big": "",
"sub": ""
},
{
"title": "Ask your files and data",
"desc": "Plain questions. Answers with sources.",
"bg": "linear-gradient(160deg,#1b2f72,#3b5bdb)",
"chat": [
{
"me": true,
"x": "Which jobs ran over budget?",
"them": false
},
{
"me": false,
"x": "3 jobs: Elm St +12%, Bay Rd +8%, Pine Ave +3%.",
"them": true
}
],
"rows": [],
"hasHead": false,
"hasBig": false,
"hasChat": true,
"hasRows": false,
"head": "",
"big": "",
"sub": ""
},
{
"title": "AI on the device",
"desc": "Camera and photo AI that runs on the phone. Private and free.",
"bg": "linear-gradient(160deg,#3b1f57,#7b4fa0)",
"head": "Damage photo",
"rows": [
{
"l": "Water stain",
"r": "Found",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Uploaded to AI",
"r": "No",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Saved to claim",
"r": "CLM-0042",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": true,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"big": "",
"sub": ""
},
{
"title": "Team chat and calls",
"desc": "Messages, read receipts and video calls for up to 4.",
"bg": "linear-gradient(160deg,#0f3d4a,#2a7f8f)",
"head": "# site-team · 4 in call",
"chat": [
{
"me": false,
"x": "Crane arrives 7 am.",
"them": true
},
{
"me": true,
"x": "On it ✓✓",
"them": false
}
],
"rows": [],
"hasHead": true,
"hasBig": false,
"hasChat": true,
"hasRows": false,
"big": "",
"sub": ""
},
{
"title": "Customer messages",
"desc": "Email, SMS and WhatsApp to people outside the app.",
"bg": "linear-gradient(160deg,#5e1726,#b23a4d)",
"rows": [
{
"l": "WhatsApp",
"r": "Delivered",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Email",
"r": "Sent",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "SMS",
"r": "Tomorrow 9 am",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Opted out",
"r": "Never sent",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
},
{
"title": "Forms, invites and public pages",
"desc": "Share a form like Google Forms. Invite by link.",
"bg": "linear-gradient(160deg,#163d2e,#2f6b4f)",
"head": "Apply: Site supervisor",
"rows": [
{
"l": "Responses",
"r": "38",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Files",
"r": "Resumes on",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "Invite link",
"r": "Adjuster role",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Closes",
"r": "Dec 20",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
}
],
"chat": [],
"hasHead": true,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"big": "",
"sub": ""
},
{
"title": "Get paid",
"desc": "Card online or pay at pickup. The amount comes from your data.",
"bg": "linear-gradient(160deg,#6b2e14,#b5653a)",
"head": "Order #1043",
"big": "$24",
"sub": "Cinnamon rolls, box of 6",
"rows": [
{
"l": "",
"r": "Pay by card",
"t": "dark",
"ok": false,
"warn": false,
"dark": true,
"plain": false
},
{
"l": "Pay at pickup",
"r": "",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": true,
"hasBig": true,
"hasChat": false,
"hasRows": true
},
{
"title": "Runs on its own",
"desc": "Schedules, reminders and live updates on every screen.",
"bg": "linear-gradient(160deg,#1b2f72,#3b5bdb)",
"rows": [
{
"l": "Every Monday, 9 am",
"r": "Report sent",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
},
{
"l": "No timesheet today",
"r": "Reminded 6",
"t": "",
"ok": false,
"warn": false,
"dark": false,
"plain": true
},
{
"l": "Van 14",
"r": "12 min late",
"t": "warn",
"ok": false,
"warn": true,
"dark": false,
"plain": false
},
{
"l": "Board",
"r": "Updated live",
"t": "ok",
"ok": true,
"warn": false,
"dark": false,
"plain": false
}
],
"chat": [],
"hasHead": false,
"hasBig": false,
"hasChat": false,
"hasRows": true,
"head": "",
"big": "",
"sub": ""
}
],
"tabs": [
"Build it",
"Run it",
"AI that works",
"Reach everyone"
],
"starts": [
0,
5,
10,
14
],
"rows": [
[
{
"k": "voice",
"title": "Claim intake interview",
"bg": "linear-gradient(135deg,#163d2e,#2f6b4f)"
},
{
"k": "approve",
"title": "Expense approvals",
"bg": "linear-gradient(135deg,#1b2f72,#3b5bdb)"
},
{
"k": "map",
"title": "Facility map",
"bg": "linear-gradient(135deg,#3b1f57,#7b4fa0)"
},
{
"k": "numbers",
"title": "Invoice tracker",
"bg": "linear-gradient(135deg,#6b2e14,#b5653a)"
},
{
"k": "chat",
"title": "Site team chat",
"bg": "linear-gradient(135deg,#0f3d4a,#2a7f8f)"
},
{
"k": "form",
"title": "Job application form",
"bg": "linear-gradient(135deg,#5e1726,#b23a4d)"
}
],
[
{
"k": "ai",
"title": "Resume screening agent",
"bg": "linear-gradient(135deg,#5e1726,#b23a4d)"
},
{
"k": "shop",
"title": "Bakery storefront",
"bg": "linear-gradient(135deg,#163d2e,#2f6b4f)"
},
{
"k": "msg",
"title": "Booking reminders",
"bg": "linear-gradient(135deg,#1b2f72,#3b5bdb)"
},
{
"k": "dash",
"title": "Sales dashboard",
"bg": "linear-gradient(135deg,#6b2e14,#b5653a)"
},
{
"k": "report",
"title": "Weekly report",
"bg": "linear-gradient(135deg,#3b1f57,#7b4fa0)"
},
{
"k": "budget",
"title": "Team budgets",
"bg": "linear-gradient(135deg,#0f3d4a,#2a7f8f)"
}
],
[
{
"k": "audit",
"title": "Audit trail",
"bg": "linear-gradient(135deg,#3b1f57,#7b4fa0)"
},
{
"k": "ask",
"title": "Ask your data",
"bg": "linear-gradient(135deg,#0f3d4a,#2a7f8f)"
},
{
"k": "portal",
"title": "Customer portal",
"bg": "linear-gradient(135deg,#163d2e,#2f6b4f)"
},
{
"k": "route",
"title": "Delivery routes",
"bg": "linear-gradient(135deg,#1b2f72,#3b5bdb)"
},
{
"k": "lang",
"title": "Bilingual clinic app",
"bg": "linear-gradient(135deg,#5e1726,#b23a4d)"
},
{
"k": "fleet",
"title": "Robot fleet",
"bg": "linear-gradient(135deg,#6b2e14,#b5653a)"
}
]
],
"K": {
"voice": "<div style=\"display:flex;align-items:center;gap:8px\"><span class=\"dot\" style=\"background:#2f6b4f\"></span><b>Listening…</b><span class=\"lbl\" style=\"margin-left:auto\">3 of 12</span></div>\n<div style=\"margin-top:8px;font-weight:600\">What happened?</div><div style=\"margin-top:6px;background:#eef2ee;border-radius:8px;padding:6px 8px\">“A pipe burst in the kitchen on Tuesday.”</div><div class=\"lbl\" style=\"margin-top:6px\">Saved · Date: 2026-12-01</div>",
"approve": "<div class=\"lbl\">EXP-2026-00418 · $1,240</div><div style=\"display:flex;justify-content:space-between;margin-top:10px\">\n<span class=\"mstep on\">✓</span><span class=\"mline on\"></span><span class=\"mstep on\">✓</span><span class=\"mline\"></span><span class=\"mstep cur\"></span><span class=\"mline\"></span><span class=\"mstep\"></span></div>\n<div style=\"display:flex;justify-content:space-between;margin-top:4px\" class=\"lbl\"><span>Submit</span><span>Manager</span><span>Finance</span><span>Paid</span></div><div style=\"margin-top:8px;display:flex;gap:6px\"><span class=\"pill dark\">Approve</span><span class=\"pill\">Signed by Maya</span></div>",
"map": "<div style=\"display:flex;justify-content:space-between\"><b>Building B · Floor 2</b><span style=\"color:#b23a4d;font-weight:600\">3 open</span></div>\n<div style=\"margin-top:8px;height:72px;border:2px solid #222;border-radius:4px;position:relative;display:grid;grid-template-columns:2fr 1fr 1fr\"><div style=\"border-right:2px solid #222\"></div><div style=\"border-right:2px solid #222\"></div><div></div>\n<span class=\"pin\" style=\"left:22%;top:40%\">1</span><span class=\"pin\" style=\"left:58%;top:30%\">2</span><span class=\"pin ok\" style=\"left:84%;top:58%\">✓</span></div>",
"numbers": "<div class=\"lbl\">Invoices</div><div class=\"lr\"><b>INV-2026-00042</b><span class=\"pill ok\">Paid</span></div><div class=\"lr\"><b>INV-2026-00043</b><span class=\"pill\">Sent</span></div><div class=\"lr\"><b>INV-2026-00044</b><span class=\"pill warn\">Overdue</span></div>",
"chat": "<div style=\"display:flex;justify-content:space-between;align-items:center\"><b># site-team</b><span class=\"pill dark\">Call · 4 in</span></div>\n<div style=\"margin-top:8px;background:#eef1f6;border-radius:10px;padding:6px 8px;width:80%\">Crane arrives 7 am.</div><div style=\"margin:6px 0 0 auto;background:#3b5bdb;color:#fff;border-radius:10px;padding:6px 8px;width:62%\">On it ✓✓</div><div class=\"lbl\" style=\"margin-top:6px\">Priya is typing…</div>",
"form": "<b>Apply: Site supervisor</b><div class=\"field\">Full name</div><div class=\"field\">Email</div><div class=\"field\" style=\"border-style:dashed\">Upload resume.pdf</div><span class=\"pill dark\" style=\"margin-top:6px\">Submit</span>",
"ai": "<div class=\"lbl\">New application · Jordan Lee</div><div style=\"display:flex;align-items:baseline;gap:6px;margin-top:6px\"><span class=\"big\">82</span><span class=\"lbl\">/ 100 fit</span></div>\n<div class=\"lbl\" style=\"margin-top:4px\">“6 years site experience, OSHA 30.”</div><div style=\"margin-top:8px;display:flex;gap:6px\"><span class=\"pill dark\">Approve</span><span class=\"pill\">Edit</span><span class=\"lbl\" style=\"margin-left:auto\">Drafted by AI</span></div>",
"shop": "<div style=\"display:flex;gap:10px;align-items:center\"><div style=\"width:44px;height:44px;border-radius:10px;background:linear-gradient(135deg,#f3c98b,#c9853f)\"></div><div><b>Cinnamon rolls</b><div class=\"lbl\">Box of 6</div></div><b style=\"margin-left:auto\">$24</b></div>\n<div style=\"display:flex;gap:6px;margin-top:10px\"><span class=\"pill dark\">Pay by card</span><span class=\"pill\">Pay at pickup</span></div><div class=\"lbl\" style=\"margin-top:8px\">Order #1043 · Ready 3 pm</div>",
"msg": "<div class=\"lr\"><span>WhatsApp</span><span class=\"pill ok\">Delivered</span></div><div class=\"lr\"><span>Email</span><span class=\"pill ok\">Sent</span></div><div class=\"lr\"><span>SMS</span><span class=\"pill\">Tomorrow 9 am</span></div><div class=\"lbl\" style=\"margin-top:4px\">“Your appointment is Friday at 10.”</div>",
"dash": "<div class=\"lbl\">Revenue this month</div><div class=\"big\">$48,210 <span style=\"font-size:11px;color:#2f6b4f\">+18%</span></div>\n<div style=\"display:flex;align-items:flex-end;gap:5px;height:46px;margin-top:6px\"><i style=\"height:30%\"></i><i style=\"height:45%\"></i><i style=\"height:38%\"></i><i style=\"height:60%\"></i><i style=\"height:52%\"></i><i style=\"height:74%\"></i><i style=\"height:88%;background:#b5653a\"></i></div>",
"report": "<div class=\"lr\"><span>Every Monday, 9 am</span><span class=\"ok-t\">✓</span></div><div class=\"lr\"><span>Pull this week’s orders</span><span class=\"ok-t\">✓</span></div><div class=\"lr\"><span>Build the summary</span><span class=\"ok-t\">✓</span></div><div class=\"lr\"><span>Email 6 managers</span><span class=\"pill ok\">Sent</span></div>",
"budget": "<div class=\"lr\"><span>Marketing</span><b>$1,620 / $2,000</b></div><div class=\"bar\"><span style=\"width:81%\"></span></div><div class=\"lr\" style=\"margin-top:6px\"><span>Sales</span><b>$2,480 / $2,500</b></div><div class=\"bar\"><span style=\"width:99%;background:#b23a4d\"></span></div><div class=\"lbl\" style=\"margin-top:6px\">Over the limit → sent to the director</div>",
"audit": "<div class=\"lr\"><span><b>Maya</b> approved EXP-418</span><span class=\"lbl\">2m</span></div><div class=\"lr\"><span><b>AI</b> drafted 3 records</span><span class=\"lbl\">9m</span></div><div class=\"lr\"><span><b>Sam</b> changed the price</span><span class=\"lbl\">1h</span></div><div class=\"lr\"><span><b>Ana</b> was refused</span><span class=\"lbl\">2h</span></div>",
"ask": "<div style=\"margin-left:auto;background:#3b5bdb;color:#fff;border-radius:10px;padding:6px 8px;width:78%\">Which jobs ran over budget?</div><div style=\"margin-top:6px;background:#eef1f6;border-radius:10px;padding:6px 8px;width:88%\">3 jobs: Elm St (+12%), Bay Rd (+8%), Pine Ave (+3%).</div><div class=\"lbl\" style=\"margin-top:6px\">From 214 jobs · sources</div>",
"portal": "<div class=\"lbl\">Welcome back, Harbor Dental</div><div class=\"lr\"><span>Order #881</span><span class=\"pill\">In production</span></div><div class=\"lr\"><span>Order #874</span><span class=\"pill ok\">Delivered</span></div><div class=\"lr\"><span>Invoice INV-0091</span><span class=\"pill dark\">Pay $640</span></div>",
"route": "<div style=\"height:78px;border-radius:8px;background:#e7ecef;position:relative;overflow:hidden\"><div style=\"position:absolute;left:8%;top:62%;width:70%;height:3px;background:#3b5bdb;transform:rotate(-14deg);transform-origin:left\"></div><span class=\"pin\" style=\"left:10%;top:56%;background:#3b5bdb\">●</span><span class=\"pin\" style=\"left:74%;top:22%;background:#2f6b4f\">●</span></div><div class=\"lr\" style=\"margin-top:6px\"><b>Van 14</b><span class=\"pill warn\">12 min late</span></div>",
"lang": "<div style=\"display:flex;gap:6px\"><span class=\"pill dark\">English</span><span class=\"pill\">Français</span><span class=\"pill\">العربية</span></div><div style=\"margin-top:10px;font-weight:600\">Bienvenue, Dr Martin</div><div class=\"lbl\">Rendez-vous aujourd’hui : 12</div><div class=\"lbl\" style=\"margin-top:4px\">42 languages · right-to-left</div>",
"fleet": "<div class=\"lr\"><span><span class=\"dot\" style=\"background:#2f6b4f\"></span> R-07 Picking</span><b>98%</b></div><div class=\"lr\"><span><span class=\"dot\" style=\"background:#2f6b4f\"></span> R-12 Charging</span><b>41%</b></div><div class=\"lr\"><span><span class=\"dot\" style=\"background:#b23a4d\"></span> R-03 Stopped</span><span class=\"pill warn\">Alert</span></div><div class=\"lbl\">Live · updates instantly</div>"
}
}""")

G = {"g": "linear-gradient(135deg,#163d2e,#2f6b4f)", "b": "linear-gradient(135deg,#1b2f72,#3b5bdb)", "p": "linear-gradient(135deg,#3b1f57,#7b4fa0)",
     "r": "linear-gradient(135deg,#6b2e14,#b5653a)", "t": "linear-gradient(135deg,#0f3d4a,#2a7f8f)", "red": "linear-gradient(135deg,#5e1726,#b23a4d)"}

# (title, colour, mini screen); None = coming soon
CHIPS = [
    ("Database", "t", '<div class="lr"><b>claim</b><b>status</b></div><div class="lr"><span>CLM-041</span><span class="pill ok">Open</span></div><div class="lr"><span>CLM-042</span><span class="pill">Review</span></div>'),
    ("Custom API", "p", '<div class="code">GET /v1/api/Claims<br><span class="ok-t">200</span> · 24 rows<br>POST /v1/api/Claims<br><span class="ok-t">201</span> · created</div>'),
    ("Frontend", "b", '<div style="display:flex;gap:5px;height:58px"><div style="width:22%;background:#e3e6eb;border-radius:4px"></div><div style="flex:1;display:grid;grid-template-columns:1fr 1fr;gap:4px"><i></i><i></i><i></i><i></i></div></div>'),
    ("Sign-in and roles", "g", '<div class="field">maya@harbor.co</div><div style="margin-top:6px"><span class="pill dark">Adjuster</span> <span class="pill ok">Signed in</span></div>'),
    ("AI agents", "red", '<div class="lbl">Resume · Jordan Lee</div><div><span class="big">82</span><span class="lbl"> / 100</span></div><span class="pill dark">Approve</span>'),
    ("Voice agents", "g", '<div class="lbl">Listening…</div><div class="wave"><i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i></div><div class="lbl">“Pipe burst Tuesday.”</div>'),
    ("Chat and calls", "t", '<div class="bub">Crane at 7 am.</div><div class="bub me">On it ✓✓</div><span class="pill dark">4 in call</span>'),
    ("Payments", "r", '<div class="lr"><span>Cinnamon rolls</span><b>$24</b></div><div style="margin-top:6px"><span class="pill dark">Pay by card</span></div><div class="lbl" style="margin-top:4px">or at pickup</div>'),
    ("Messages", "b", '<div class="lr"><span>WhatsApp</span><span class="pill ok">Delivered</span></div><div class="lr"><span>Email</span><span class="pill ok">Sent</span></div><div class="lr"><span>SMS</span><span class="pill">9 am</span></div>'),
    ("Connectors", None, ""), ("E-sign", None, ""), ("Bookings", None, ""),
]

CSS = """
    .hub { position: relative; height: 780px; margin-top: 8px; overflow: hidden; }
    .hub-core { position: absolute; left: 50%; top: 50%; transform: translate(-50%,-50%); width: 120px; height: 120px; border-radius: 50%; background: var(--accent); color: var(--accent-ink); display: grid; place-items: center; font-weight: 700; font-size: 19px; letter-spacing: -.02em; z-index: 2; animation: hubcore 11s ease-out infinite; }
    .hub-chip { position: absolute; width: 176px; height: 124px; box-sizing: border-box; border-radius: 14px; padding: 9px; display: flex; flex-direction: column; gap: 7px; color: #fff; font-size: 13px; font-weight: 600; box-shadow: 0 10px 28px rgba(0,0,0,.4), inset 0 0 0 1px rgba(255,255,255,.08); animation: hubchip 11s cubic-bezier(.2,.7,.3,1.2) infinite both; }
    .hub-chip .mini { padding: 7px 8px; font-size: 10.5px; } .hub-chip .mini .lr { padding: 2px 0 } .hub-chip .mini .pill { font-size: 10px; padding: 1px 6px } .hub-chip .mini .big { font-size: 18px }
    .hub-chip .mini .code { font: 10px/1.5 ui-monospace, Menlo, monospace; color: #16171a } .hub-chip .mini i { display: block; background: #d7dbe2; border-radius: 3px }
    .hub-chip .mini .wave { display: flex; align-items: center; gap: 3px; height: 26px; margin: 3px 0 } .hub-chip .mini .wave i { flex: 1; background: #2f6b4f; border-radius: 2px; animation: wave 1s ease-in-out infinite alternate } .hub-chip .mini .wave i:nth-child(odd) { animation-delay: .3s } .hub-chip .mini .wave i:nth-child(3n) { animation-delay: .6s }
    .hub-chip .mini .bub { border-radius: 8px; padding: 3px 6px; margin-bottom: 3px; background: #eef1f6; width: 78% } .hub-chip .mini .bub.me { margin-left: auto; background: #3b5bdb; color: #fff; width: 55% }
    @keyframes hubbob { 50% { transform: translateY(-4px) } }
    @keyframes wave { from { height: 20% } to { height: 100% } }
    .hub-chip.soon { width: auto; height: auto; padding: 10px 14px; background: none; border: 1px dashed #3a3e46; box-shadow: none; color: var(--faint); font-size: 13px; }
    .hub-chip.soon small { display: block; font: 500 10px/1.3 ui-monospace, Menlo, monospace; letter-spacing: .12em; margin-top: 2px; }
    .hub-line { position: absolute; left: 50%; top: calc(50% + 88px); transform: translateX(-50%); width: min(92%, 660px); box-sizing: border-box; background: #101114; border: 1px solid #1f2125; border-radius: 12px; padding: 14px 18px; font: 13px/1.7 ui-monospace, "JetBrains Mono", Menlo, monospace; color: #c7cbd1; z-index: 3; animation: hubline 11s ease-out infinite both; }
    .hub-line span { color: var(--faint); }
    @keyframes hubchip { 0% { opacity: 0; left: var(--l); top: var(--t); transform: translate(-50%,-50%) scale(.5) } 6% { opacity: 1; transform: translate(-50%,-50%) scale(1) } 28% { transform: translate(-50%, calc(-50% - 6px)) } 48% { left: var(--l); top: var(--t); opacity: 1; transform: translate(-50%,-50%) } 64%, 100% { left: 50%; top: 50%; opacity: 0; transform: translate(-50%,-50%) scale(.3) } }
    @keyframes hubline { 0%, 62% { opacity: 0; transform: translate(-50%, 8px) } 70%, 94% { opacity: 1; transform: translate(-50%, 0) } 100% { opacity: 0 } }
    @keyframes hubcore { 0%, 58%, 74%, 100% { box-shadow: 0 0 0 0 rgba(122,162,255,0) } 64% { box-shadow: 0 0 0 22px rgba(122,162,255,.18) } }
    .wall { margin-top: 8px; overflow: hidden; padding: 6px 0 24px; perspective: 1400px; -webkit-mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); }
    .wall-tilt { transform: rotateX(10deg); transform-origin: center top; }
    .wall-track { display: flex; gap: 18px; width: max-content; padding: 9px 0; animation: wallslide 62s linear infinite; }
    .wall-track.r2 { animation-duration: 74s; animation-direction: reverse; } .wall-track.r3 { animation-duration: 68s; }
    .wall:hover .wall-track { animation-play-state: paused; }
    @keyframes wallslide { from { transform: translateX(0) } to { transform: translateX(-50%) } }
    .wcard { width: 300px; height: 206px; flex: none; border-radius: 18px; padding: 14px; box-sizing: border-box; display: flex; flex-direction: column; gap: 10px; box-shadow: 0 10px 30px rgba(0,0,0,.35), inset 0 0 0 1px rgba(255,255,255,.08); }
    .wcard .ct { color: #fff; font-weight: 600; font-size: 16px; letter-spacing: -.01em; }
    .mini { flex: 1; background: rgba(250,250,248,.96); color: #16171a; border-radius: 12px; padding: 10px 12px; font-size: 12px; line-height: 1.35; overflow: hidden; }
    .mini .lbl { color: #6b7078; font-size: 11px } .mini .big { font-size: 24px; font-weight: 700; letter-spacing: -.02em } .mini .ok-t { color: #2f6b4f; font-weight: 700 }
    .mini .pill, .fpanel .pill { display: inline-block; border: 1px solid #d6d8dc; border-radius: 999px; padding: 2px 8px; font-size: 11px; white-space: nowrap; }
    .mini .pill.dark, .fpanel .pill.dk { background: #16171a; color: #fff; border-color: #16171a } .mini .pill.ok, .fpanel .pill.ok { background: #e3f1e8; color: #1f5a3e; border-color: #cfe6d8 } .mini .pill.warn, .fpanel .pill.warn { background: #fbe7e3; color: #9b2c1f; border-color: #f3cfc8 }
    .mini .lr, .fpanel .lr { display: flex; justify-content: space-between; align-items: center; gap: 8px; padding: 4px 0; border-bottom: 1px solid #eceef0; }
    .mini .mstep { width: 16px; height: 16px; border-radius: 50%; border: 2px solid #c9ccd1; display: grid; place-items: center; font-size: 9px; flex: none } .mini .mstep.on { background: #1b2f72; border-color: #1b2f72; color: #fff } .mini .mstep.cur { border-color: #3b5bdb; box-shadow: inset 0 0 0 3px #fff, inset 0 0 0 8px #3b5bdb } .mini .mline { flex: 1; height: 2px; background: #d6d8dc; align-self: center; margin: 0 4px } .mini .mline.on { background: #1b2f72 }
    .mini .pin { position: absolute; width: 16px; height: 16px; border-radius: 50%; background: #b23a4d; color: #fff; font-size: 9px; display: grid; place-items: center } .mini .pin.ok { background: #2f6b4f } .mini .dot { display: inline-block; width: 8px; height: 8px; border-radius: 50% }
    .mini .field { border: 1px solid #d6d8dc; border-radius: 6px; padding: 4px 8px; margin-top: 5px; color: #6b7078 } .mini .bar { height: 6px; border-radius: 3px; background: #eceef0; margin-top: 3px } .mini .bar span { display: block; height: 6px; border-radius: 3px; background: #3b5bdb } .mini i { flex: 1; background: #d9b49c; border-radius: 3px 3px 0 0; display: block }
    .ftabs { margin: 0 auto; max-width: 820px; display: grid; grid-template-columns: repeat(4, minmax(0,1fr)); gap: 20px; }
    .ftab { background: none; border: 0; cursor: pointer; font: inherit; color: var(--faint); text-align: left; padding: 0; min-height: 44px; display: flex; flex-direction: column; justify-content: flex-end; gap: 10px; font-size: 15px; font-weight: 600; }
    .ftab[aria-selected="true"] { color: var(--ink); }
    .ftab .fbar { display: block; height: 3px; border-radius: 2px; background: #2a2d33; overflow: hidden; } .ftab .fbar span { display: block; height: 3px; width: 0; background: var(--ink); }
    .ftab.done .fbar span { width: 100%; } .ftab.run .fbar span { animation: ffill 7s linear forwards; }
    @keyframes ffill { from { width: 0 } to { width: 100% } }
    .fviewport { margin-top: 48px; overflow: hidden; padding-left: max(24px, calc(50vw - 560px)); }
    .ftrack { display: flex; gap: 20px; transition: transform .8s cubic-bezier(.2,.7,.2,1); }
    .fcard { width: 360px; height: 520px; flex: none; border-radius: 20px; padding: 32px 26px 0; box-sizing: border-box; display: flex; flex-direction: column; align-items: center; text-align: center; gap: 10px; overflow: hidden; color: #fff; box-shadow: inset 0 0 0 1px rgba(255,255,255,.08); }
    .fcard h3 { margin: 0; font-size: 24px; font-weight: 600; letter-spacing: -.02em; } .fcard p { margin: 0; font-size: 15px; line-height: 1.5; color: rgba(255,255,255,.82); max-width: 290px; }
    .fpanel { margin-top: auto; width: 100%; background: rgba(250,250,248,.96); color: #16171a; border-radius: 14px 14px 0 0; padding: 16px; box-sizing: border-box; text-align: left; font-size: 13px; min-height: 250px; }
    .fpanel .lr { padding: 8px 0 } .fpanel .pill { font-size: 12px; padding: 2px 9px } .fpanel .head { color: #6b7078; font-size: 12px; margin-bottom: 4px } .fpanel .bigline { display: flex; align-items: baseline; gap: 8px; margin-bottom: 6px } .fpanel .bigline b { font-size: 34px; letter-spacing: -.02em } .fpanel .bigline span { color: #6b7078; font-size: 12px }
    .fpanel .bub { border-radius: 12px; padding: 8px 10px; margin-top: 8px; max-width: 84%; line-height: 1.4; background: #eef1f6; } .fpanel .bub.me { margin-left: auto; background: #3b5bdb; color: #fff; }
    .center-heading { text-align: center; margin: 0 auto 8px; max-width: 760px; } .center-heading p { color: var(--muted); font-size: 1.06rem; }
    @media (max-width: 700px) { .hub { height: auto; overflow: visible; display: flex; flex-wrap: wrap; justify-content: center; gap: 10px; padding: 8px 0 } .hub-core { position: relative; left: auto; top: auto; transform: none; width: 96px; height: 96px; font-size: 15px; margin: 0 calc(50% - 48px) 10px; animation: none } .hub-chip { position: relative; width: auto; height: auto; font-size: 12px; padding: 8px 11px; white-space: nowrap; animation: hubbob 6s ease-in-out infinite } .hub-chip .mini, .hub-chip.soon small { display: none } .hub-line { position: relative; left: auto; top: auto; transform: none; animation: none; opacity: 1; width: 100%; margin-top: 12px } .hub-core { width: 84px; height: 84px; font-size: 14px } .fcard { width: 300px; height: 480px } .ftabs { gap: 10px } .ftab { font-size: 13px } }
    @media (prefers-reduced-motion: reduce) { .hub-chip { animation: none; left: var(--l); top: var(--t); transform: translate(-50%,-50%) } .hub-line { animation: none; opacity: 1; transform: translateX(-50%) } .hub-core { animation: none } .hub-chip .mini .wave i { animation: none; height: 60% } .wall-track { animation: none } .ftrack { transition: none } .ftab.run .fbar span { animation: none; width: 100% } }
    @media (max-width: 700px) and (prefers-reduced-motion: reduce) { .hub-chip { left: auto; top: auto; transform: none } .hub-line { transform: none } }
"""


def hub_section():
    import math
    chips = []
    for i, (name, colour, mini) in enumerate(CHIPS):
        a = math.radians(i * 30)
        left, top = 50 + 38 * math.sin(a), 50 - 39 * math.cos(a)
        pos = f"--l:{left:.1f}%;--t:{top:.1f}%;animation-delay:{i * .08:.2f}s"
        if colour is None:
            chips.append(f'          <div class="hub-chip soon" style="{pos}">{escape(name)}<small>SOON</small></div>')
        else:
            chips.append(f'          <div class="hub-chip" style="{pos};background:{G[colour]}">{escape(name)}<div class="mini">{mini}</div></div>')
    return f"""    <section class="section" id="everything">
      <div class="wrap">
        <div class="center-heading"><h2>Many tools, logins and bills.</h2><p>NeoApps builds them all into one app.</p></div>
        <div class="hub" aria-label="NeoApps brings database, custom API, frontend, sign-in, AI agents, voice agents, chat, payments and messages into one app; connectors, e-sign and bookings are coming soon">
          <div class="hub-core" aria-hidden="true">neoapps</div>
{chr(10).join(chips)}
          <div class="hub-line" aria-hidden="true"><span># your custom app, on neoapps</span><br>database · custom api · frontend · sign-in · AI agents · voice agents · chat · payments · messages<br><span>~ soon</span> connectors · e-sign · bookings</div>
        </div>
        <p style="text-align:center;font-size:1.2rem;font-weight:600;margin-top:8px">One plan, one login, one bill.</p>
      </div>
    </section>
"""


def wall_section():
    tracks = []
    for i, row in enumerate(DATA["rows"]):
        cards = "".join(f'<div class="wcard" style="background:{c["bg"]}"><div class="ct">{escape(c["title"])}</div><div class="mini">{DATA["K"][c["k"]]}</div></div>' for c in row)
        # the row twice, so the slide loops without a gap; the copy is hidden from screen readers
        tracks.append(f'          <div class="wall-track r{i + 1}">{cards}<div style="display:contents" aria-hidden="true">{cards}</div></div>')
    return f"""    <section class="section" id="apps">
      <div class="wrap"><div class="center-heading"><h2>Every team runs what it needs most.</h2></div></div>
      <div class="wall"><div class="wall-tilt">
{chr(10).join(tracks)}
      </div></div>
      <div class="wrap"><p style="text-align:center;margin-top:28px"><a class="text-link" href="recipes.html">Browse the recipes →</a></p></div>
    </section>
"""


def _panel(c):
    out = []
    if c.get("hasHead"):
        out.append(f'<div class="head">{escape(c["head"])}</div>')
    if c.get("hasBig"):
        out.append(f'<div class="bigline"><b>{escape(c["big"])}</b><span>{escape(c["sub"])}</span></div>')
    for m in c.get("chat", []):
        out.append(f'<div class="bub{" me" if m["me"] else ""}">{escape(m["x"])}</div>')
    for r in c.get("rows", []):
        if r["dark"]:
            right = f'<span class="pill dk">{escape(r["r"])}</span>'
        elif r["ok"] or r["warn"]:
            right = f'<span class="pill {"ok" if r["ok"] else "warn"}">{escape(r["r"])}</span>'
        else:
            right = f'<b>{escape(r["r"])}</b>'
        out.append(f'<div class="lr"><span>{escape(r["l"])}</span>{right}</div>')
    return "".join(out)


def features_section():
    tabs = "".join(f'<button class="ftab" role="tab" aria-selected="false" data-tab="{i}">{escape(t)}<span class="fbar"><span></span></span></button>' for i, t in enumerate(DATA["tabs"]))
    cards = "".join(f'<article class="fcard" style="background:{c["bg"]}"><h3>{escape(c["title"])}</h3><p>{escape(c["desc"])}</p><div class="fpanel" aria-hidden="true">{_panel(c)}</div></article>' for c in DATA["cards"])
    return f"""    <section class="section" id="features">
      <div class="wrap"><div class="center-heading"><h2>Everything in one app.</h2></div>
        <div class="ftabs" role="tablist" aria-label="Features">{tabs}</div>
      </div>
      <div class="fviewport"><div class="ftrack" id="ftrack">{cards}</div></div>
      <script>
      (function () {{
        var starts = {json.dumps(DATA["starts"])}, tabs = document.querySelectorAll(".ftab"), track = document.getElementById("ftrack");
        var reduce = matchMedia("(prefers-reduced-motion: reduce)").matches, cur = 0, timer;
        function show(i) {{
          cur = i;
          var step = track.children[1].getBoundingClientRect().left - track.children[0].getBoundingClientRect().left;
          track.style.transform = "translateX(-" + (starts[i] * step) + "px)";
          tabs.forEach(function (t, j) {{
            t.setAttribute("aria-selected", j === i ? "true" : "false");
            t.classList.toggle("done", j < i);
            t.classList.remove("run");
            if (j === i) {{ void t.offsetWidth; t.classList.add("run"); }}
          }});
          clearTimeout(timer);
          if (!reduce) timer = setTimeout(function () {{ show((cur + 1) % tabs.length); }}, 7000);
        }}
        tabs.forEach(function (t, j) {{ t.addEventListener("click", function () {{ show(j); }}); }});
        addEventListener("resize", function () {{ show(cur); }});
        show(0);
      }})();
      </script>
    </section>
"""


LOCK = '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" aria-hidden="true"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/></svg>'

# (label, colour, picture, others, neoapps)
WHY = [
    ("Where you build", "b",
     '<div class="bub me">Build a claims app.</div><div class="cyc" style="margin-top:10px"><span>Claude</span><span>ChatGPT</span><span>Gemini</span></div>',
     "Their editor.", "Your AI chat."),
    ("Paying for AI", "r",
     '<div class="lbl">Credits</div><div class="bar"><span class="drain"></span></div><div class="lbl" style="margin-top:10px">NeoApps</div><div class="bar"><span style="width:100%;background:#2f6b4f"></span></div><div class="lbl" style="margin-top:6px">Same price every month</div>',
     "Pay per change.", "One flat price."),
    ("Who sees what", "g",
     '<div class="lr pop"><span>Adjuster</span><span class="pill ok">Allowed</span></div><div class="lr pop"><span>Client · own claims</span><span class="pill ok">Allowed</span></div><div class="lr pop"><span>Someone else’s claim</span><span class="pill warn">Blocked</span></div>',
     "Hope the code is right.", "Checked on every request."),
    ("Your data", "t",
     f'<div class="vaults"><div>{LOCK}<span>Claims</span></div><div>{LOCK}<span>Bakery</span></div><div>{LOCK}<span>Clinic</span></div></div>',
     "On their platform.", "Locked per app."),
    ("AI inside", "red",
     '<div class="lbl">Agent drafted 3 invoices</div><div class="big" style="font-size:20px;margin:4px 0 8px">$4,280</div><div><span class="pill dark pulse">Approve</span> <span class="lbl">Waiting for Maya</span></div>',
     "Wire it yourself.", "Agents that ask first."),
    ("Where it runs", "p",
     '<div class="cyc col"><span>NeoApps link</span><span>Your cloud</span><span>Self-hosted</span></div>',
     "Their cloud.", "Anywhere you want."),
]

CSS += """
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
    .why-grid { display: grid; grid-template-columns: repeat(3, minmax(0,1fr)); gap: 18px; margin-top: 8px; }
    .wy { min-width: 0; background: #121317; border: 1px solid #1f2125; border-radius: 18px; padding: 12px 12px 18px; display: flex; flex-direction: column; }
    .wy-art { height: 168px; min-width: 0; overflow: hidden; border-radius: 12px; padding: 16px; box-sizing: border-box; display: flex; }
    .wy-art .mini { display: flex; flex-direction: column; justify-content: center; }
    .wy h3 { margin: 16px 6px 8px; font-size: 13px; font-weight: 500; color: var(--faint); letter-spacing: 0; }
    .wy .them { margin: 0 6px; color: var(--faint); font-size: 15px; text-decoration: line-through; text-decoration-color: rgba(138,143,152,.5); }
    .wy .us { margin: 4px 6px 0; color: var(--ink); font-size: 20px; font-weight: 600; letter-spacing: -.02em; }
    .wy .mini .bub { border-radius: 10px; padding: 6px 10px; background: #3b5bdb; color: #fff; margin-left: auto; width: fit-content; }
    .cyc { display: flex; gap: 6px; flex-wrap: wrap; } .cyc.col { flex-direction: column; }
    .cyc span { border: 1px solid #d6d8dc; border-radius: 999px; padding: 4px 10px; font-size: 12px; text-align: center; animation: cyc 6s infinite; }
    .cyc span:nth-child(2) { animation-delay: 2s } .cyc span:nth-child(3) { animation-delay: 4s }
    @keyframes cyc { 0%, 30% { background: #16171a; color: #fff; border-color: #16171a } 36%, 100% { background: transparent; color: #16171a; border-color: #d6d8dc } }
    .mini .bar .drain { width: 100%; background: #b5653a; animation: drain 6s ease-in-out infinite; }
    @keyframes drain { 0% { width: 100% } 80%, 100% { width: 8% } }
    .mini .pop { animation: pop 6s infinite both; } .mini .pop:nth-child(2) { animation-delay: .6s } .mini .pop:nth-child(3) { animation-delay: 1.2s }
    @keyframes pop { 0% { opacity: 0; transform: translateY(4px) } 8%, 85% { opacity: 1; transform: none } 100% { opacity: 0 } }
    .vaults { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
    .vaults div { border: 1px solid #d6d8dc; border-radius: 10px; padding: 14px 4px; display: flex; flex-direction: column; align-items: center; gap: 6px; font-size: 11px; color: #0f3d4a; animation: vault 6s infinite; }
    .vaults div:nth-child(2) { animation-delay: 2s } .vaults div:nth-child(3) { animation-delay: 4s }
    @keyframes vault { 0%, 30% { background: #e1f0f2; border-color: #2a7f8f } 36%, 100% { background: transparent; border-color: #d6d8dc } }
    .mini .pulse { animation: apulse 2s ease-in-out infinite; }
    @keyframes apulse { 50% { box-shadow: 0 0 0 5px rgba(22,23,26,.15) } }
    @media (max-width: 900px) { .why-grid { grid-template-columns: 1fr 1fr } }
    @media (max-width: 600px) { .why-grid { grid-template-columns: 1fr } }
    @media (prefers-reduced-motion: reduce) { .cyc span, .mini .bar .drain, .mini .pop, .vaults div, .mini .pulse { animation: none } }
"""


def why_grid():
    cards = "".join(
        f'<article class="wy"><div class="wy-art" style="background:{G[c]}" aria-hidden="true"><div class="mini">{art}</div></div>'
        f'<h3>{escape(label)}</h3><p class="them"><span class="sr-only">Others: </span>{escape(them)}</p><p class="us"><span class="sr-only">NeoApps: </span>{escape(us)}</p></article>'
        for label, c, art, them, us in WHY)
    return f'        <div class="why-grid">{cards}</div>\n'


STEPS = [
    ("1 · Connect", "b",
     '<div class="lr"><span>Claude</span><span class="tog"></span></div><div class="lr"><span>ChatGPT</span><span class="tog d2"></span></div><div class="lbl" style="margin-top:8px">NeoApps connector</div>',
     "Add NeoApps to your AI."),
    ("2 · Describe", "p",
     '<div class="bub me type"><span>Client portal for tax documents.</span></div><div class="bub ai pop" style="animation-delay:2.4s">Planned: 4 tables, 3 roles.</div>',
     "Say what you need."),
    ("3 · Publish", "g",
     '<div class="lr"><span>Client portal</span><span class="pill ok pop" style="animation-delay:1s">Live</span></div><div class="field pop" style="animation-delay:1.6s">taxportal.neoapps.app</div>',
     "Check it. Publish it."),
]

CSS += """
    .steps-grid { grid-template-columns: repeat(3, minmax(0,1fr)); }
    .wy .us.only { margin-top: 0; }
    .mini .tog { width: 30px; height: 18px; border-radius: 9px; background: #d6d8dc; position: relative; animation: togbg 6s infinite; }
    .mini .tog::after { content: ""; position: absolute; top: 2px; left: 2px; width: 14px; height: 14px; border-radius: 50%; background: #fff; animation: togknob 6s infinite; }
    .mini .tog.d2, .mini .tog.d2::after { animation-delay: 1s; }
    @keyframes togbg { 0%, 15% { background: #d6d8dc } 22%, 90% { background: #3b5bdb } 100% { background: #d6d8dc } }
    @keyframes togknob { 0%, 15% { transform: none } 22%, 90% { transform: translateX(12px) } 100% { transform: none } }
    .wy .mini .bub.ai { background: #eef1f6; color: #16171a; margin-left: 0; margin-top: 8px; }
    .mini .type span { display: inline-block; overflow: hidden; white-space: nowrap; vertical-align: bottom; animation: typing 6s steps(32) infinite; }
    @keyframes typing { 0% { max-width: 0 } 35%, 100% { max-width: 32ch } }
    @media (prefers-reduced-motion: reduce) { .mini .tog, .mini .tog::after, .mini .type span { animation: none } }
"""


def steps_grid():
    cards = "".join(
        f'<article class="wy"><div class="wy-art" style="background:{G[c]}" aria-hidden="true"><div class="mini">{art}</div></div>'
        f'<h3>{escape(label)}</h3><p class="us only">{escape(line)}</p></article>'
        for label, c, art, line in STEPS)
    return f'        <div class="why-grid steps-grid">{cards}</div>\n'
