import React, { useEffect, useMemo, useState } from "react";
import { copyText } from "../clipboard";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert, Box, Button, Collapse, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, IconButton, MenuItem, Paper, Stack,
  Switch, TextField, Tooltip, Typography,
} from "@mui/material";
import ArrowDownward from "@mui/icons-material/ArrowDownward";
import ArrowUpward from "@mui/icons-material/ArrowUpward";
import DeleteOutline from "@mui/icons-material/DeleteOutlined";
import ExpandMore from "@mui/icons-material/ExpandMore";
import { t } from "../i18n";
import { refreshInterviewsMenu } from "./voiceMenu";
import { getQuestionnaire, KIND_LABEL, saveQuestionnaire, voiceStatus, type Kind, type Question, type Questionnaire, type VoiceStatus } from "./voiceApi";

type Draft = Omit<Question, "id"> & { id?: number; key: string };
const OPS = [
  { op: "eq", label: "is" }, { op: "ne", label: "is not" }, { op: "in", label: "is one of" },
  { op: "gte", label: "is at least" }, { op: "lte", label: "is at most" }, { op: "answered", label: "was answered" },
];
let seq = 0;
const newKey = () => `k${++seq}`;
const blank = (): Draft => ({ key: newKey(), code: "", prompt: "", kind: "choice", options: ["", ""], required: true, help: "", unit: "", min: null, max: null, askIf: null, targetColumn: null });

