using System.ComponentModel.DataAnnotations;
using web_robotics.Data;

namespace web_robotics.Models;

public sealed class UserProfile
{
    [Key]
    public int AccountId { get; set; }

    [Display(Name = "Tên hiển thị"), StringLength(80, ErrorMessage = "Tên hiển thị tối đa 80 ký tự.")]
    public string? DisplayName { get; set; }

    [Display(Name = "Email liên hệ"), EmailAddress(ErrorMessage = "Địa chỉ email chưa hợp lệ."), StringLength(254)]
    public string? ContactEmail { get; set; }

    [Display(Name = "Số điện thoại"), Phone(ErrorMessage = "Số điện thoại chưa hợp lệ."), StringLength(25)]
    public string? Phone { get; set; }
}
