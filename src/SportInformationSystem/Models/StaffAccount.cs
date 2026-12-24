// Учётная запись и формы входа, регистрации и смены пароля.
using System.ComponentModel.DataAnnotations;

namespace SportInformationSystem.Models;

public sealed class StaffAccount
{
    public int Id { get; set; }
    [MaxLength(40)] public string Login { get; set; } = "";
    [MaxLength(40)] public string NormalizedLogin { get; set; } = "";
    [MaxLength(256)] public string PasswordHash { get; set; } = "";
    public Guid SecurityStamp { get; set; } = Guid.NewGuid();
    public bool Active { get; set; } = true;
    public int? CoachId { get; set; }
    public Coach? Coach { get; set; }
    // У тренера есть ссылка на карточку в справочнике, у администратора она отсутствует.
    public string Role => CoachId.HasValue ? Workspace.Coach : Workspace.Admin;
    public bool CanSignIn => Active && (CoachId is null || Coach?.Active == true);
}

public class LoginInput
{
    [Required(ErrorMessage = "Введите логин.")]
    [RegularExpression(@"[a-zA-Z0-9._-]{3,40}", ErrorMessage = "Логин должен содержать 3–40 латинских букв, цифр, точек, дефисов или подчёркиваний.")]
    public string Login { get; set; } = "";

    [Required(ErrorMessage = "Введите пароль.")]
    [StringLength(128, ErrorMessage = "Пароль слишком длинный.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}

public class NewAccountInput : LoginInput
{
    [Required(ErrorMessage = "Повторите пароль.")]
    [Compare(nameof(Password), ErrorMessage = "Пароли не совпадают.")]
    [DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class CoachAccountInput : NewAccountInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Выберите тренера.")]
    public int CoachId { get; set; }
}

public sealed class CoachPasswordInput
{
    [Required(ErrorMessage = "Введите пароль.")]
    [StringLength(128, MinimumLength = 10, ErrorMessage = "Пароль должен содержать от 10 до 128 символов.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Повторите пароль.")]
    [Compare(nameof(Password), ErrorMessage = "Пароли не совпадают.")]
    [DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}
