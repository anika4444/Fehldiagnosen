namespace Backend.Application.Services.DrugInteractionService.Dto
{
    // Eine gefundene Wechselwirkung zwischen dem neuen und einem bestehenden Medikament.
    // Die Formulierung für die Anzeige übernimmt das Frontend.
    public class InteractionWarningDto
    {
        // Name des bestehenden Medikaments, mit dem die Wechselwirkung besteht
        public string InteractingDrug { get; set; } = string.Empty;

        // Beschreibung der Wechselwirkung (ins Deutsche übersetzt, falls möglich)
        public string Description { get; set; } = string.Empty;
    }
}
