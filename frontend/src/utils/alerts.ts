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
  // Alert.alert macht in react-native-web nichts, Fehler würden im Browser sonst verschluckt
  if (Platform.OS === "web") {
    window.alert(`Fehler\n\n${message}`);
  } else {
    Alert.alert("Fehler", message);
  }
};

export const confirmActionDialog = (
  title: string,
  message: string,
  confirmLabel: string,
  onConfirm: () => void,
) => {
  if (Platform.OS === "web") {
    if (window.confirm(`${title}\n\n${message}`)) {
      onConfirm();
    }
  } else {
    Alert.alert(title, message, [
      { text: "Abbrechen", style: "cancel" },
      { text: confirmLabel, style: "destructive", onPress: onConfirm },
    ]);
  }
};
