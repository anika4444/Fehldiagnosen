using Backend.Domain.Enums;
using Backend.Domain.Interfaces;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Backend.Domain.Entities
{
    public class Medication : IEntity
    {
        public int Id { get; set; }

        [Required]
        public int PatientId { get; set; }

        [ForeignKey("PatientId")]
        public Patient? Patient { get; set; }

        [Required]
        [MaxLength(150)]
        public required string Name { get; set; }

        [MaxLength(100)]
        public string? Dosage { get; set; }

        [MaxLength(100)]
        public string? IntakeFrequency { get; set; }

        public DateTime? IntakeStartDate { get; set; }

        [Range(0, 3650)]
        public int DurationInDays { get; set; }

        public DateTime? EndDate => DurationInDays > 0 ? IntakeStartDate?.AddDays(DurationInDays) : null;

        // Ohne Dauer oder Startdatum gilt die Medikation als laufend
        public bool IsActiveOn(DateTime date) => DurationInDays == 0 || EndDate == null || EndDate.Value.Date >= date.Date;

        [MaxLength(200)]
        public string? Indication { get; set; }

        [MaxLength(20)]
        public string? AtcCode { get; set; }

        public EntryBy? EntryBy { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        // Needed for "data last updated" in the emergency portal
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}