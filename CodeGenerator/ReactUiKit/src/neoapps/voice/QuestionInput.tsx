import React, { useEffect, useState } from "react";
import { Box, Button, InputAdornment, Slider, Stack, TextField, ToggleButton } from "@mui/material";
import { t } from "../i18n";
import type { Question } from "./voiceApi";

/** The right input for a question: option buttons, yes/no, a scale, a number, a date or text. Calls onAnswer with the value. */
export const QuestionInput: React.FC<{ question: Question; value?: any; onAnswer: (v: any) => void; disabled?: boolean; size?: "large" | "small" }> = ({
  question: q, value, onAnswer, disabled, size = "large",
}) => {
  const [draft, setDraft] = useState<any>(value ?? "");
  const [picked, setPicked] = useState<string[]>(Array.isArray(value) ? value : []);
  useEffect(() => { setDraft(value ?? (q.kind === "scale" ? q.min ?? 0 : "")); setPicked(Array.isArray(value) ? value : []); }, [q.id, value, q.kind, q.min]);
  const big = size === "large";
  const btn = { textTransform: "none" as const, fontSize: big ? 16 : 14, py: big ? 1.2 : 0.5, px: 2, borderRadius: 2 };

  switch (q.kind) {
    case "yesno":
      return (
        <Stack direction="row" spacing={1.5}>
          {["Yes", "No"].map((o) => (
            <Button key={o} disabled={disabled} variant={value === o ? "contained" : "outlined"} sx={{ ...btn, minWidth: 110 }} onClick={() => onAnswer(o)}>{t(o)}</Button>
          ))}
        </Stack>
      );
    case "choice":
      return (
        <Box sx={{ display: "flex", flexWrap: "wrap", gap: 1 }}>
          {q.options.map((o) => (
            <Button key={o} disabled={disabled} variant={value === o ? "contained" : "outlined"} sx={btn} onClick={() => onAnswer(o)}>{o}</Button>
          ))}
        </Box>
      );
    case "multi":
      return (
        <Box>
          <Box sx={{ display: "flex", flexWrap: "wrap", gap: 1 }}>
            {q.options.map((o) => (
              <ToggleButton key={o} value={o} disabled={disabled} selected={picked.includes(o)} sx={{ ...btn, border: 1 }}
                onChange={() => setPicked((p) => (p.includes(o) ? p.filter((x) => x !== o) : [...p, o]))}>{o}</ToggleButton>
            ))}
          </Box>
          <Button sx={{ mt: 1.5 }} variant="contained" disabled={disabled || !picked.length} onClick={() => onAnswer(picked)}>{t("Done")}</Button>
        </Box>
      );
    case "scale": {
      const min = q.min ?? 0, max = q.max ?? 10;
      if (max - min <= 10 && Number.isInteger(min) && Number.isInteger(max))
        return (
          <Box sx={{ display: "flex", flexWrap: "wrap", gap: 0.75 }}>
            {Array.from({ length: max - min + 1 }, (_, i) => min + i).map((n) => (
              <Button key={n} disabled={disabled} variant={Number(value) === n ? "contained" : "outlined"} sx={{ ...btn, minWidth: big ? 48 : 36, px: 1 }} onClick={() => onAnswer(n)}>{n}</Button>
            ))}
          </Box>
        );
      return (
        <Stack sx={{ alignItems: "center" }} direction="row" spacing={2}>
          <Slider sx={{ maxWidth: 360 }} min={min} max={max} value={Number(draft) || min} valueLabelDisplay="on" onChange={(_, v) => setDraft(v)} disabled={disabled} />
          <Button variant="contained" disabled={disabled} onClick={() => onAnswer(Number(draft))}>{t("Save")}</Button>
        </Stack>
      );
    }
    case "number":
    case "date":
    case "text":
    default:
      return (
        <Stack sx={{ alignItems: { sm: "flex-start" } }} direction={{ xs: "column", sm: "row" }} spacing={1.5}>
          <TextField
            fullWidth size={big ? "medium" : "small"} disabled={disabled} value={draft} onChange={(e) => setDraft(e.target.value)}
            type={q.kind === "number" ? "number" : q.kind === "date" ? "date" : "text"} multiline={q.kind === "text"} maxRows={4}
            placeholder={q.kind === "text" ? t("Type your answer") : undefined}
            slotProps={{ inputLabel: { shrink: true }, input: q.unit ? { endAdornment: <InputAdornment position="end">{q.unit}</InputAdornment> } : undefined }}
            onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey && String(draft).trim()) { e.preventDefault(); onAnswer(q.kind === "number" ? Number(draft) : draft); } }}
          />
          <Button variant="contained" disabled={disabled || !String(draft).trim()} onClick={() => onAnswer(q.kind === "number" ? Number(draft) : draft)} sx={{ minWidth: 90 }}>{t("Save")}</Button>
        </Stack>
      );
  }
};
