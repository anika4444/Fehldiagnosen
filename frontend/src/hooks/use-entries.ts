import { useCallback, useEffect, useRef, useState } from "react";

import { getErrorMessage } from "@/utils/errors";

// Was useEntries von einem Service braucht.
// Das Objekt muss stabil sein (Modul-Konstante oder useMemo), sonst wird bei jedem Render neu geladen.
export interface EntryApi<TEntry, TPayload> {
  load: (patientId: number) => Promise<TEntry[]>;
  create: (patientId: number, payload: TPayload) => Promise<unknown>;
  update: (
    patientId: number,
    entryId: number,
    payload: TPayload,
  ) => Promise<unknown>;
  remove: (entryId: number) => Promise<unknown>;
  // Fallback, wenn das Backend keine lesbare Meldung liefert
  loadErrorMessage: string;
}

// Lädt die Einträge eines Patienten und bietet Speichern/Löschen mit anschließendem Neuladen
export const useEntries = <TEntry, TPayload>(
  patientId: number | null,
  api: EntryApi<TEntry, TPayload>,
) => {
  const [entries, setEntries] = useState<TEntry[]>([]);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Nur die Antwort der letzten Anfrage übernehmen (z.B. beim schnellen Datumswechsel)
  const latestRequest = useRef(0);

  const fetchEntries = useCallback(async () => {
    if (!patientId) return;

    const requestId = ++latestRequest.current;
    setIsLoading(true);
    setError(null);
    try {
      const data = await api.load(patientId);
      if (requestId === latestRequest.current) setEntries(data);
    } catch (err) {
      if (requestId === latestRequest.current) {
        setError(getErrorMessage(err, api.loadErrorMessage));
      }
    } finally {
      if (requestId === latestRequest.current) setIsLoading(false);
    }
  }, [patientId, api]);

  useEffect(() => {
    fetchEntries();
  }, [fetchEntries]);

  const saveEntry = useCallback(
    async (payload: TPayload, entryId?: number) => {
      if (!patientId) throw new Error("Sitzung abgelaufen.");

      if (entryId) {
        await api.update(patientId, entryId, payload);
      } else {
        await api.create(patientId, payload);
      }
      await fetchEntries();
    },
    [patientId, api, fetchEntries],
  );

  const deleteEntry = useCallback(
    async (entryId: number) => {
      await api.remove(entryId);
      await fetchEntries();
    },
    [api, fetchEntries],
  );

  return { entries, isLoading, error, fetchEntries, saveEntry, deleteEntry };
};
