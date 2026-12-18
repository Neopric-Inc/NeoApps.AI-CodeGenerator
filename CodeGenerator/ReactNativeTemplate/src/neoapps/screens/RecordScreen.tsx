import React, { useCallback, useEffect, useLayoutEffect, useState } from "react";
import { Pressable, ScrollView, Text, View } from "react-native";
import { deleteRecord, getRecord } from "../api";
import { useApp } from "../AppContext";
import { AUDIT_FIELDS } from "../config";
import { confirm } from "../confirm";
import { show } from "../format";
import { forgetRefs, useRefs } from "../refs";
import { useTheme } from "../theme";
import { Button, Card, Loading, Message, Screen } from "../ui";

export function RecordScreen({ route, navigation }: any) {
  const th = useTheme();
  const { tables, can } = useApp();
  const table = tables[route.params.table];
  const id = route.params.id;
  const refs = useRefs(table, tables);
  const [row, setRow] = useState<Record<string, any> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try { setRow(await getRecord(table.name, id)); }
    catch (e: any) { setError(e?.message || "Couldn't load."); }
    finally { setLoading(false); }
  }, [table, id]);
  useEffect(() => navigation.addListener("focus", load), [navigation, load]);

  const title = row ? show(table.fields[table.displayField], row[table.displayField], refs[table.displayField]?.[String(row[table.displayField])]) : table.singular;
  useLayoutEffect(() => {
    navigation.setOptions({
      title,
      headerRight: row && can(table.name, "update")
        ? () => <Pressable testID="edit" accessibilityRole="button" onPress={() => navigation.navigate("Form", { table: table.name, id })} hitSlop={12} style={{ paddingHorizontal: 8 }}>
            <Text style={{ color: th.primary, fontSize: 17 }}>Edit</Text></Pressable>
        : undefined,
    });
  }, [navigation, title, row, table, id, can, th]);

  const remove = async () => {
    if (!(await confirm(`Delete this ${table.singular.toLowerCase()}?`, "This can't be undone."))) return;
    setBusy(true);
    try { await deleteRecord(table.name, id); forgetRefs(table.name); navigation.goBack(); }
    catch (e: any) { setError(e?.message || "Couldn't delete."); setBusy(false); }
  };

  if (loading) return <Loading />;
  if (!row) return <Screen style={{ padding: 16 }}><Message text={error || "This record isn't available."} /></Screen>;
  const fields = Object.values(table.fields).filter((f) => !f.hidden && !f.column.isPrimaryKey && !AUDIT_FIELDS.includes(f.name));
  const children = table.children.filter((c) => tables[c] && can(c, "read"));
  return (
    <Screen>
      <ScrollView contentContainerStyle={{ padding: 16, gap: 12 }}>
        <Message text={error} />
        <Card>
          {fields.map((f, i) => (
            <View key={f.name} style={{ paddingVertical: 10, borderTopWidth: i ? 0.5 : 0, borderColor: th.line }}>
              <Text style={{ color: th.muted, fontSize: 13 }}>{f.label}</Text>
              <Text selectable style={{ color: th.text, fontSize: 16, marginTop: 2 }}>{show(f, row[f.name], refs[f.name]?.[String(row[f.name])])}</Text>
            </View>
          ))}
        </Card>
        {children.length > 0 && (
          <Card>
            {children.map((c, i) => {
              const child = tables[c];
              const fk = Object.values(child.fields).find((f) => f.column.references?.table === table.name);
              if (!fk) return null;
              return (
                <Pressable key={c} testID={`related-${c}`} accessibilityRole="button" style={{ paddingVertical: 12, borderTopWidth: i ? 0.5 : 0, borderColor: th.line, flexDirection: "row", justifyContent: "space-between" }}
                  onPress={() => navigation.push("List", { table: c, where: { column: fk.name, value: id, label: title } })}>
                  <Text style={{ color: th.text, fontSize: 16 }}>{child.label}</Text>
                  <Text style={{ color: th.muted, fontSize: 16 }}>›</Text>
                </Pressable>
              );
            })}
          </Card>
        )}
        {can(table.name, "delete") && <Button testID="delete" kind="danger" title={`Delete ${table.singular.toLowerCase()}`} onPress={remove} busy={busy} />}
      </ScrollView>
    </Screen>
  );
}
