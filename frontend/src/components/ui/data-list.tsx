import React from "react";
import {
  ActivityIndicator,
  FlatList,
  StyleProp,
  StyleSheet,
  View,
  ViewStyle,
} from "react-native";

import { ThemedText } from "../themed-text";

interface DataListProps<T extends { id: number | string }> {
  data: T[];
  isLoading: boolean;
  error: string | null;
  emptyMessage: string;
  themeColor: string;
  renderItem: (item: T) => React.ReactElement;
  // Alles, was über der Liste steht (Header, Buttons, Formular), scrollt mit
  ListHeaderComponent?: React.ReactElement;
  style?: StyleProp<ViewStyle>;
  keyboardShouldPersistTaps?: "always" | "never" | "handled";
}

// Scrollbare Liste wie in symptom.tsx. Laden, Fehler und leere Liste
// werden über ListEmptyComponent unter dem Header angezeigt.
export const DataList = <T extends { id: number | string }>({
  data,
  isLoading,
  error,
  emptyMessage,
  themeColor,
  renderItem,
  ListHeaderComponent,
  style,
  keyboardShouldPersistTaps,
}: DataListProps<T>) => {
  // Bei Fehler oder während des Ladens keine (veralteten) Einträge zeigen
  const visibleData = isLoading || error ? [] : data;

  const renderStatus = () => {
    if (isLoading) {
      return (
        <ActivityIndicator
          size="large"
          color={themeColor}
          style={styles.status}
        />
      );
    }
    if (error) {
      return (
        <ThemedText style={[styles.status, styles.error]}>{error}</ThemedText>
      );
    }
    return <ThemedText style={styles.status}>{emptyMessage}</ThemedText>;
  };

  return (
    <FlatList
      data={visibleData}
      keyExtractor={(item) => item.id.toString()}
      style={style}
      contentContainerStyle={styles.container}
      ListHeaderComponent={ListHeaderComponent}
      ListEmptyComponent={renderStatus}
      keyboardShouldPersistTaps={keyboardShouldPersistTaps}
      renderItem={({ item }) => (
        <View style={styles.itemWrapper}>{renderItem(item)}</View>
      )}
    />
  );
};

const styles = StyleSheet.create({
  container: {
    flexGrow: 1,
    paddingBottom: 40,
  },
  itemWrapper: {
    paddingHorizontal: 20,
  },
  status: {
    marginTop: 20,
    paddingHorizontal: 20,
  },
  error: {
    color: "red",
  },
});
