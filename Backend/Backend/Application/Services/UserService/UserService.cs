using Backend.Application.Common.Results;
using Backend.Application.Repositories;
using Backend.Application.Services.UserService.Dto;
using Backend.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Backend.Application.Services.UserService
{
    public class UserService : IUserService
    {
        private const string InvalidCredentialsMessage = "Benutzername oder Passwort ist falsch.";
        private const string RegistrationFailedMessage = "Die Registrierung ist fehlgeschlagen. Bitte versuchen Sie es erneut.";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _configuration;
        private readonly IPatientRepository _patientRepository;
        private readonly ITransactionRunner _transactionRunner;

        public UserService(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            IConfiguration configuration,
            IPatientRepository patientRepository,
            ITransactionRunner transactionRunner)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _configuration = configuration;
            _patientRepository = patientRepository;
            _transactionRunner = transactionRunner;
        }

        public async Task<ServiceResult<Object>> Login(LoginDto loginDto)
        {
            var user = await _userManager.FindByNameAsync(loginDto.Username);
            if (user == null)
            {
                return ServiceResult<Object>.Unauthorized(InvalidCredentialsMessage);
            }

            // Zählt Fehlversuche und sperrt das Konto nach MaxFailedAccessAttempts (siehe Program.cs).
            // Ein erfolgreicher Login setzt den Zähler zurück. Es wird kein Cookie gesetzt.
            var signInResult = await _signInManager.CheckPasswordSignInAsync(user, loginDto.Password, lockoutOnFailure: true);

            if (signInResult.IsLockedOut)
            {
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(user);
                var minutes = lockoutEnd.HasValue
                    ? Math.Max(1, (int)Math.Ceiling((lockoutEnd.Value - DateTimeOffset.UtcNow).TotalMinutes))
                    : 15;
                return ServiceResult<Object>.Unauthorized($"Zu viele fehlgeschlagene Anmeldeversuche. Das Konto ist für {minutes} Minuten gesperrt.");
            }

            if (signInResult.Succeeded)
            {
                var userRoles = await _userManager.GetRolesAsync(user);
                var authClaims = new List<Claim>
                {
                    new Claim(JwtRegisteredClaimNames.Sub, user.Id),
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                };

                authClaims.AddRange(userRoles.Select(role => new Claim(ClaimTypes.Role, role)));

                var patient = await _patientRepository.FindByUserIdAsync(user.Id);
                if (patient != null)
                {
                    authClaims.Add(new Claim("PatientId", patient.Id.ToString()));
                }

                var authSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration.GetSection("JwtSettings")["Secret"]));

                var expiresInMinutes = _configuration.GetValue<int?>("JwtSettings:ExpiresInMinutes") ?? 60;

                var token = new JwtSecurityToken(
                    claims: authClaims,
                    expires: DateTime.UtcNow.AddMinutes(expiresInMinutes),
                    signingCredentials: new SigningCredentials(authSigningKey, SecurityAlgorithms.HmacSha256));

                return ServiceResult<Object>.Success(new
                {
                    token = new JwtSecurityTokenHandler().WriteToken(token),
                    expiration = token.ValidTo,
                    userId = user.Id,
                    patientId = patient?.Id,
                    firstName = patient?.FirstName
                });
            }
            return ServiceResult<Object>.Unauthorized(InvalidCredentialsMessage);
        }

        public async Task<ServiceResult> Register(RegisterDto registerDto)
        {
            var userExists = await _userManager.FindByNameAsync(registerDto.UserName);

            if (userExists != null)
            {
                return ServiceResult.Conflict("Dieser Benutzername ist bereits vergeben.");
            }

            try
            {
                // User, Rolle und Patient gemeinsam: Schlägt ein Schritt fehl, wird nichts gespeichert
                return await _transactionRunner.RunAsync(() => CreatePatientUserAsync(registerDto));
            }
            catch (Exception)
            {
                return ServiceResult.InternalServerError(RegistrationFailedMessage);
            }
        }

        private async Task<ServiceResult> CreatePatientUserAsync(RegisterDto registerDto)
        {
            var user = new ApplicationUser()
            {
                Email = registerDto.Email,
                SecurityStamp = Guid.NewGuid().ToString(),
                UserName = registerDto.UserName
            };

            var createResult = await _userManager.CreateAsync(user, registerDto.Password);
            if (!createResult.Succeeded)
            {
                // Texte kommen aus GermanIdentityErrorDescriber (z.B. Passwort-Regeln)
                return ServiceResult.Invalid(string.Join(" ", createResult.Errors.Select(e => e.Description)));
            }

            var roleResult = await _userManager.AddToRoleAsync(user, "Patient");
            if (!roleResult.Succeeded)
            {
                return ServiceResult.InternalServerError(RegistrationFailedMessage);
            }

            var newPatient = new Patient
            {
                UserId = user.Id,
                ApplicationUser = user,
                UserName = registerDto.UserName,
                FirstName = registerDto.FirstName,
                LastName = registerDto.LastName,
                DateOfBirth = registerDto.DateOfBirth,
            };

            await _patientRepository.AddAsync(newPatient);

            return ServiceResult.Success();
        }
    }
}