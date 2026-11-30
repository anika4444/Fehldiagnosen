import api from "@/api/axiosConfig";

export interface SymptomDefinitionResult {
  id: number;
  name: string;
}

export const symptomDefinitionService = {
  // Fehler werden nicht mehr verschluckt, damit das Eingabefeld sie anzeigen kann.
  // signal: bricht die Anfrage ab, wenn eine neuere Suche startet
  search: async (
    name: string,
    signal?: AbortSignal,
  ): Promise<SymptomDefinitionResult[]> => {
    const response = await api.get(
      `/symptoms/definition?name=${encodeURIComponent(name)}`,
      { signal },
    );
    return response.data ?? [];
  },
};
