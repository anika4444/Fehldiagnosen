using Backend.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Backend.Application.Services.UserService.Dto
{
    public class RegisterDto
    {
        // Limits wie Patient bzw. AspNetUsers
        [Required(ErrorMessage = "Benutzername ist erforderlich.")]
        [MaxLength(256, ErrorMessage = "Der Benutzername darf höchstens 256 Zeichen lang sein.")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "E-Mail ist erforderlich.")]
        [EmailAddress(ErrorMessage = "Die E-Mail-Adresse ist ungültig.")]
        [MaxLength(256, ErrorMessage = "Die E-Mail-Adresse darf höchstens 256 Zeichen lang sein.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Passwort ist erforderlich.")]
        [MaxLength(100, ErrorMessage = "Das Passwort darf höchstens 100 Zeichen lang sein.")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vorname ist erforderlich.")]
        [MaxLength(100, ErrorMessage = "Der Vorname darf höchstens 100 Zeichen lang sein.")]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Nachname ist erforderlich.")]
        [MaxLength(100, ErrorMessage = "Der Nachname darf höchstens 100 Zeichen lang sein.")]
        public string LastName { get; set; } = string.Empty;

        public DateTime DateOfBirth { get; set; }

        public Gender? Gender { get; set; }
    }
}
