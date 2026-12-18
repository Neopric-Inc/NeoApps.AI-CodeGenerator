import React from "react";
import { ActivityIndicator, Pressable, StyleSheet, Text, TextInput, TextInputProps, View, ViewStyle } from "react-native";
import { useTheme } from "./theme";

export function Screen({ children, style }: { children: React.ReactNode; style?: ViewStyle }) {
  const th = useTheme();
  return <View style={[{ flex: 1, backgroundColor: th.bg }, style]}>{children}</View>;
}

export function Card({ children, style }: { children: React.ReactNode; style?: ViewStyle }) {
  const th = useTheme();
  return <View style={[s.card, { backgroundColor: th.card, borderColor: th.line }, style]}>{children}</View>;
}

export function Button({ title, onPress, kind = "primary", busy, disabled, testID }:
  { title: string; onPress: () => void; kind?: "primary" | "plain" | "danger"; busy?: boolean; disabled?: boolean; testID?: string }) {
  const th = useTheme();
  const bg = kind === "primary" ? th.primary : "transparent";
  const fg = kind === "primary" ? "#fff" : kind === "danger" ? th.danger : th.primary;
  return (
    <Pressable testID={testID} accessibilityRole="button" onPress={onPress} disabled={disabled || busy}
      style={({ pressed }) => [s.btn, { backgroundColor: bg, opacity: disabled ? 0.5 : pressed ? 0.8 : 1, borderColor: kind === "primary" ? bg : th.line }]}>
      {busy ? <ActivityIndicator color={fg} /> : <Text style={[s.btnText, { color: fg }]}>{title}</Text>}
    </Pressable>
  );
}

export function Field({ label, required, help, error, children }:
  { label: string; required?: boolean; help?: string; error?: string; children: React.ReactNode }) {
  const th = useTheme();
  return (
    <View style={{ marginBottom: 14 }}>
      <Text style={[s.label, { color: th.muted }]}>{label}{required ? " *" : ""}</Text>
      {children}
      {error ? <Text style={{ color: th.danger, marginTop: 4 }}>{error}</Text> : help ? <Text style={{ color: th.muted, marginTop: 4, fontSize: 12 }}>{help}</Text> : null}
    </View>
  );
}

export function Input(props: TextInputProps) {
  const th = useTheme();
  return <TextInput placeholderTextColor={th.muted} {...props}
    style={[s.input, { color: th.text, borderColor: th.line, backgroundColor: th.card }, props.multiline && { minHeight: 96, textAlignVertical: "top" }, props.style]} />;
}

export function Message({ text, kind = "error" }: { text?: string | null; kind?: "error" | "info" }) {
  const th = useTheme();
  if (!text) return null;
  return <Text accessibilityRole="alert" style={{ color: kind === "error" ? th.danger : th.muted, marginVertical: 8 }}>{text}</Text>;
}

export function Loading() {
  const th = useTheme();
  return <View style={{ flex: 1, alignItems: "center", justifyContent: "center", backgroundColor: th.bg }}><ActivityIndicator color={th.primary} /></View>;
}

const s = StyleSheet.create({
  card: { borderWidth: StyleSheet.hairlineWidth, borderRadius: 12, padding: 14 },
  btn: { borderRadius: 10, paddingVertical: 13, paddingHorizontal: 16, alignItems: "center", borderWidth: 1, marginTop: 8 },
  btnText: { fontSize: 16, fontWeight: "600" },
  label: { fontSize: 13, marginBottom: 6 },
  input: { borderWidth: 1, borderRadius: 10, paddingHorizontal: 12, paddingVertical: 11, fontSize: 16 },
});
