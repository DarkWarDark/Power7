using System.ComponentModel.DataAnnotations;

namespace Power7.Models
{
    public class DeliveryMethod
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [Range(0, 500)]
        public decimal Cost { get; set; }
    }
}