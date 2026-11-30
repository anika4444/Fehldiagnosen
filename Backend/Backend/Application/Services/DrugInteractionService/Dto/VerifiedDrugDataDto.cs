namespace Backend.Application.Services.DrugInteractionService.Dto
{
    // Geprüfte Wirkstoffdaten aus der importierten DrugBank-Datenbank, zugeordnet über den ATC-Code.
    // Die KI-Zusammenfassung darf medizinische Angaben zu Medikamenten nur aus diesen Daten übernehmen.
    public sealed class VerifiedDrugDataDto
    {
        public const string SourceName = "DrugBank";

        // ATC-Code -> Toxizitäts-/Nebenwirkungstext aus DrugBank
        public Dictionary<string, string> SideEffectsByAtcCode { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        // Dokumentierte Wechselwirkungen zwischen den übergebenen Wirkstoffen
        public List<string> Interactions { get; set; } = new();
    }
}
