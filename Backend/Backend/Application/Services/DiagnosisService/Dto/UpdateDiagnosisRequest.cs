using System.ComponentModel.DataAnnotations;
using Backend.Domain.Enums;

namespace Backend.Application.Services.DiagnosisService.Dto;

public class UpdateDiagnosisRequest
{
    [MaxLength(200)]
    public string? Title { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    [MaxLength(20)]
    public string? IcdCode { get; set; }

    [MaxLength(50)]
    public string? Severity { get; set; }

    [MaxLength(50)]
    public string? SideLocalization { get; set; }

    public ConditionStatus? ConditionStatus { get; set; }

    [MaxLength(500)]
    public string? MedicationText { get; set; }

    [MaxLength(1000)]
    public string? Symptoms { get; set; }

    [MaxLength(1000)]
    public string? Findings { get; set; }

    [MaxLength(1000)]
    public string? TherapeuticMeasures { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    public DateTime? DiagnosisDate { get; set; }
}
