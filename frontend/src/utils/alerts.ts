import { Alert, Platform } from "react-native";

export const confirmDeleteDialog = (onConfirm: () => void) => {
  if (Platform.OS === "web") {
    if (window.confirm("Möchten Sie diesen Eintrag wirklich löschen?")) {
      onConfirm();
    }
  } else {
    Alert.alert("Löschen", "Möchten Sie diesen Eintrag wirklich entfernen?", [
      { text: "Abbrechen", style: "cancel" },
      { text: "Löschen", style: "destructive", onPress: onConfirm },
    ]);
  }
};

// Zeigt einen Hinweis mit einem einzigen Button und wartet, bis er bestätigt wurde.
// Web: window.alert blockiert ohnehin bis zum Klick.
// iOS/Android: Erst "Verstanden" (oder Schließen auf Android) löst die Promise auf.
export const showAcknowledgeAlert = (
  title: string,
  message: string,
): Promise<void> =>
  new Promise((resolve) => {
    if (Platform.OS === "web") {
      window.alert(`${title}\n\n${message}`);
      resolve();
      return;
    }

    Alert.alert(
      title,
      message,
      [{ text: "Verstanden", style: "default", onPress: () => resolve() }],
      { cancelable: false, onDismiss: () => resolve() },
    );
  });

export const showSuccessAlert = (message: string) => {
  if (Platform.OS !== "web") {
    Alert.alert("Erfolg", message);
  }
};

export const showErrorAlert = (message: string) => {
  //Alert.alert zeigt im Web nichts an, deshalb dort window.alert
  if (Platform.OS === "web") {
    window.alert(`Fehler\n\n${message}`);
  } else {
    Alert.alert("Fehler", message);
  }
};
