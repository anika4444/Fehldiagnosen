import { useAuth } from "@/auth/auth-context";

// Patient-ID der aktuellen Sitzung; null, wenn niemand angemeldet ist
export const usePatient = () => {
  const { session } = useAuth();
  return { patientId: session?.patientId ?? null };
};
