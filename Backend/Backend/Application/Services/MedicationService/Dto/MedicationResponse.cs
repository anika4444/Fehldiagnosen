using Backend.Application.Services.DrugInteractionService.Dto;
using Backend.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Backend.Application.Services.MedicationService.Dto
{
    public class MedicationResponse
    {
        public int Id { get; set; }
        
        public  string Name { get; set; }
        
        public int PatientId { get; set; }
        
        public string? Dosage { get; set; }
        
        public string? IntakeFrequency { get; set; }
        
        public DateTime? IntakeStartDate { get; set; }
        
        public int? DurationInDays { get; set; }
        
        public DateTime? EndDate { get; set; }
        
        public string? Indication { get; set; }

        public string? AtcCode { get; set; }

        public EntryBy? EntryBy { get; set; }
        
        public string? Notes { get; set; }

        public string? Substance { get; set; }

        public bool? PrescriptionRequired { get; set; }
        public List<InteractionWarningDto> InteractionWarnings { get; set; } = new List<InteractionWarningDto>();

        // Nur beim Anlegen gesetzt
        public InteractionCheckStatus? InteractionCheckStatus { get; set; }

        public string? InteractionCheckMessage { get; set; }
    }
}