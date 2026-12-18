import { useColorScheme } from "react-native";
import uiJson from "../app/ui.config.json";

const primary = (uiJson as any)?.theme?.primary || "#1f6feb";

export function useTheme() {
  const dark = useColorScheme() === "dark";
  return {
    dark,
    primary,
    bg: dark ? "#0f1217" : "#f6f7f9",
    card: dark ? "#171b22" : "#ffffff",
    text: dark ? "#e6e8eb" : "#1d2330",
    muted: dark ? "#98a2b3" : "#667085",
    line: dark ? "#2b313b" : "#e4e7ec",
    danger: "#d92d20",
    success: "#079455",
  };
}
export type Theme = ReturnType<typeof useTheme>;
