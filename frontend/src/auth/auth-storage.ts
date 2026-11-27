import * as SecureStore from "expo-secure-store";
import { Platform } from "react-native";

// Einzige Stelle, die die Sitzungsdaten im Storage kennt.
// Web: localStorage, Mobile: SecureStore
const KEYS = {
  token: "userToken",
  expiration: "tokenExpiration",
  patientId: "patientId",
  firstName: "firstName",
} as const;

export interface AuthSession {
  token: string;
  expiration: string;
  patientId: number;
  firstName: string;
}

const getItem = async (key: string): Promise<string | null> =>
  Platform.OS === "web"
    ? localStorage.getItem(key)
    : await SecureStore.getItemAsync(key);

const setItem = async (key: string, value: string): Promise<void> => {
  if (Platform.OS === "web") {
    localStorage.setItem(key, value);
  } else {
    await SecureStore.setItemAsync(key, value);
  }
};

const removeItem = async (key: string): Promise<void> => {
  if (Platform.OS === "web") {
    localStorage.removeItem(key);
  } else {
    await SecureStore.deleteItemAsync(key);
  }
};

// Ein fehlendes oder unlesbares Ablaufdatum gilt als abgelaufen
export const getExpirationTime = (expiration: string | null | undefined): number => {
  const time = expiration ? Date.parse(expiration) : NaN;
  return Number.isNaN(time) ? 0 : time;
};

export const isSessionExpired = (session: Pick<AuthSession, "expiration">): boolean =>
  getExpirationTime(session.expiration) <= Date.now();

export const readSession = async (): Promise<AuthSession | null> => {
  const [token, expiration, patientId, firstName] = await Promise.all([
    getItem(KEYS.token),
    getItem(KEYS.expiration),
    getItem(KEYS.patientId),
    getItem(KEYS.firstName),
  ]);

  const parsedPatientId = patientId ? parseInt(patientId, 10) : NaN;
  if (!token || !expiration || Number.isNaN(parsedPatientId)) {
    return null;
  }

  return {
    token,
    expiration,
    patientId: parsedPatientId,
    firstName: firstName ?? "",
  };
};

export const writeSession = async (session: AuthSession): Promise<void> => {
  await setItem(KEYS.token, session.token);
  await setItem(KEYS.expiration, session.expiration);
  await setItem(KEYS.patientId, String(session.patientId));
  await setItem(KEYS.firstName, session.firstName);
};

// Entfernt alle Sitzungsdaten, nicht nur das Token
export const clearSession = async (): Promise<void> => {
  await Promise.all(Object.values(KEYS).map(removeItem));
};

// Token für den Authorization-Header; abgelaufene Tokens werden nicht mehr mitgeschickt
export const readValidToken = async (): Promise<string | null> => {
  const session = await readSession();
  return session && !isSessionExpired(session) ? session.token : null;
};
