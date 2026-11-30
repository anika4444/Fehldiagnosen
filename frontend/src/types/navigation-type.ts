import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Href } from "expo-router";

type IconName = React.ComponentProps<typeof MaterialCommunityIcons>["name"];

export interface MenuItem {
  id: string;
  title: string;
  subtitle: string;
  icon: IconName;
  route: Href;
}

export const MENU_ITEMS: MenuItem[] = [
  {
    id: "emergency",
    title: "Notfallzugang",
    subtitle: "QR-Code und PIN für Helfer",
    icon: "medical-bag",
    route: "/emergency" as Href,
  },
  {
    id: "meds",
    title: "Aktuelle Medikamente",
    subtitle: "Welche Medikamente nehmen Sie ein?",
    icon: "pill",
    route: "/medications" as Href,
  },
  {
    id: "family",
    title: "Familienanamnese",
    subtitle: "Welche Krankheiten gibt es in Ihrer Familie?",
    icon: "account-group-outline",
    route: "/familyhistory" as Href,
  },
  {
    id: "diagnosis",
    title: "Diagnosen",
    subtitle: "Welche Diagnosen wurden bei Ihnen gestellt?",
    icon: "stethoscope",
    route: "/diagnosis" as Href,
  },
  {
    id: "communication",
    title: "Kommunikationstool",
    subtitle: "Wie ausführlich sollen die Erklärungen sein?",
    icon: "message-text-outline",
    route: "/communicationlevel" as Href,
  },
  {
    id: "checkup",
    title: "Digitaler Checkup",
    subtitle: "KI-Zusammenfassung Ihrer Daten",
    icon: "heart-pulse",
    route: "/checkup" as Href,
  },
];
