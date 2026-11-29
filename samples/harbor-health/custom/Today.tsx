import React from "react";
import { Box, Paper, Typography } from "@mui/material";
import { t } from "../neoapps/i18n";

export const Today: React.FC = () => (
  <Box>
    <Typography variant="h5" sx={{ fontWeight: 700, mb: 2 }}>{t("Today")}</Typography>
    <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "repeat(3, 1fr)" }, gap: 2 }}>
      {["09:00 Maria Gonzalez · Annual physical", "10:30 Kevin Leblanc · Knee pain follow-up", "13:00 Aisha Bello · Flu symptoms"].map((x) => (
        <Paper key={x} variant="outlined" sx={{ p: 2, borderRadius: 2 }}><Typography>{x}</Typography></Paper>
      ))}
    </Box>
  </Box>
);
