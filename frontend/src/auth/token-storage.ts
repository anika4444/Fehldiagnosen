import * as SecureStore from "expo-secure-store";
import { Platform } from "react-native";

// Einzige Stelle mit der Plattform-Weiche für den Speicher der Sitzungsdaten.
// Web: localStorage, Mobile (iOS/Android): SecureStore
interface KeyValueStorage {
  getItem: (key: string) => Promise<string | null>;
  setItem: (key: string, value: string) => Promise<void>;
  removeItem: (key: string) => Promise<void>;
}

const webStorage: KeyValueStorage = {
  getItem: async (key) => localStorage.getItem(key),
  setItem: async (key, value) => localStorage.setItem(key, value),
  removeItem: async (key) => localStorage.removeItem(key),
};

const secureStorage: KeyValueStorage = {
  getItem: (key) => SecureStore.getItemAsync(key),
  setItem: (key, value) => SecureStore.setItemAsync(key, value),
  removeItem: (key) => SecureStore.deleteItemAsync(key),
};

export const tokenStorage: KeyValueStorage =
  Platform.OS === "web" ? webStorage : secureStorage;
