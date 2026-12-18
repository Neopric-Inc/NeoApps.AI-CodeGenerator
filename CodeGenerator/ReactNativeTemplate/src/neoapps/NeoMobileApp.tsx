import { createBottomTabNavigator } from "@react-navigation/bottom-tabs";
import { DarkTheme, DefaultTheme, NavigationContainer } from "@react-navigation/native";
import { createNativeStackNavigator } from "@react-navigation/native-stack";
import { StatusBar } from "expo-status-bar";
import React from "react";
import { Text } from "react-native";
import { SafeAreaProvider } from "react-native-safe-area-context";
import { extensions } from "../custom";
import { AppProvider, useApp } from "./AppContext";
import { FormScreen } from "./screens/FormScreen";
import { ListScreen } from "./screens/ListScreen";
import { MoreScreen } from "./screens/MoreScreen";
import { RecordScreen } from "./screens/RecordScreen";
import { SignInScreen } from "./screens/SignInScreen";
import { useTheme } from "./theme";
import { Loading } from "./ui";

const Tabs = createBottomTabNavigator();
const Stack = createNativeStackNavigator();
const TAB_TABLES = 4; // the rest go under More

/** One tab: a stack that starts at a table's list (or More) and opens records and forms on top. */
function TabStack({ route }: any) {
  const th = useTheme();
  const { start, params } = route.params;
  return (
    <Stack.Navigator screenOptions={{ headerTintColor: th.primary, headerTitleStyle: { color: th.text }, headerStyle: { backgroundColor: th.card }, contentStyle: { backgroundColor: th.bg } }}>
      {start === "More"
        ? <Stack.Screen name="More" component={MoreScreen} initialParams={params} options={{ title: "More" }} />
        : <Stack.Screen name="List" component={ListScreen} initialParams={params} />}
      {start === "More" && <Stack.Screen name="List" component={ListScreen} />}
      <Stack.Screen name="Record" component={RecordScreen} />
      <Stack.Screen name="Form" component={FormScreen} options={{ presentation: "modal" }} />
      {(extensions.screens || []).map((s) => <Stack.Screen key={s.name} name={s.name} component={s.component} options={{ title: s.title }} />)}
    </Stack.Navigator>
  );
}

const initial = (label: string) => (label.trim()[0] || "•").toUpperCase();

function Root() {
  const th = useTheme();
  const { ready, me, menu, tables } = useApp();
  if (!ready) return <Loading />;
  if (!me) return <SignInScreen />;
  const tabTables = menu.slice(0, TAB_TABLES); // 4 tables + More: the most a phone tab bar shows comfortably
  const rest = menu.filter((t) => !tabTables.includes(t));
  return (
    <Tabs.Navigator screenOptions={{ headerShown: false, tabBarActiveTintColor: th.primary, tabBarStyle: { backgroundColor: th.card, borderTopColor: th.line } }}>
      {tabTables.map((t) => (
        <Tabs.Screen key={t} name={`tab-${t}`} component={TabStack} initialParams={{ start: "List", params: { table: t } }}
          options={{ title: tables[t].label, tabBarButtonTestID: `tab-${t}`,
            tabBarIcon: ({ color }) => <Text style={{ color, fontWeight: "700", fontSize: 16 }}>{initial(tables[t].label)}</Text> }} />
      ))}
      <Tabs.Screen name="tab-more" component={TabStack} initialParams={{ start: "More", params: { tables: rest } }}
        options={{ title: "More", tabBarButtonTestID: "tab-more", tabBarIcon: ({ color }) => <Text style={{ color, fontSize: 18 }}>⋯</Text> }} />
    </Tabs.Navigator>
  );
}

export function NeoMobileApp() {
  const th = useTheme();
  const base = th.dark ? DarkTheme : DefaultTheme;
  return (
    <SafeAreaProvider>
      <AppProvider>
        <NavigationContainer theme={{ ...base, colors: { ...base.colors, primary: th.primary, background: th.bg, card: th.card, text: th.text, border: th.line } }}>
          <StatusBar style={th.dark ? "light" : "dark"} />
          <Root />
        </NavigationContainer>
      </AppProvider>
    </SafeAreaProvider>
  );
}
