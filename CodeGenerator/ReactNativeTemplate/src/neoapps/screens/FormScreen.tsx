import React, { useEffect, useLayoutEffect, useMemo, useState } from "react";
import { KeyboardAvoidingView, Modal, Platform, Pressable, ScrollView, Switch, Text, View } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { createRecord, getRecord, putRecord } from "../api";
import { useApp } from "../AppContext";
import { forgetRefs, refLabels } from "../refs";
import { useTheme } from "../theme";
import type { ResolvedField } from "../types";
import { Button, Field, Input, Loading, Message, Screen } from "../ui";

const NUMERIC = ["int", "bigint", "smallint", "mediumint", "tinyint", "decimal", "float", "double", "year"];
const SYSTEM = new Set(["createdBy", "modifiedBy", "createdAt", "modifiedAt", "created_by_user", "modified_by_user"]);

function columnDefault(f: ResolvedField): any {
  const raw = f.column.defaultValue;
  if (raw === undefined || raw === null || /^(NULL|CURRENT_TIMESTAMP.*|now\(\).*)$/i.test(raw)) return undefined;
  return raw.replace(/^'(.*)'$/, "$1");
}
const pad = (n: number) => String(n).padStart(2, "0");
const dateIn = (v: any) => (v ? String(v).slice(0, 10) : "");
const dateTimeIn = (v: any) => {
  if (!v) return "";
  const d = new Date(String(v).replace(" ", "T") + (/[zZ]|[+-]\d\d:?\d\d$/.test(String(v)) ? "" : "Z"));
  return isNaN(d.getTime()) ? String(v).slice(0, 16).replace("T", " ") : `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
};
const dateOut = (v: string) => (v ? `${v.slice(0, 10)}T00:00:00` : null);
const dateTimeOut = (v: string) => {
  if (!v) return null;
  const d = new Date(v.replace(" ", "T"));
  return isNaN(d.getTime()) ? null : d.toISOString().slice(0, 19); // typed in local time, stored in UTC
};

function initial(f: ResolvedField, record: any, preset: any) {
  const v = record ? record[f.name] : preset && f.name in preset ? preset[f.name] : f.defaultValue ?? columnDefault(f);
  if (f.widget === "checkbox") return v === true || Number(v) === 1;
  if (f.widget === "date") return dateIn(v);
  if (f.widget === "datetime") return dateTimeIn(v);
  return v === null || v === undefined ? "" : String(v);
}

export function FormScreen({ route, navigation }: any) {
  const th = useTheme();
  const { tables } = useApp();
  const table = tables[route.params.table];
  const id = route.params.id;
  const preset = route.params.preset;
  const fields = useMemo(() => table.formFields.map((n) => table.fields[n]).filter((f) => !f.readOnly), [table]);
  const [record, setRecord] = useState<any>(null);
  const [values, setValues] = useState<Record<string, any>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(!!id);
  const [busy, setBusy] = useState(false);
  const [picker, setPicker] = useState<ResolvedField | null>(null);
  const [options, setOptions] = useState<Record<string, Record<string, string>>>({});

  useLayoutEffect(() => { navigation.setOptions({ title: id ? `Edit ${table.singular.toLowerCase()}` : `New ${table.singular.toLowerCase()}` }); }, [navigation, table, id]);

  useEffect(() => {
    (async () => {
      let rec = null;
      if (id) { try { rec = await getRecord(table.name, id); } catch (e: any) { setError(e?.message || "Couldn't load."); } }
      setRecord(rec);
      setValues(Object.fromEntries(fields.map((f) => [f.name, initial(f, rec, preset)])));
      setLoading(false);
    })();
    for (const f of fields) {
      const ref = f.column.references && tables[f.column.references.table];
      if (ref) refLabels(ref).then((m) => setOptions((o) => ({ ...o, [f.name]: m })));
    }
  }, [table, id]); // eslint-disable-line react-hooks/exhaustive-deps

  const set = (name: string, v: any) => { setValues((old) => ({ ...old, [name]: v })); setErrors((e) => ({ ...e, [name]: "" })); };

  const validate = () => {
    const e: Record<string, string> = {};
    for (const f of fields) {
      const v = values[f.name];
      if (f.required && f.widget !== "checkbox" && (v === "" || v === null || v === undefined)) e[f.name] = `${f.label} is required`;
      else if (["number", "currency", "percent"].includes(f.widget) && v !== "" && isNaN(Number(v))) e[f.name] = "Enter a number";
      else if (f.widget === "date" && v && !/^\d{4}-\d{2}-\d{2}$/.test(v)) e[f.name] = "Use YYYY-MM-DD";
      else if (f.widget === "datetime" && v && !/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}$/.test(v)) e[f.name] = "Use YYYY-MM-DD HH:MM";
      else if (f.widget === "email" && v && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)) e[f.name] = "Enter an email address";
    }
    setErrors(e);
    return !Object.values(e).some(Boolean);
  };

  const payload = () => {
    const out: Record<string, any> = {};
    if (record) { for (const [k, v] of Object.entries(record)) if (!SYSTEM.has(k)) out[k] = v; } // fields not on the form keep their values
    else out.isActive = 1;
    for (const f of fields) {
      const v = values[f.name];
      const numeric = NUMERIC.includes(f.column.dataType);
      if (f.widget === "date") out[f.name] = dateOut(v);
      else if (f.widget === "datetime") out[f.name] = dateTimeOut(v);
      else if (f.widget === "checkbox") out[f.name] = v ? 1 : 0;
      else if (v === "" || v === undefined) {
        const d = columnDefault(f);
        out[f.name] = d !== undefined ? (numeric ? Number(d) : d) : f.column.nullable ? null : numeric ? 0 : "";
      } else out[f.name] = numeric ? Number(v) : v;
    }
    return out;
  };

  const save = async () => {
    if (!validate()) return;
    setBusy(true); setError(null);
    try {
      const res = id ? await putRecord(table.name, id, payload()) : await createRecord(table.name, payload());
      if (res && res.code === 0) throw new Error(res.message || "Save failed");
      forgetRefs(table.name);
      navigation.goBack();
    } catch (e: any) {
      if (e?.details) setErrors(Object.fromEntries(Object.entries<any>(e.details).map(([k, m]) => [k, String(m?.[0] || "invalid")])));
      setError(/foreign key/i.test(e?.message || "") ? "One of the selected related records no longer exists." : e?.message || "Save failed");
      setBusy(false);
    }
  };

  if (loading) return <Loading />;
  return (
    <Screen>
      <KeyboardAvoidingView behavior={Platform.OS === "ios" ? "padding" : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={{ padding: 16 }} keyboardShouldPersistTaps="handled">
          {fields.map((f) => (
            <Field key={f.name} label={f.label} required={f.required} help={f.help} error={errors[f.name]}>
              <Control f={f} value={values[f.name]} onChange={(v) => set(f.name, v)} label={options[f.name]?.[String(values[f.name])]} onPick={() => setPicker(f)} />
            </Field>
          ))}
          <Message text={error} />
          <Button testID="save" title={id ? "Save" : `Add ${table.singular.toLowerCase()}`} onPress={save} busy={busy} />
        </ScrollView>
      </KeyboardAvoidingView>
      <Modal visible={!!picker} animationType="slide" presentationStyle="pageSheet" onRequestClose={() => setPicker(null)}>
        {picker && (
          <SafeAreaView style={{ flex: 1, backgroundColor: th.bg }}>
            <View style={{ flexDirection: "row", justifyContent: "space-between", alignItems: "center", padding: 16 }}>
              <Text style={{ fontSize: 18, fontWeight: "600", color: th.text }}>{picker.label}</Text>
              <Pressable onPress={() => setPicker(null)} hitSlop={12}><Text style={{ color: th.primary, fontSize: 17 }}>Done</Text></Pressable>
            </View>
            <ScrollView>
              {(picker.column.references
                ? Object.entries(options[picker.name] || {})
                : (picker.options || []).map((o) => [o, picker.optionLabel(o)] as [string, string])
              ).map(([value, text]) => (
                <Pressable key={value} testID={`option-${value}`} onPress={() => { set(picker.name, value); setPicker(null); }}
                  style={{ paddingHorizontal: 16, paddingVertical: 14, borderBottomWidth: 0.5, borderColor: th.line, flexDirection: "row", justifyContent: "space-between" }}>
                  <Text style={{ color: th.text, fontSize: 16 }}>{text}</Text>
                  {String(values[picker.name]) === String(value) && <Text style={{ color: th.primary }}>✓</Text>}
                </Pressable>
              ))}
              {!picker.required && (
                <Pressable onPress={() => { set(picker.name, ""); setPicker(null); }} style={{ padding: 16 }}>
                  <Text style={{ color: th.muted }}>Clear</Text>
                </Pressable>
              )}
            </ScrollView>
          </SafeAreaView>
        )}
      </Modal>
    </Screen>
  );
}

function Control({ f, value, onChange, label, onPick }: { f: ResolvedField; value: any; onChange: (v: any) => void; label?: string; onPick: () => void }) {
  const th = useTheme();
  switch (f.widget) {
    case "checkbox":
      return <Switch testID={`field-${f.name}`} value={!!value} onValueChange={onChange} trackColor={{ true: th.primary }} />;
    case "select":
    case "reference": {
      const shown = value === "" || value === undefined ? "" : f.widget === "select" ? f.optionLabel(value) : label ?? `#${value}`;
      return (
        <Pressable testID={`field-${f.name}`} accessibilityRole="button" onPress={onPick}
          style={{ borderWidth: 1, borderColor: th.line, borderRadius: 10, padding: 12, backgroundColor: th.card }}>
          <Text style={{ color: shown ? th.text : th.muted, fontSize: 16 }}>{shown || "Choose…"}</Text>
        </Pressable>
      );
    }
    case "textarea":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} multiline placeholder={f.placeholder} />;
    case "number": case "currency": case "percent":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} keyboardType="decimal-pad" placeholder={f.placeholder} />;
    case "date":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} placeholder="YYYY-MM-DD" keyboardType="numbers-and-punctuation" maxLength={10} />;
    case "datetime":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} placeholder="YYYY-MM-DD HH:MM" keyboardType="numbers-and-punctuation" maxLength={16} />;
    case "email":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} keyboardType="email-address" autoCapitalize="none" autoComplete="email" />;
    case "url":
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} keyboardType="url" autoCapitalize="none" />;
    default:
      return <Input testID={`field-${f.name}`} value={value} onChangeText={onChange} placeholder={f.placeholder} maxLength={f.column.maxLength || undefined} />;
  }
}
