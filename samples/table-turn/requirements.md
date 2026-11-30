# TableTurn
**Goal.** Guests scan a QR code on their table, see the menu (only available items), and order without an account. The
kitchen sees new orders on a live board within a second and moves them New → Cooking → Ready; servers are told when an
order is ready.
**Users & roles.** Server, Kitchen, Administrator; guests use the public page as the Public role.
**Rules.** Guests can only read the menu and create orders and their items (never read, change or price anything: totals
are computed from the menu). Orders start as New; Kitchen moves to Cooking and Ready; Server marks Served or cancels.
Quantities 1-20. Unavailable items are hidden from guests.
**Changelog.** 2026-11-29 v1.
