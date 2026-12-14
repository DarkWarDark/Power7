using System.ComponentModel.DataAnnotations;

namespace Power7.Models
{
    public class Order
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required]
        public int AddressId { get; set; }
        public Address? Address { get; set; }

        [Required]
        public int DeliveryMethodId { get; set; }
        public DeliveryMethod? DeliveryMethod { get; set; }

        public DateTime OrderDate { get; set; } = DateTime.UtcNow;

        [Required]
        [Range(0, 100000)]
        public decimal TotalPrice { get; set; }

        [Required]
        [StringLength(50)]
        public string PaymentStatus { get; set; } = "Unpaid";

        [Required]
        [StringLength(50)]
        public string OrderStatus { get; set; } = "New";

        public string? StripeSessionId { get; set; }

        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
    }
}