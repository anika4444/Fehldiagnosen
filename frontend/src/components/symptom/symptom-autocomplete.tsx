import {
  ActivityIndicator,
  ScrollView,
  StyleSheet,
  TextInput,
  TouchableOpacity,
  View,
} from "react-native";

import {
  SymptomDefinitionResult,
  symptomDefinitionService,
} from "@/api/symptomDefinitionService";
import { ThemedText } from "@/components/themed-text";
import { Colors } from "@/constants/theme";
import { useColorScheme } from "@/hooks/use-color-scheme.web";
import { useDebouncedSearch } from "@/hooks/use-debounced-search";

interface Props {
  value: string;
  onChangeText: (text: string) => void;
  errorText?: string;
}

export function SymptomAutocomplete({ value, onChangeText, errorText }: Props) {
  const colorScheme = useColorScheme() ?? "light";
  const theme = Colors[colorScheme];
  const hasError = !!errorText;

  const {
    results: suggestions,
    isLoading,
    error: searchError,
    search,
    clear,
  } = useDebouncedSearch(symptomDefinitionService.search, {
    errorMessage:
      "Vorschläge konnten nicht geladen werden. Sie können den Namen trotzdem eingeben.",
  });
  const showSuggestions = suggestions.length > 0;

  const handleChangeText = (text: string) => {
    onChangeText(text);
    search(text);
  };

  const handleSelect = (symptom: SymptomDefinitionResult) => {
    onChangeText(symptom.name);
    clear();
  };

  return (
    <View style={styles.container}>
      <ThemedText style={styles.label}>
        Symptomname{" "}
        <ThemedText style={[styles.required, { color: theme.closeIconColor }]}>
          *
        </ThemedText>
      </ThemedText>

      <View style={styles.inputWrapper}>
        <TextInput
          style={[
            styles.input,
            {
              color: theme.text,
              backgroundColor: theme.background,
            },
            hasError && { borderColor: theme.closeIconColor, borderWidth: 1.5 },
          ]}
          value={value}
          onChangeText={handleChangeText}
          placeholder="z.B. Kopfschmerzen"
          placeholderTextColor={theme.text + "80"}
        />
        {isLoading && (
          <ActivityIndicator
            size="small"
            color={theme.primary}
            style={styles.loadingIndicator}
          />
        )}
      </View>

      {errorText && (
        <ThemedText style={[styles.error, { color: theme.closeIconColor }]}>
          {errorText}
        </ThemedText>
      )}
      {searchError && (
        <ThemedText style={[styles.error, { color: theme.closeIconColor }]}>
          {searchError}
        </ThemedText>
      )}

      {showSuggestions && (
        <View style={[styles.dropdown, { backgroundColor: theme.background }]}>
          <ScrollView keyboardShouldPersistTaps="handled">
            {suggestions.map((item, index) => (
              <View key={item.id.toString()}>
                <TouchableOpacity
                  style={styles.suggestionItem}
                  onPress={() => handleSelect(item)}
                >
                  <ThemedText style={styles.suggestionName}>
                    {item.name}
                  </ThemedText>
                </TouchableOpacity>
                {index < suggestions.length - 1 && (
                  <View
                    style={[
                      styles.separator,
                      { borderColor: theme.surface + "50" },
                    ]}
                  />
                )}
              </View>
            ))}
          </ScrollView>
        </View>
      )}
    </View>
  );
}
const styles = StyleSheet.create({
  container: {
    marginBottom: 16,
    zIndex: 9999,
    position: "relative",
  },
  label: { fontSize: 14, marginBottom: 8, fontWeight: "500" },
  required: { fontWeight: "bold" },
  inputWrapper: {
    position: "relative",
    justifyContent: "center",
  },
  input: {
    borderWidth: 1,
    borderRadius: 12,
    padding: 12,
    paddingRight: 40,
    fontSize: 15,
  },
  loadingIndicator: {
    position: "absolute",
    right: 12,
  },
  error: { fontSize: 12, marginTop: 4 },
  dropdown: {
    position: "absolute",
    top: 76,
    left: 0,
    right: 0,
    borderWidth: 1,
    borderRadius: 12, // Angepasst auf 12
    maxHeight: 180,
    zIndex: 9999,
    elevation: 5,
  },
  suggestionItem: { padding: 12 },
  suggestionName: { fontSize: 15, fontWeight: "500" },
  separator: { borderBottomWidth: 1 },
});
