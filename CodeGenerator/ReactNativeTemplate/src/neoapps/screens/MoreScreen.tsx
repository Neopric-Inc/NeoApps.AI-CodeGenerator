import React from "react";
import { Pressable, ScrollView, Text, View } from "react-native";
import { extensions } from "../../custom";
import { useApp } from "../AppContext";
import { useTheme } from "../theme";
import { Button, Card, Screen } from "../ui";

/** Tables that don't fit in the tab bar, plus the account. */
export function MoreScreen({ navigation, route }: any) {
  const th = useTheme();
  const { tables, me, signOut } = useApp();
  const rest: string[] = route.params?.tables || [];
  return (
    <Screen>
      <ScrollView contentContainerStyle={{ padding: 16, gap: 16 }}>
        {rest.length > 0 && (
          <Card>
            {rest.map((name, i) => (
              <Pressable key={name} testID={`more-${name}`} accessibilityRole="button" onPress={() => navigation.navigate("List", { table: name })}
                style={{ paddingVertical: 12, borderTopWidth: i ? 0.5 : 0, borderColor: th.line, flexDirection: "row", justifyContent: "space-between" }}>
                <Text style={{ color: th.text, fontSize: 16 }}>{tables[name].label}</Text>
                <Text style={{ color: th.muted, fontSize: 16 }}>›</Text>
              </Pressable>
            ))}
          </Card>
        )}
        {(extensions.screens || []).filter((x) => x.title).length > 0 && (
          <Card>
            {(extensions.screens || []).filter((x) => x.title).map((x, i) => (
              <Pressable key={x.name} testID={`screen-${x.name}`} accessibilityRole="button" onPress={() => navigation.navigate(x.name)}
                style={{ paddingVertical: 12, borderTopWidth: i ? 0.5 : 0, borderColor: th.line, flexDirection: "row", justifyContent: "space-between" }}>
                <Text style={{ color: th.text, fontSize: 16 }}>{x.title}</Text>
                <Text style={{ color: th.muted, fontSize: 16 }}>›</Text>
              </Pressable>
            ))}
          </Card>
        )}
        <Card>
          <Text style={{ color: th.muted, fontSize: 13 }}>Signed in as</Text>
          <Text style={{ color: th.text, fontSize: 16, marginTop: 2 }}>{me?.username}{me?.role_name ? ` · ${me.role_name}` : ""}</Text>
          <View style={{ marginTop: 8 }}><Button testID="sign-out" kind="plain" title="Sign out" onPress={signOut} /></View>
        </Card>
      </ScrollView>
    </Screen>
  );
}
