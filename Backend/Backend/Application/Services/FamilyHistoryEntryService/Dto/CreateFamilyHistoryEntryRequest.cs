using System.ComponentModel.DataAnnotations;

namespace Backend.Application.Services.FamilyHistoryService.Dto
{
    public class CreateFamilyHistoryEntryRequest
    {
        [Required]
        [MaxLength(100)]
        public string Relative { get; set; } = string.Empty;
        
        [Required]
        [MaxLength(200)]
        public string Diagnosis { get; set; } = string.Empty;
        
        [MaxLength(1000)]
        public string? Comment { get; set; }
    }
}