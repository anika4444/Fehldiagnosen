import * as DocumentPicker from "expo-document-picker";
import { useCallback, useRef, useState } from "react";

import { diagnosisService } from "@/api/diagnosisService";
import { UploadAsset } from "@/api/form-data";
import { getErrorMessage } from "@/utils/errors";
import { convertToJpeg, isHeic } from "@/utils/image-conversion";

// Backend akzeptiert PDF, PNG, JPEG bis 10 MB; HEIC wird vorher in JPEG umgewandelt
const ACCEPTED_TYPES = [
  "application/pdf",
  "image/png",
  "image/jpeg",
  "image/heic",
  "image/heif",
];
const MAX_FILE_BYTES = 10 * 1024 * 1024;

// Arztbrief auswählen, hochladen und vom Backend als Diagnose anlegen lassen.
// Wirft bei Fehlern ein Error mit anzeigbarer Meldung; Alerts zeigt der Screen.
export const useMedicalLetterUpload = (
  patientId: number | null,
  onUploaded?: () => void | Promise<void>,
) => {
  const [isScanning, setIsScanning] = useState(false);
  // Verhindert einen zweiten Upload, solange der erste noch läuft
  const isBusy = useRef(false);

  // true = hochgeladen, false = abgebrochen oder läuft bereits
  const uploadMedicalLetter = useCallback(async (): Promise<boolean> => {
    if (isBusy.current) return false;
    if (!patientId) throw new Error("Sitzung abgelaufen.");

    isBusy.current = true;
    try {
      const result = await DocumentPicker.getDocumentAsync({
        type: ACCEPTED_TYPES,
        copyToCacheDirectory: true,
      });
      if (result.canceled || !result.assets?.[0]) return false;

      const picked = result.assets[0];
      if (picked.size != null && picked.size > MAX_FILE_BYTES) {
        throw new Error("Die Datei ist zu groß (maximal 10 MB).");
      }

      setIsScanning(true);

      let file: UploadAsset = {
        uri: picked.uri,
        name: picked.name,
        type: picked.mimeType ?? "image/jpeg",
      };

      if (isHeic(picked)) {
        try {
          file = await convertToJpeg(picked);
        } catch (conversionError) {
          console.error(conversionError);
          throw new Error(
            "Das HEIC-Foto konnte nicht umgewandelt werden. Bitte als JPEG oder PDF hochladen.",
          );
        }
      }

      try {
        await diagnosisService.scanAndCreateDocument(patientId, file);
      } catch (uploadError) {
        console.error(uploadError);
        // Das Backend liefert bei 400/404/413/415/422/500 einen lesbaren Grund als Text
        throw new Error(
          getErrorMessage(
            uploadError,
            "Der Arztbrief konnte nicht verarbeitet werden.",
          ),
        );
      }

      await onUploaded?.();
      return true;
    } finally {
      isBusy.current = false;
      setIsScanning(false);
    }
  }, [patientId, onUploaded]);

  return { isScanning, uploadMedicalLetter };
};
