import { useAuth } from "@/auth/auth-context";

// Vorname der aktuellen Sitzung; null, wenn niemand angemeldet ist
export const useCurrentUser = () => {
  const { session } = useAuth();
  return { firstName: session?.firstName || null };
};
