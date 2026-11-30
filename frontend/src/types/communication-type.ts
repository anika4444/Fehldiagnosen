export interface CommunicationAnswerResponse {
  id: number;
  text: string;
}

export interface CommunicationQuestionResponse {
  id: number;
  text: string;
  answers: CommunicationAnswerResponse[];
}

export interface CommunicationLevelResponse {
  id: number;
  patientId: number;
  levelName: string;
  levelDescription: string;
  actionRecommendation: string;
}

// Antwort-IDs sind nur innerhalb einer Frage eindeutig, deshalb immer mit Frage
export interface SelectedCommunicationAnswer {
  questionId: number;
  answerId: number;
}

export interface CreateCommunicationLevelRequest {
  // Genau eine Antwort pro Frage
  answers: SelectedCommunicationAnswer[];
}
