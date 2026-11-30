import React, {
  createContext,
  ReactNode,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { AppState } from "react-native";

import { setUnauthorizedHandler } from "@/api/axiosConfig";
import { userService } from "@/api/userService";
import {
  AuthSession,
  clearSession,
  getExpirationTime,
  isSessionExpired,
  readSession,
  writeSession,
} from "@/auth/auth-storage";
import { LoginData } from "@/types/user-type";

type AuthStatus = "loading" | "signedIn" | "signedOut";

interface AuthContextValue {
  status: AuthStatus;
  session: AuthSession | null;
  signIn: (credentials: LoginData) => Promise<void>;
  signOut: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

// setTimeout verträgt höchstens ~24,8 Tage; längere Laufzeiten werden beim nächsten Prüfen erneut geplant
const MAX_TIMEOUT_MS = 2_147_483_647;

export const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [status, setStatus] = useState<AuthStatus>("loading");
  const [session, setSession] = useState<AuthSession | null>(null);
  const expiryTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const signOut = useCallback(async () => {
    if (expiryTimer.current) {
      clearTimeout(expiryTimer.current);
      expiryTimer.current = null;
    }
    try {
      await clearSession();
    } catch (error) {
      console.error("Sitzungsdaten konnten nicht gelöscht werden:", error);
    }
    setSession(null);
    setStatus("signedOut");
  }, []);

  // Meldet beim Backend an und speichert die Sitzung.
  // Wirft einen Fehler, wenn die Anmeldung scheitert; der Aufrufer zeigt ihn an.
  const signIn = useCallback(
    async (credentials: LoginData) => {
      const result = await userService.login(credentials);

      if (!result.isSuccess || !result.data?.token) {
        throw new Error(result.errorMessage ?? "Prüfen Sie Ihre Zugangsdaten.");
      }

      const { token, expiration, patientId, firstName } = result.data;
      const newSession: AuthSession = {
        token,
        expiration: String(expiration),
        patientId: parseInt(String(patientId), 10),
        firstName: firstName ?? "",
      };

      if (Number.isNaN(newSession.patientId)) {
        throw new Error("Die Anmeldung lieferte keine gültige Patient-ID.");
      }
      if (isSessionExpired(newSession)) {
        await signOut();
        throw new Error("Das erhaltene Token ist bereits abgelaufen.");
      }

      await writeSession(newSession);
      setSession(newSession);
      setStatus("signedIn");
    },
    [signOut],
  );

  // Gespeicherte Sitzung beim Start laden; abgelaufene wird verworfen
  useEffect(() => {
    const restore = async () => {
      try {
        const stored = await readSession();
        if (stored && !isSessionExpired(stored)) {
          setSession(stored);
          setStatus("signedIn");
          return;
        }
      } catch (error) {
        console.error("Sitzung konnte nicht geladen werden:", error);
      }
      await signOut();
    };

    restore();
  }, [signOut]);

  // Automatisch abmelden, sobald das Token abläuft
  useEffect(() => {
    if (!session) return;

    const scheduleExpiry = () => {
      if (expiryTimer.current) clearTimeout(expiryTimer.current);
      const remaining = getExpirationTime(session.expiration) - Date.now();
      if (remaining <= 0) {
        signOut();
        return;
      }
      expiryTimer.current = setTimeout(scheduleExpiry, Math.min(remaining, MAX_TIMEOUT_MS));
    };

    scheduleExpiry();

    // Timer laufen im Hintergrund auf Mobile nicht zuverlässig: beim Zurückkehren erneut prüfen
    const subscription = AppState.addEventListener("change", (state) => {
      if (state === "active") scheduleExpiry();
    });

    return () => {
      subscription.remove();
      if (expiryTimer.current) {
        clearTimeout(expiryTimer.current);
        expiryTimer.current = null;
      }
    };
  }, [session, signOut]);

  // Lehnt das Backend das Token ab (401), ist die Sitzung ebenfalls beendet
  useEffect(() => {
    setUnauthorizedHandler(signOut);
    return () => setUnauthorizedHandler(null);
  }, [signOut]);

  const value = useMemo(
    () => ({ status, session, signIn, signOut }),
    [status, session, signIn, signOut],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
};

export const useAuth = (): AuthContextValue => {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth muss innerhalb von AuthProvider verwendet werden.");
  }
  return context;
};
