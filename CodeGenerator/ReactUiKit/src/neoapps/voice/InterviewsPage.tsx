import React, { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { Alert, Box, Button, Card, CardActions, CardContent, Chip, LinearProgress, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, Typography } from "@mui/material";
import { t } from "../i18n";
import { useApp } from "../AppContext";
import { listQuestionnaires, listSessions, startSession, STATUS_COLOR, STATUS_LABEL, type Questionnaire, type Session } from "./voiceApi";

/** Interviews you can take (talk with the AI interviewer, tap or type), and the ones you've started or sent. */
export const InterviewsPage: React.FC = () => {
  const { me } = useApp();
  const navigate = useNavigate();
  const [items, setItems] = useState<Questionnaire[]>();
  const [mine, setMine] = useState<Session[]>([]);
  const [error, setError] = useState<string>();
  useEffect(() => {
    listQuestionnaires().then((l) => setItems(l.filter((q) => q.published))).catch((e) => setError(e.message));
    listSessions().then((s) => setMine(me?.is_admin ? s.filter((x) => x.userName === me.username) : s)).catch(() => undefined);
  }, [me]);
  const start = async (q: Questionnaire) => {
    try { const s = await startSession(q.id); navigate(`/interviews/${s.id}`); } catch (e: any) { setError(e.message); }
  };
  return (
    <Box sx={{ maxWidth: 1000, mx: "auto" }}>
      <Stack direction="row" sx={{ alignItems: "center", mb: 2 }}>
        <Typography variant="h5" sx={{ flex: 1 }}>{t("Interviews")}</Typography>
        {me?.is_admin && <Button onClick={() => navigate("/admin/interviews")}>{t("Manage questionnaires")}</Button>}
      </Stack>
      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}
      {!items && <LinearProgress />}
      {items?.length === 0 && <Alert severity="info">{me?.is_admin ? t("No published questionnaires yet. Create one in Manage questionnaires.") : t("There are no interviews for you right now.")}</Alert>}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", sm: "1fr 1fr", md: "1fr 1fr 1fr" }, gap: 2, mb: 4 }}>
        {items?.map((q) => {
          const open = mine.find((s) => s.questionnaireId === q.id && s.status === "in_progress");
          return (
            <Card key={q.id} variant="outlined">
              <CardContent>
                <Typography variant="h6">{q.name}</Typography>
                {q.purpose && <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>{q.purpose}</Typography>}
                <Typography variant="caption" color="text.secondary">{t("{n} questions", { n: q.questionCount ?? 0 })}</Typography>
              </CardContent>
              <CardActions>
                <Button variant="contained" onClick={() => start(q)}>{open ? t("Continue") : t("Start")}</Button>
                {open && <Typography variant="caption" color="text.secondary">{t("{a} of about {b} answered", { a: open.answered, b: open.total })}</Typography>}
              </CardActions>
            </Card>
          );
        })}
      </Box>
      {mine.length > 0 && (
        <Paper variant="outlined">
          <Typography variant="subtitle1" sx={{ p: 2, pb: 0 }}>{t("Your interviews")}</Typography>
          <Table size="small">
            <TableHead><TableRow><TableCell>{t("Questionnaire")}</TableCell><TableCell>{t("Started")}</TableCell><TableCell>{t("Progress")}</TableCell><TableCell>{t("Status")}</TableCell><TableCell /></TableRow></TableHead>
            <TableBody>
              {mine.map((s) => (
                <TableRow key={s.id}>
                  <TableCell>{(s as any).questionnaire}</TableCell>
                  <TableCell>{new Date(s.startedAt).toLocaleString()}</TableCell>
                  <TableCell>{s.answered} / {s.total}</TableCell>
                  <TableCell><Chip size="small" color={STATUS_COLOR[s.status]} label={t(STATUS_LABEL[s.status] || s.status)} /></TableCell>
                  <TableCell align="right"><Button size="small" onClick={() => navigate(`/interviews/${s.id}`)}>{s.status === "in_progress" ? t("Continue") : t("View")}</Button></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Paper>
      )}
    </Box>
  );
};
