import { useColorScheme as useRNColorScheme } from "react-native";

// Die App kennt nur hell und dunkel. React Native liefert seit 0.83 zusätzlich
// "unspecified" (und ggf. null); das wird wie "light" behandelt.
export type AppColorScheme = "light" | "dark";

export function useColorScheme(): AppColorScheme {
  return useRNColorScheme() === "dark" ? "dark" : "light";
}
