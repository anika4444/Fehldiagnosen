using System.ComponentModel.DataAnnotations;
using Backend.Domain.Entities;
using Backend.Domain.Enums;

namespace Backend.Application.Services.MedicalHistoryEntryService.Dto
{
    public class UpdateMedicalHistoryEntryRequest
    {
        [MaxLength(10)]
        public string? ICD10Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(2000)]
        public string Diagnosis { get; set; } = string.Empty;

        public int Year { get; set; }

        public ConditionStatus Status { get; set; }

        [MaxLength(2000)]
        public string? Comment { get; set; } = string.Empty;

        public string? AiExplanation { get; set; }
    }
}
