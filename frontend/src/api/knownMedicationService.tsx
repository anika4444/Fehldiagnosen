import api from "@/api/axiosConfig";

export interface KnownMedicationResult {
  id: number;
  name: string;
  substance: string | null;
  atcCode: string | null;
  dosage: string | null;
  prescriptionRequired: string | null;
}

export const knownMedicationService = {
  // signal: bricht die Anfrage ab, wenn eine neuere Suche startet
  search: async (
    query: string,
    signal?: AbortSignal,
  ): Promise<KnownMedicationResult[]> => {
    const response = await api.get(
      `/known-medications/search?q=${encodeURIComponent(query)}`,
      { signal },
    );
    return response.data;
  },
};
