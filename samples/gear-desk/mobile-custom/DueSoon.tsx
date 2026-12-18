import React, { useEffect, useState } from "react";
import { FlatList, Text } from "react-native";
import { listRecords } from "../neoapps/api";
import { useTheme } from "../neoapps/theme";
import { Screen } from "../neoapps/ui";

export function DueSoonScreen() {
  const th = useTheme();
  const [rows, setRows] = useState<any[]>([]);
  useEffect(() => {
    listRecords("loans", 1, 200).then(({ records }) => {
      const soon = Date.now() + 7 * 864e5;
      setRows(records.filter((r) => r.loan_status === "Checked out" && new Date(r.due_back).getTime() <= soon));
    });
  }, []);
  return (
    <Screen>
      <FlatList data={rows} keyExtractor={(r) => String(r.loan_id)} contentContainerStyle={{ padding: 16 }}
        renderItem={({ item }) => <Text style={{ color: th.text, padding: 8 }}>{item.loan_number} · due {item.due_back.slice(0, 10)}</Text>} />
    </Screen>
  );
}
