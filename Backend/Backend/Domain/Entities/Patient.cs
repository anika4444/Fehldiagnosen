using Backend.Domain.Enums;
using Backend.Domain.Interfaces;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Backend.Domain.Entities
{
    public class Patient : IEntity
    {
        public int Id { get; set; }

        // Fremdschlüssel auf AspNetUsers.Id (varchar(255)); eindeutig, da ein User genau einen Patienten hat
        [Required, MaxLength(255)]
        public string UserId { get; set; } = string.Empty;

        // War bisher ein Feld statt einer Property und wurde von EF deshalb ignoriert
        public ApplicationUser? ApplicationUser { get; set; }

        // Gleiche Länge wie AspNetUsers.UserName
        [Required, MaxLength(256)]
        public string UserName { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        public DateTime DateOfBirth { get; set; }
        
        public Gender? Gender { get; set; }

        public List<PatientSymptom> SymptomEntries { get; set; } = [];
        
        public List<Medication> MedicationEntries { get; set; } = [];

        public List<MedicalHistoryEntry> MedicalHistoryEntries { get; set; } = [];

        public List<Diagnosis> Diagnoses { get; set; } = [];

        public int? CommunicationLevelId { get; set; }
        
        [ForeignKey("CommunicationLevelId")]
        public CommunicationLevel? CommunicationLevel { get; set; }
    }
}
