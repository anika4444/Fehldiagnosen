import {
  CreateDiagnosisEntryRequest,
  DiagnosisEntryResponse,
  UpdateDiagnosisEntryRequest,
} from "@/types/diagnosis-type";

import axiosConfig from "./axiosConfig";
import { buildFormData, UploadAsset } from "./form-data";

export const diagnosisService = {
  getEntriesByPatientId: async (
    patientId: number,
  ): Promise<DiagnosisEntryResponse[]> => {
    const response = await axiosConfig.get<DiagnosisEntryResponse[]>(
      `/patients/${patientId}/diagnoses`,
    );
    return response.data;
  },

  scanAndCreateDocument: async (
    patientId: number,
    file: UploadAsset,
  ): Promise<DiagnosisEntryResponse> => {
    // Sicherheitscheck: Verhindert automatische 400er-Fehler im C#-Routing
    if (!patientId || isNaN(patientId)) {
      throw new Error(
        "Validierungsfehler: Ungültige oder fehlende Patienten-ID.",
      );
    }

    // "file" ist der Parametername im C#-Controller
    const formData = await buildFormData("file", {
      uri: file.uri,
      name: file.name || "arztbrief.jpg",
      type: file.type || "image/jpeg",
    });

    // WICHTIG: Prüfe, ob deine C#-Controller-Basisroute ein "/api" benötigt (z.B. `/api/diagnoses/...`)
    const response = await axiosConfig.post<DiagnosisEntryResponse>(
      `/diagnoses/${patientId}/scan`,
      formData,
      {
        headers: {
          "Content-Type": "multipart/form-data",
        },
      },
    );

    return response.data;
  },

  createEntry: async (
    patientId: number,
    data: CreateDiagnosisEntryRequest,
  ): Promise<DiagnosisEntryResponse> => {
    const response = await axiosConfig.post<DiagnosisEntryResponse>(
      `/patients/${patientId}/diagnoses`,
      { ...data },
    );
    return response.data;
  },

  updateEntry: async (
    patientId: number,
    diagnosisId: number,
    data: UpdateDiagnosisEntryRequest,
  ): Promise<DiagnosisEntryResponse> => {
    const response = await axiosConfig.put<DiagnosisEntryResponse>(
      `/patients/${patientId}/diagnoses/${diagnosisId}`,
      { ...data },
    );
    return response.data;
  },

  deleteEntry: async (diagnosisId: number): Promise<DiagnosisEntryResponse> => {
    const response = await axiosConfig.delete<DiagnosisEntryResponse>(
      `/diagnoses/${diagnosisId}`,
    );
    return response.data;
  },
};
