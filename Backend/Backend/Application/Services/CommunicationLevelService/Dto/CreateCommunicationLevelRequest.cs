namespace Backend.Application.Services.CommunicationLevelService.Dto
{
    public class CreateCommunicationLevelRequest
    {
        // Genau eine Antwort pro Frage. Antwort-IDs sind nur innerhalb einer Frage eindeutig,
        // deshalb wird immer die Frage mitgeschickt.
        public List<SelectedCommunicationAnswer> Answers { get; set; } = new();
    }

    public class SelectedCommunicationAnswer
    {
        public int QuestionId { get; set; }
        public int AnswerId { get; set; }
    }
}