import { familyHistoryService } from "@/api/familyHistoryService";
import { EntryApi, useEntries } from "@/hooks/use-entries";
import {
  CreateFamilyHistoryEntryRequest,
  FamilyHistoryEntryResponse,
} from "@/types/family-history-type";

const familyHistoryApi: EntryApi<
  FamilyHistoryEntryResponse,
  CreateFamilyHistoryEntryRequest
> = {
  load: familyHistoryService.getEntriesByPatientId,
  create: familyHistoryService.createEntry,
  update: familyHistoryService.updateEntry,
  remove: familyHistoryService.deleteEntry,
  loadErrorMessage: "Fehler beim Laden der Familienanamnese.",
};

export const useFamilyHistory = (patientId: number | null) =>
  useEntries(patientId, familyHistoryApi);
