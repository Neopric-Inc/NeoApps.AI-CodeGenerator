# VolunteerHours (Nonprofit operations)

Volunteers log their hours; coordinators approve them.

- **Roles:** Volunteer (sees and logs only their own hours), Coordinator (approves or returns entries, manages programs
  and volunteers).
- **Rules** (`ui.config.json`): `rowScopes` (volunteers reach only their own rows), `hiddenFields` (volunteers never receive
  phone numbers), a weekly hours limit per volunteer (`budgets`, checked under a row lock so two entries can't both slip
  under it), 0.5-12 hours per entry, an approval `lifecycle` (approved hours are frozen), a note required when an entry is
  returned, audit log.

```bash
./neoapps new VolunteerHours --schema samples/volunteer-hours/volunteer-hours.sql --ui samples/volunteer-hours/ui.config.json
```

Add members `jordan.vol` (Volunteer, 12-hour weekly limit in the sample data) and `carla.coord` (Coordinator).
