import axios from "axios";
import Constants from "expo-constants";
import { Platform } from "react-native";

import { readValidToken } from "@/auth/auth-storage";

// Kommt aus LAN_IP in der .env im Projekt-Root (eingelesen in app.config.js). Leer = Emulator/localhost.
const LAN_IP = (Constants.expoConfig?.extra?.lanIp as string | undefined) ?? "";

const getBaseURL = () => {
  // Entwicklung am echten Handy: IP des PCs aus LAN_IP
  if (
    __DEV__ &&
    LAN_IP &&
    (Platform.OS === "android" || Platform.OS === "ios")
  ) {
    return `http://${LAN_IP}:5238/api`;
  }

  // Kommt je nach Umgebung aus config/<env>.env bzw. config/<env>.local.env.
  // Expo baut den Wert beim Bundeln fest ein.
  const configured = process.env.EXPO_PUBLIC_API_URL;
  if (configured) {
    return configured;
  }

  return Platform.OS === "android"
    ? "http://10.0.2.2:5238/api" // android emulator
    : "http://127.0.0.1:5238/api";
};

const api = axios.create({
  baseURL: getBaseURL(),
  headers: {
    "Content-Type": "application/json",
  },
});

type UnauthorizedHandler = () => void | Promise<void>;
let onUnauthorized: UnauthorizedHandler | null = null;

// Der AuthProvider meldet sich hier an, damit eine 401-Antwort die Sitzung beendet
export const setUnauthorizedHandler = (handler: UnauthorizedHandler | null) => {
  onUnauthorized = handler;
};

//REQUEST INTERCEPTOR: Wird vor JEDEM API-Aufruf ausgeführt
api.interceptors.request.use(
  async (config) => {
    try {
      // Abgelaufene Tokens werden nicht mehr mitgeschickt
      const token = await readValidToken();

      if (token) {
        // Token in den Authorization Header einfügen
        config.headers.Authorization = `Bearer ${token}`;
      }
    } catch (error) {
      console.error("Fehler beim Abrufen des Tokens für den Header:", error);
    }

    return config;
  },
  (error) => {
    return Promise.reject(error);
  },
);

//Login-Endpunkt: wird auch von userService verwendet
export const LOGIN_PATH = "/authenticate/login";

//RESPONSE INTERCEPTOR: Bei 401 wird zentral abgemeldet.
//Der AuthProvider löscht dann die Sitzung, das AuthGate in _layout.tsx leitet zum Login.
//Ausnahme ist der Login-Aufruf selbst: Ein 401 dort heißt nur "falsche Zugangsdaten"
//und wird vom Login-Screen angezeigt.
api.interceptors.response.use(
  (response) => response,
  async (error) => {
    const isLoginRequest = error.config?.url === LOGIN_PATH;
    if (error.response?.status === 401 && !isLoginRequest && onUnauthorized) {
      await onUnauthorized();
    }
    return Promise.reject(error);
  },
);

export default api;
