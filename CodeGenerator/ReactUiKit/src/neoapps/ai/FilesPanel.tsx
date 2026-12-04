import React, { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Box, Button, Chip, CircularProgress, IconButton, List, ListItem, ListItemIcon, ListItemText, Paper, Tooltip, Typography } from "@mui/material";
import UploadFile from "@mui/icons-material/UploadFile";
import DescriptionOutlined from "@mui/icons-material/DescriptionOutlined";
import DeleteOutline from "@mui/icons-material/DeleteOutlineOutlined";
import FileDownloadOutlined from "@mui/icons-material/FileDownloadOutlined";
import { useApp } from "../AppContext";
import { AiFile, aiNotice, deleteFile, downloadFile, listFiles, openFile, uploadFile } from "./aiApi";

import { t, language, tx } from "../i18n";
import { parseApiDate } from "../format";
const size = (n: number) => (n > 1_000_000 ? `${(n / 1_000_000).toFixed(1)} MB` : `${Math.max(1, Math.round(n / 1000))} KB`);
const STATUS: Record<string, { label: string; color: "success" | "warning" | "error" | "default" }> = {
  indexed: { label: t("Searchable"), color: "success" },
  indexing: { label: t("Indexing"), color: "default" },
  needs_ocr: { label: t("Reading scan…"), color: "default" },
  reading: { label: t("Reading scan…"), color: "default" },
  stored: { label: t("Stored"), color: "default" },
  no_text: { label: t("No text"), color: "warning" },
  failed: { label: t("Couldn't read"), color: "error" },
};

/** Files attached to a record. Uploaded text is indexed so the assistant can search and cite it. */
export const FilesPanel: React.FC<{ table: string; recordId: string; onChange?: () => void }> = ({ table, recordId, onChange }) => {
  const [notice, setNotice] = useState<string | null>(null);
  useEffect(() => { aiNotice().then(setNotice); }, []);
  const { can } = useApp();
  const [files, setFiles] = useState<AiFile[]>([]);
  const [loading, setLoading] = useState(true);
  const [uploading, setUploading] = useState(false);
  const [error, setError] = useState<string>();
  const input = useRef<HTMLInputElement>(null);
  const canEdit = can(table, "update") || can(table, "create");

  const load = useCallback(() => {
    setLoading(true);
    listFiles(table, recordId).then(setFiles).catch((e) => setError(e.message)).finally(() => setLoading(false));
  }, [table, recordId]);
  useEffect(() => { load(); }, [load]);
  // scans and photos are read in the background: refresh until they're done
  const waiting = files.some((f) => f.status === "needs_ocr" || f.status === "reading");
  useEffect(() => {
    if (!waiting) return;
    const t = setInterval(() => listFiles(table, recordId).then(setFiles).catch(() => undefined), 8000);
    return () => clearInterval(t);
  }, [waiting, table, recordId]);

  const upload = async (list: FileList | null) => {
    if (!list?.length) return;
    setUploading(true);
    setError(undefined);
    try {
      for (const f of Array.from(list)) {
        const res = await uploadFile(table, recordId, f);
        if (res.status === "failed") setError(`${res.file_name}: ${tx(res.error) || t("couldn't read this file")}`);
      }
      load();
      onChange?.();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setUploading(false);
      if (input.current) input.current.value = "";
    }
  };

  return (
    <Paper variant="outlined" sx={{ borderRadius: 2, p: 2, mb: 3 }}
      onDragOver={(e) => canEdit && e.preventDefault()} onDrop={(e) => { if (!canEdit) return; e.preventDefault(); upload(e.dataTransfer.files); }}>
      <Box sx={{ display: "flex", alignItems: "center", gap: 1, mb: 1 }}>
        <Typography
          variant="subtitle1"
          sx={{
            fontWeight: 600,
            flex: 1
          }}>{t("Files")}</Typography>
        {canEdit && (
          <>
            <input ref={input} type="file" hidden multiple onChange={(e) => upload(e.target.files)} />
            <Button size="small" variant="outlined" startIcon={uploading ? <CircularProgress size={14} /> : <UploadFile />} disabled={uploading} onClick={() => input.current?.click()}>
              {uploading ? t("Uploading…") : t("Upload")}
            </Button>
          </>
        )}
      </Box>
      {notice && canEdit && <Alert severity="warning" sx={{ mb: 1 }}>{notice}</Alert>}
      {error && <Alert severity="warning" sx={{ mb: 1 }} onClose={() => setError(undefined)}>{error}</Alert>}
      {loading ? <CircularProgress size={20} /> : files.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {canEdit ? t("Drop any files here: PDFs, scans, photos, Word, Excel, PowerPoint, e-mails or ZIPs. Their text is read so the assistant can search and cite them.") : t("No files attached.")}
        </Typography>
      ) : (
        <List dense disablePadding>
          {files.map((f) => (
            <ListItem key={f.file_id} disableGutters
              secondaryAction={<>
                <Tooltip title={t("Download")}><IconButton size="small" aria-label={`Download ${f.file_name}`} onClick={() => downloadFile(f.file_id, f.file_name).catch((e) => setError(e.message))}>
                  <FileDownloadOutlined fontSize="small" /></IconButton></Tooltip>
                {(can(table, "update") || can(table, "delete")) && (
                <Tooltip title={t("Remove file")}><IconButton edge="end" size="small" aria-label={`Remove ${f.file_name}`} onClick={async () => { await deleteFile(f.file_id).catch((e) => setError(e.message)); load(); onChange?.(); }}>
                  <DeleteOutline fontSize="small" /></IconButton></Tooltip>)}
              </>}>
              <ListItemIcon sx={{ minWidth: 34 }}><DescriptionOutlined fontSize="small" /></ListItemIcon>
              <ListItemText
                primary={<Box component="span" sx={{ cursor: "pointer", color: "primary.main", "&:hover": { textDecoration: "underline" } }} title={t("Open")} onClick={() => openFile(f.file_id, f.file_name).catch((e) => setError(e.message))}>{f.file_name}</Box>}
                secondary={`${size(f.size_bytes)}${f.pages ? " · " + t("{count} pages", { count: f.pages }) : ""} · ${f.createdBy} · ${(parseApiDate(f.createdAt, true) || new Date()).toLocaleDateString(language())}`} />
              <Tooltip title={f.error || ""}><Chip size="small" label={STATUS[f.status]?.label || f.status} color={STATUS[f.status]?.color || "default"} variant="outlined" sx={{ mr: 9 }} /></Tooltip>
            </ListItem>
          ))}
        </List>
      )}
    </Paper>
  );
};
