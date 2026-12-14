using System.ComponentModel.DataAnnotations;

namespace Power7.Models
{
    public class Address
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required(ErrorMessage = "The complete name is mandatory")]
        [StringLength(150)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "The address is mandatory")]
        [StringLength(300)]
        public string Details { get; set; } = string.Empty;

        [Required(ErrorMessage = "The city is mandatory")]
        [StringLength(100)]
        public string City { get; set; } = string.Empty;
    }
}