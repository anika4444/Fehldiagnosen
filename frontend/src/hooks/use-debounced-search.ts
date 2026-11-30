import { isCancel } from "axios";
import { useCallback, useEffect, useRef, useState } from "react";

import { getErrorMessage } from "@/utils/errors";

type SearchFn<T> = (query: string, signal: AbortSignal) => Promise<T[]>;

interface Options {
  // Kürzere Eingaben lösen keine Suche aus
  minLength?: number;
  // Wartezeit nach dem letzten Tastendruck in ms
  delay?: number;
  errorMessage?: string;
}

// Suche für Autocomplete-Felder:
// - entprellt: gesucht wird erst, wenn eine Weile nicht getippt wurde
// - eine neue Eingabe bricht die laufende Anfrage ab, ältere Antworten können also nichts überschreiben
// - der Ladezustand endet immer, auch bei Netzfehlern; der Fehler steht in error
export const useDebouncedSearch = <T>(
  searchFn: SearchFn<T>,
  {
    minLength = 2,
    delay = 300,
    errorMessage = "Die Suche ist fehlgeschlagen.",
  }: Options = {},
) => {
  const [results, setResults] = useState<T[]>([]);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const controller = useRef<AbortController | null>(null);

  const cancelPending = useCallback(() => {
    if (timer.current) {
      clearTimeout(timer.current);
      timer.current = null;
    }
    controller.current?.abort();
    controller.current = null;
  }, []);

  const clear = useCallback(() => {
    cancelPending();
    setResults([]);
    setIsLoading(false);
    setError(null);
  }, [cancelPending]);

  const search = useCallback(
    (query: string) => {
      cancelPending();
      setError(null);

      const trimmed = query.trim();
      if (trimmed.length < minLength) {
        setResults([]);
        setIsLoading(false);
        return;
      }

      timer.current = setTimeout(async () => {
        timer.current = null;
        const current = new AbortController();
        controller.current = current;
        setIsLoading(true);

        try {
          const data = await searchFn(trimmed, current.signal);
          if (!current.signal.aborted) setResults(data ?? []);
        } catch (err) {
          // Abgebrochen, weil weitergetippt wurde: kein Fehler
          if (current.signal.aborted || isCancel(err)) return;
          setResults([]);
          setError(getErrorMessage(err, errorMessage));
        } finally {
          // Nur die jeweils letzte Anfrage beendet den Ladezustand
          if (controller.current === current) {
            controller.current = null;
            setIsLoading(false);
          }
        }
      }, delay);
    },
    [cancelPending, searchFn, minLength, delay, errorMessage],
  );

  // Beim Verlassen des Screens nichts mehr setzen
  useEffect(() => cancelPending, [cancelPending]);

  return { results, isLoading, error, search, clear };
};
