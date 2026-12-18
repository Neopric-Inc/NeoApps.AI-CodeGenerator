import React, { useState } from "react";
import { KeyboardAvoidingView, Platform, ScrollView, Text } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { Challenge, login, verifyCode } from "../api";
import { useApp } from "../AppContext";
import { useTheme } from "../theme";
import { Button, Card, Field, Input, Message } from "../ui";

export function SignInScreen() {
  const th = useTheme();
  const { appName, refresh } = useApp();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [challenge, setChallenge] = useState<Challenge>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const go = async () => {
    setBusy(true); setError(null);
    try {
      if (challenge) await verifyCode(challenge.ticket, code.trim());
      else {
        const c = await login(username.trim(), password);
        if (c) { setChallenge(c); return; }
      }
      await refresh();
    } catch (e: any) { setError(e?.message || "Sign-in failed."); }
    finally { setBusy(false); }
  };

  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: th.bg }}>
      <KeyboardAvoidingView behavior={Platform.OS === "ios" ? "padding" : undefined} style={{ flex: 1 }}>
        <ScrollView contentContainerStyle={{ flexGrow: 1, justifyContent: "center", padding: 20 }} keyboardShouldPersistTaps="handled">
          <Text style={{ fontSize: 28, fontWeight: "700", color: th.text, marginBottom: 4 }}>{appName}</Text>
          <Text style={{ color: th.muted, marginBottom: 20 }}>{challenge ? "Enter the 6-digit code from your authenticator app." : "Sign in to continue."}</Text>
          <Card>
            {challenge?.mfa === "setup" ? (
              <Message kind="info" text="Two-step sign-in isn't set up for this account yet. Set it up once in the web app, then sign in here." />
            ) : challenge ? (
              <Field label="Code"><Input testID="code" value={code} onChangeText={setCode} keyboardType="number-pad" autoComplete="one-time-code" textContentType="oneTimeCode" maxLength={10} autoFocus /></Field>
            ) : (
              <>
                <Field label="Username"><Input testID="username" value={username} onChangeText={setUsername} autoCapitalize="none" autoCorrect={false} autoComplete="username" textContentType="username" /></Field>
                <Field label="Password"><Input testID="password" value={password} onChangeText={setPassword} secureTextEntry autoComplete="current-password" textContentType="password" onSubmitEditing={go} /></Field>
              </>
            )}
            <Message text={error} />
            {challenge?.mfa !== "setup" && <Button testID="sign-in" title={challenge ? "Verify" : "Sign in"} onPress={go} busy={busy} disabled={challenge ? !code.trim() : !username || !password} />}
            {challenge && <Button kind="plain" title="Back" onPress={() => { setChallenge(undefined); setCode(""); setError(null); }} />}
          </Card>
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}
