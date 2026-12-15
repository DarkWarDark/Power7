using System.ComponentModel.DataAnnotations;

namespace Power7.ViewModels;

public class LoginViewModel
{
    [Required(ErrorMessage = "The email is mandatory")]
    [EmailAddress(ErrorMessage = "The email is invalid")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "The password is mandatory")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}

public class RegisterViewModel
{
    [Required(ErrorMessage = "The name is mandatory")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "The email is mandatory")]
    [EmailAddress(ErrorMessage = "The email is invalid")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "The password is mandatory")]
    [MinLength(8, ErrorMessage = "At least 8 characters")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm the password")]
    [Compare("Password", ErrorMessage = "The passwords are not the same")]
    [DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = string.Empty;
}