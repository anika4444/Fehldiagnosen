import { diagnosisService } from "@/api/diagnosisService";
import { EntryApi, useEntries } from "@/hooks/use-entries";
import {
  CreateDiagnosisEntryRequest,
  DiagnosisEntryResponse,
} from "@/types/diagnosis-type";

const diagnosisApi: EntryApi<
  DiagnosisEntryResponse,
  CreateDiagnosisEntryRequest
> = {
  load: diagnosisService.getEntriesByPatientId,
  create: diagnosisService.createEntry,
  update: diagnosisService.updateEntry,
  remove: diagnosisService.deleteEntry,
  loadErrorMessage: "Fehler beim Laden der Diagnosen.",
};

export const useDiagnosis = (patientId: number | null) =>
  useEntries(patientId, diagnosisApi);