/** Admin: design a questionnaire: wording, answer types, options, "only ask if", where answers go, tone and greeting. */
export const QuestionnaireEditor: React.FC = () => {
  const { id } = useParams();
  const editingId = id && id !== "new" ? Number(id) : undefined;
  const navigate = useNavigate();
  const [status, setStatus] = useState<VoiceStatus>();
  const [form, setForm] = useState<Omit<Questionnaire, "id" | "questions">>({ name: "", purpose: "", intro: "", closing: "", tone: "", voice: "", language: "", targetTable: null, who: "members", published: false });
  const [questions, setQuestions] = useState<Draft[]>([blank()]);
  const [open, setOpen] = useState<string | null>(null);
  const [error, setError] = useState<string>();
  const [problems, setProblems] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);
  const [json, setJson] = useState<string | null>(null);

  useEffect(() => { voiceStatus().then(setStatus).catch(() => undefined); }, []);
  useEffect(() => {
    if (!editingId) return;
    getQuestionnaire(editingId).then((q) => {
      const { questions: qs, ...rest } = q;
      setForm(rest);
      setQuestions((qs || []).map((x) => ({ ...x, key: newKey() })));
    }).catch((e) => setError(e.message));
  }, [editingId]);

  const columns = useMemo(() => status?.tables.find((x) => x.name === form.targetTable)?.columns.filter((c) => !/^(createdby|modifiedby|createdat|modifiedat|isactive|created_by_user|modified_by_user)$/i.test(c)) || [], [status, form.targetTable]);
  const setQ = (key: string, patch: Partial<Draft>) => setQuestions((qs) => qs.map((q) => (q.key === key ? { ...q, ...patch } : q)));
  const move = (i: number, d: number) => setQuestions((qs) => { const a = [...qs]; const [x] = a.splice(i, 1); a.splice(i + d, 0, x); return a; });

  const payload = () => ({
    ...form,
    questions: questions.map(({ key: _k, ...q }) => ({ ...q, options: (q.options || []).map((o) => o.trim()).filter(Boolean), unit: q.unit || null, help: q.help || null })),
  });

  const save = async () => {
    setSaving(true); setError(undefined); setProblems([]);
    try {
      const saved = await saveQuestionnaire(payload() as any, editingId);
      refreshInterviewsMenu();
      if (!editingId) navigate(`/admin/interviews/q/${saved.id}`, { replace: true });
      else { const { questions: qs, ...rest } = saved; setForm(rest); setQuestions((qs || []).map((x) => ({ ...x, key: newKey() }))); }
      setError(undefined);
      setProblems([t("Saved.")]);
    } catch (e: any) { setError(e.message); } finally { setSaving(false); }
  };

  const importJson = () => {
    try {
      const o = JSON.parse(json || "{}");
      const { questions: qs, id: _id, ...rest } = o;
      setForm((f) => ({ ...f, ...rest }));
      setQuestions((qs || []).map((x: any) => ({ ...blank(), ...x, id: undefined, key: newKey(), options: x.options || [] })));
      setJson(null);
    } catch (e: any) { setError(t("That isn't valid JSON: {m}", { m: e.message })); }
  };

  const codes = questions.map((q, i) => ({ code: q.code || `q${i + 1}`, label: `${i + 1}. ${q.prompt || t("(no wording)")}`, q }));

  return (
    <Box sx={{ maxWidth: 1000, mx: "auto" }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 2 }}>
        <Typography variant="h5" sx={{ flex: 1 }}>{editingId ? t("Edit questionnaire") : t("New questionnaire")}</Typography>
        <Button onClick={() => setJson(JSON.stringify(payload(), null, 2))}>{t("Import / export JSON")}</Button>
        <Button onClick={() => navigate("/admin/interviews")}>{t("Back")}</Button>
        <Button variant="contained" onClick={save} disabled={saving}>{saving ? t("Saving…") : t("Save")}</Button>
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(undefined)}>{error}</Alert>}
      {problems.length > 0 && !error && <Alert severity="success" sx={{ mb: 2 }} onClose={() => setProblems([])}>{problems[0]}</Alert>}

      <Paper sx={{ p: 2.5, mb: 2 }} variant="outlined">
        <Stack spacing={2}>
          <TextField label={t("Name")} required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <TextField label={t("Purpose")} helperText={t("Shown before starting, and tells the interviewer what this is for.")} multiline value={form.purpose || ""} onChange={(e) => setForm({ ...form, purpose: e.target.value })} />
          <TextField label={t("Greeting")} helperText={t("Said first. Say that it's an AI and what's saved. Leave empty for a standard greeting.")} multiline value={form.intro || ""} onChange={(e) => setForm({ ...form, intro: e.target.value })} />
          <TextField label={t("How the interviewer should speak")} placeholder={t("e.g. Warm and calm. Acknowledge difficult answers kindly. Keep it short.")} multiline value={form.tone || ""} onChange={(e) => setForm({ ...form, tone: e.target.value })} />
          <TextField label={t("Closing words")} multiline value={form.closing || ""} onChange={(e) => setForm({ ...form, closing: e.target.value })} />
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField select fullWidth label={t("Save answers as a record in")} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }} value={form.targetTable || ""} onChange={(e) => setForm({ ...form, targetTable: e.target.value || null })}
              helperText={t("Optional. When submitted, a new record is created with the answers you map below.")}>
              <MenuItem value="">{t("Nowhere (keep the interview only)")}</MenuItem>
              {status?.tables.map((x) => <MenuItem key={x.name} value={x.name}>{x.name}</MenuItem>)}
            </TextField>
            <TextField select fullWidth label={t("Who can take it")} value={form.who} onChange={(e) => setForm({ ...form, who: e.target.value as any })}>
              <MenuItem value="members">{t("Any member")}</MenuItem>
              <MenuItem value="admins">{t("Admins only (testing)")}</MenuItem>
            </TextField>
            <TextField fullWidth label={t("Language")} placeholder="en-US" value={form.language || ""} onChange={(e) => setForm({ ...form, language: e.target.value })}
              helperText={t("e.g. en-US, es-ES, fr-CA, ar-SA. The interviewer speaks and listens in it.")} />
            <TextField fullWidth label={t("Voice")} placeholder={status?.voice} value={form.voice || ""} onChange={(e) => setForm({ ...form, voice: e.target.value })}
              helperText={status?.speech === "server" ? t("e.g. Magpie-Multilingual.EN-US.Aria.Calm") : t("Uses the browser's voice")} />
          </Stack>
          <FormControlLabel control={<Switch checked={form.published} onChange={(e) => setForm({ ...form, published: e.target.checked })} />} label={t("Published (people can take it)")} />
        </Stack>
      </Paper>

      <Typography variant="h6" sx={{ mb: 1 }}>{t("Questions")} ({questions.length})</Typography>
      <Stack spacing={1}>
        {questions.map((q, i) => {
          const isOpen = open === q.key;
          const cond = q.askIf && typeof q.askIf === "object" ? q.askIf : null;
          const condOp = cond ? (OPS.find((o) => o.op in cond)?.op || "eq") : "eq";
          const condVal = cond ? cond[condOp] : "";
          return (
            <Paper key={q.key} variant="outlined" sx={{ p: 1.5 }}>
              <Stack sx={{ alignItems: "center" }} direction="row" spacing={1}>
                <Typography sx={{ width: 28, color: "text.secondary" }}>{i + 1}.</Typography>
                <Box sx={{ flex: 1, minWidth: 0, cursor: "pointer" }} onClick={() => setOpen(isOpen ? null : q.key)}>
                  <Typography noWrap>{q.prompt || <i>{t("New question")}</i>}</Typography>
                  <Typography variant="caption" color="text.secondary">{t(KIND_LABEL[q.kind])}{q.required ? "" : ` · ${t("optional")}`}{cond ? ` · ${t("conditional")}` : ""}{q.targetColumn ? ` → ${q.targetColumn}` : ""}</Typography>
                </Box>
                <IconButton size="small" disabled={i === 0} onClick={() => move(i, -1)}><ArrowUpward fontSize="small" /></IconButton>
                <IconButton size="small" disabled={i === questions.length - 1} onClick={() => move(i, 1)}><ArrowDownward fontSize="small" /></IconButton>
                <Tooltip title={t("Delete")}><IconButton size="small" onClick={() => setQuestions((qs) => qs.filter((x) => x.key !== q.key))}><DeleteOutline fontSize="small" /></IconButton></Tooltip>
                <IconButton size="small" onClick={() => setOpen(isOpen ? null : q.key)}><ExpandMore sx={{ transform: isOpen ? "rotate(180deg)" : "none" }} /></IconButton>
              </Stack>
              <Collapse in={isOpen} unmountOnExit>
                <Stack spacing={2} sx={{ mt: 2 }}>
                  <TextField label={t("Question")} required multiline value={q.prompt} onChange={(e) => setQ(q.key, { prompt: e.target.value })} />
                  <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
                    <TextField select label={t("Answer type")} sx={{ minWidth: 200 }} value={q.kind} onChange={(e) => setQ(q.key, { kind: e.target.value as Kind })}>
                      {(Object.keys(KIND_LABEL) as Kind[]).map((k) => <MenuItem key={k} value={k}>{t(KIND_LABEL[k])}</MenuItem>)}
                    </TextField>
                    <TextField label={t("Code")} helperText={t("Short name used in conditions")} value={q.code} onChange={(e) => setQ(q.key, { code: e.target.value })} />
                    <FormControlLabel control={<Switch checked={q.required} onChange={(e) => setQ(q.key, { required: e.target.checked })} />} label={t("Required")} />
                  </Stack>
                  {(q.kind === "choice" || q.kind === "multi") && (
                    <TextField label={t("Options (one per line)")} multiline minRows={3} value={(q.options || []).join("\n")} onChange={(e) => setQ(q.key, { options: e.target.value.split("\n") })} />
                  )}
                  {(q.kind === "number" || q.kind === "scale") && (
                    <Stack direction="row" spacing={2}>
                      <TextField type="number" label={t("Lowest")} value={q.min ?? ""} onChange={(e) => setQ(q.key, { min: e.target.value === "" ? null : Number(e.target.value) })} />
                      <TextField type="number" label={t("Highest")} value={q.max ?? ""} onChange={(e) => setQ(q.key, { max: e.target.value === "" ? null : Number(e.target.value) })} />
                      <TextField label={t("Unit")} placeholder="kg, years, $" value={q.unit || ""} onChange={(e) => setQ(q.key, { unit: e.target.value })} />
                    </Stack>
                  )}
                  <TextField label={t("Why we ask / help")} helperText={t("Shown under the question; the interviewer uses it when asked why.")} multiline value={q.help || ""} onChange={(e) => setQ(q.key, { help: e.target.value })} />
                  <Stack sx={{ alignItems: { sm: "center" } }} direction={{ xs: "column", sm: "row" }} spacing={1}>
                    <Typography variant="body2" sx={{ minWidth: 110 }}>{t("Only ask if")}</Typography>
                    <TextField select size="small" sx={{ minWidth: 240 }} slotProps={{ select: { displayEmpty: true } }} value={cond?.q || ""} onChange={(e) => setQ(q.key, { askIf: e.target.value ? { q: e.target.value, [condOp]: condOp === "answered" ? true : condVal ?? "" } : null })}>
                      <MenuItem value="">{t("Always ask")}</MenuItem>
                      {codes.slice(0, i).map((c) => <MenuItem key={c.code} value={c.code}>{c.label}</MenuItem>)}
                    </TextField>
                    {cond && (
                      <>
                        <TextField select size="small" value={condOp} onChange={(e) => setQ(q.key, { askIf: { q: cond.q, [e.target.value]: e.target.value === "answered" ? true : e.target.value === "in" ? [] : "" } })}>
                          {OPS.map((o) => <MenuItem key={o.op} value={o.op}>{t(o.label)}</MenuItem>)}
                        </TextField>
                        {condOp !== "answered" && (
                          <TextField size="small" placeholder={condOp === "in" ? t("A, B, C") : t("value")} value={Array.isArray(condVal) ? condVal.join(", ") : condVal ?? ""}
                            onChange={(e) => {
                              const v = e.target.value;
                              const parsed = condOp === "in" ? v.split(",").map((x) => x.trim()).filter(Boolean) : (condOp === "gte" || condOp === "lte") && v !== "" && !isNaN(Number(v)) ? Number(v) : v;
                              setQ(q.key, { askIf: { q: cond.q, [condOp]: parsed } });
                            }} />
                        )}
                      </>
                    )}
                  </Stack>
                  {form.targetTable && (
                    <TextField select size="small" label={t("Save answer to field")} slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }} value={q.targetColumn || ""} onChange={(e) => setQ(q.key, { targetColumn: e.target.value || null })}>
                      <MenuItem value="">{t("Don't save to the record")}</MenuItem>
                      {columns.map((c) => <MenuItem key={c} value={c}>{c}</MenuItem>)}
                    </TextField>
                  )}
                </Stack>
              </Collapse>
            </Paper>
          );
        })}
      </Stack>
      <Button sx={{ mt: 1.5 }} onClick={() => { const b = blank(); setQuestions((qs) => [...qs, b]); setOpen(b.key); }}>{t("Add question")}</Button>

      <Dialog open={json !== null} onClose={() => setJson(null)} fullWidth maxWidth="md">
        <DialogTitle>{t("Questionnaire as JSON")}</DialogTitle>
        <DialogContent>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>{t("Copy this to reuse the questionnaire, or paste one (for example written by your AI assistant) and press Import. Import replaces the form; nothing is saved until you press Save.")}</Typography>
          <TextField fullWidth multiline minRows={14} maxRows={24} value={json || ""} onChange={(e) => setJson(e.target.value)} slotProps={{ input: { sx: { fontFamily: "monospace", fontSize: 13 } } }} />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => void copyText(json || "")}>{t("Copy")}</Button>
          <Button onClick={() => setJson(null)}>{t("Close")}</Button>
          <Button variant="contained" onClick={importJson}>{t("Import")}</Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
};
