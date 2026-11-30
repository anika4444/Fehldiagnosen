import { ImagePickerAsset } from "expo-image-picker";

import {
  CreateMedicationRequest,
  MedicationResponse,
  MedicationScanResponse,
} from "@/types/medication-type";

import axiosConfig from "./axiosConfig";
import { buildFormData } from "./form-data";

export const medicationService = {
  // GET /api/medications/{id}
  getMedicationById: async (medicationId: number) => {
    const response = await axiosConfig.get<MedicationResponse>(
      `/medications/${medicationId}`,
    );
    return response.data;
  },

  // DELETE /api/medications/{id}
  deleteMedication: async (medicationId: number) => {
    await axiosConfig.delete(`/medications/${medicationId}`);
  },

  // GET /api/patients/{patientId}/medications
  getMedicationsByPatientId: async (patientId: number) => {
    const response = await axiosConfig.get<MedicationResponse[]>(
      `/patients/${patientId}/medications`,
    );
    return response.data;
  },

  // POST /api/patients/{patientId}/medications
  createMedication: async (
    patientId: number,
    data: CreateMedicationRequest,
  ) => {
    const response = await axiosConfig.post(
      `/patients/${patientId}/medications`,
      data,
    );
    return response.data;
  },

  // PUT /api/patients/{patientId}/medications
  updateMedication: async (
    patientId: number,
    medicationId: number,
    data: CreateMedicationRequest,
  ) => {
    const response = await axiosConfig.put(
      `/patients/${patientId}/medications/${medicationId}`,
      data,
    );
    return response.data;
  },

  scanMedicationImage: async (
    imageAsset: Pick<ImagePickerAsset, "uri" | "fileName" | "mimeType">,
  ): Promise<MedicationScanResponse> => {
    // "image" ist der Parametername im C#-Controller
    const formData = await buildFormData("image", {
      uri: imageAsset.uri,
      name: imageAsset.fileName ?? "scan.jpg",
      type: imageAsset.mimeType ?? "image/jpeg",
    });

    const response = await axiosConfig.post<MedicationScanResponse>(
      "/medications/scan",
      formData,
      {
        headers: {
          "Content-Type": "multipart/form-data",
        },
      },
    );
    return response.data;
  },
};
