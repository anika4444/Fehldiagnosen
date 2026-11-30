import { useMemo } from "react";

import { symptomService } from "@/api/symptomService";
import { EntryApi, useEntries } from "@/hooks/use-entries";
import {
  PatientSymptomRequest,
  PatientSymptomResponse,
  SymptomFormData,
} from "@/types/symptom-type";
import { toLocalDateString } from "@/utils/date";

// Formulardaten in den Request für das Backend umwandeln
const toRequest = (formData: SymptomFormData): PatientSymptomRequest => ({
  symptomName: formData.symptomName,
  occurrenceTime: formData.occurrenceTime,
  intensity: formData.intensity,
  duration: formData.duration,
  possibleTrigger: formData.possibleTriggers,
  notes: formData.notes,
  details: formData.details || {},
});

// Symptome eines Tages. Neu geladen wird nur, wenn sich der Kalendertag ändert,
// nicht bei jedem neuen Date-Objekt.
export const useSymptoms = (patientId: number | null, date: Date) => {
  const day = toLocalDateString(date);

  const symptomApi = useMemo<EntryApi<PatientSymptomResponse, SymptomFormData>>(
    () => ({
      load: (id) => symptomService.getPatientSymptoms(id, day),
      create: (id, formData) =>
        symptomService.createPatientSymptom(id, toRequest(formData)),
      update: (id, symptomId, formData) =>
        symptomService.updatePatientSymptom(id, symptomId, toRequest(formData)),
      remove: symptomService.deleteSymptom,
      loadErrorMessage: "Fehler beim Laden der Symptome.",
    }),
    [day],
  );

  return useEntries(patientId, symptomApi);
};
