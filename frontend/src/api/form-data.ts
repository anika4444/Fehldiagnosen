import { Platform } from "react-native";

// Datei, die per multipart/form-data hochgeladen wird
export interface UploadAsset {
  uri: string;
  name: string;
  type: string;
}

// Datei-Teil, wie ihn der FormData-Polyfill von React Native (iOS/Android) erwartet
interface NativeFormDataFile {
  uri: string;
  name: string;
  type: string;
}

// Baut ein FormData mit genau einer Datei unter fieldName
// (muss zum Parameternamen im C#-Controller passen).
// Web: Der Browser braucht ein echtes Blob.
// Mobile: React Native liest die Datei selbst über die URI; file:// bleibt dabei erhalten.
export const buildFormData = async (
  fieldName: string,
  asset: UploadAsset,
): Promise<FormData> => {
  const formData = new FormData();

  if (Platform.OS === "web") {
    const response = await fetch(asset.uri);
    const blob = await response.blob();
    formData.append(fieldName, blob, asset.name);
  } else {
    const file: NativeFormDataFile = {
      uri: asset.uri,
      name: asset.name,
      type: asset.type,
    };
    // Die DOM-Typen kennen nur string | Blob; der RN-Polyfill akzeptiert dieses Objekt.
    // Einzige Stelle mit Cast, statt "as any" in jedem Service.
    formData.append(fieldName, file as unknown as Blob);
  }

  return formData;
};
