import React, { useCallback, useEffect, useLayoutEffect, useState } from "react";
import { FlatList, Pressable, RefreshControl, Text, View } from "react-native";
import { listRecords } from "../api";
import { useApp } from "../AppContext";
import { show } from "../format";
import { useRefs } from "../refs";
import { useTheme } from "../theme";
import { Button, Input, Loading, Message, Screen } from "../ui";

const PAGE = 30;

export function ListScreen({ route, navigation }: any) {
  const th = useTheme();
  const { tables, can } = useApp();
  const table = tables[route.params.table];
  const where = route.params.where as { column: string; value: any; label?: string } | undefined;
  const refs = useRefs(table, tables);
  const [rows, setRows] = useState<Record<string, any>[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useLayoutEffect(() => {
    navigation.setOptions({
      title: where?.label ? `${table.label} · ${where.label}` : table.label,
      headerRight: can(table.name, "create")
        ? () => <Pressable accessibilityRole="button" accessibilityLabel={`New ${table.singular}`} testID="new" onPress={() => navigation.navigate("Form", { table: table.name, preset: where ? { [where.column]: where.value } : undefined })} hitSlop={12} style={{ paddingHorizontal: 8 }}>
            <Text style={{ color: th.primary, fontSize: 28, lineHeight: 30 }}>+</Text></Pressable>
        : undefined,
    });
  }, [navigation, table, can, th]);

  const load = useCallback(async (p: number, q: string, append: boolean) => {
    setError(null);
    try {
      const res = await listRecords(table.name, p, PAGE, q, undefined, where);
      setTotal(res.total);
      setRows((old) => (append ? [...old, ...res.records] : res.records));
      setPage(p);
    } catch (e: any) { setError(e?.message || "Couldn't load."); }
    finally { setLoading(false); setRefreshing(false); }
  }, [table, where]);

  useEffect(() => { const h = setTimeout(() => load(1, search, false), search ? 350 : 0); return () => clearTimeout(h); }, [search, load]);
  useEffect(() => navigation.addListener("focus", () => load(1, search, false)), [navigation, load, search]);

  const sub = table.listColumns.filter((c) => c !== table.displayField).slice(0, 2);
  if (loading) return <Loading />;
  return (
    <Screen>
      <View style={{ padding: 12, paddingBottom: 4 }}>
        <Input testID="search" placeholder={`Search ${table.label.toLowerCase()}`} value={search} onChangeText={setSearch} clearButtonMode="while-editing" autoCorrect={false} />
        <Message text={error} />
      </View>
      <FlatList
        data={rows}
        keyExtractor={(r) => String(r[table.primaryKey])}
        refreshControl={<RefreshControl refreshing={refreshing} onRefresh={() => { setRefreshing(true); load(1, search, false); }} />}
        onEndReached={() => rows.length < total && load(page + 1, search, true)}
        onEndReachedThreshold={0.4}
        contentContainerStyle={{ padding: 12, paddingTop: 4 }}
        ItemSeparatorComponent={() => <View style={{ height: 8 }} />}
        ListEmptyComponent={
          <View style={{ alignItems: "center", padding: 32 }}>
            <Text style={{ color: th.muted, marginBottom: 8 }}>{search ? "Nothing matches." : `No ${table.label.toLowerCase()} yet.`}</Text>
            {!search && can(table.name, "create") && <Button title={`Add ${table.singular.toLowerCase()}`} onPress={() => navigation.navigate("Form", { table: table.name, preset: where ? { [where.column]: where.value } : undefined })} />}
          </View>}
        renderItem={({ item }) => (
          <Pressable testID={`row-${item[table.primaryKey]}`} accessibilityRole="button" onPress={() => navigation.navigate("Record", { table: table.name, id: item[table.primaryKey] })}
            style={({ pressed }) => ({ backgroundColor: th.card, borderRadius: 12, padding: 14, borderWidth: 0.5, borderColor: th.line, opacity: pressed ? 0.7 : 1 })}>
            <Text style={{ color: th.text, fontSize: 16, fontWeight: "600" }} numberOfLines={1}>
              {show(table.fields[table.displayField], item[table.displayField], refs[table.displayField]?.[String(item[table.displayField])])}
            </Text>
            {sub.length > 0 && (
              <Text style={{ color: th.muted, marginTop: 4 }} numberOfLines={1}>
                {sub.map((c) => show(table.fields[c], item[c], refs[c]?.[String(item[c])])).join("  ·  ")}
              </Text>
            )}
          </Pressable>
        )}
      />
    </Screen>
  );
}
