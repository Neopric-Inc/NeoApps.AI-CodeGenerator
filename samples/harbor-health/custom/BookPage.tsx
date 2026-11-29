import React from "react";
import { Box, Button, MenuItem, Paper, TextField, Typography } from "@mui/material";
import { PublicLayout } from "../neoapps/layout";

/** Visitor page in the website-style frame (layout.public). */
export const BookPage: React.FC = () => (
  <PublicLayout>
    <Box sx={{ background: "linear-gradient(135deg, #0e7490 0%, #155e75 60%, #f59e0b 140%)", color: "#fff", px: { xs: 2, md: 6 }, py: { xs: 6, md: 10 } }}>
      <Typography variant="h3" sx={{ fontWeight: 800, maxWidth: 720 }}>Care that fits your day</Typography>
      <Typography sx={{ mt: 2, maxWidth: 560, opacity: 0.9, fontSize: 18 }}>Book a same-week visit at any of our three clinics. No account needed.</Typography>
    </Box>
    <Box sx={{ px: { xs: 2, md: 6 }, py: 5, display: "grid", gridTemplateColumns: { xs: "1fr", md: "1.2fr 1fr" }, gap: 4 }}>
      <Paper variant="outlined" sx={{ p: 3, borderRadius: 3 }}>
        <Typography variant="h6" sx={{ fontWeight: 700, mb: 2 }}>Request an appointment</Typography>
        <Box sx={{ display: "grid", gap: 2 }}>
          <TextField label="Full name" />
          <TextField label="Phone or email" />
          <TextField select label="Clinic" defaultValue="Downtown">{["Downtown", "Riverview", "Dieppe"].map((c) => <MenuItem key={c} value={c}>{c}</MenuItem>)}</TextField>
          <TextField label="Reason for visit" multiline minRows={3} />
          <Button variant="contained" size="large">Send request</Button>
        </Box>
      </Paper>
      <Box>
        {[["Same-week visits", "Most requests are booked within 3 days."], ["Three locations", "Downtown, Riverview and Dieppe."], ["Bilingual care", "Service in English and French."]].map(([h, d]) => (
          <Box key={h} sx={{ mb: 3 }}><Typography sx={{ fontWeight: 700 }}>{h}</Typography><Typography color="text.secondary">{d}</Typography></Box>
        ))}
      </Box>
    </Box>
  </PublicLayout>
);
