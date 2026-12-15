using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;
using Power7.Services;
using Stripe;
using Stripe.Checkout;

namespace Power7.Controllers
{
    [Route("api/webhook/stripe")]
    [ApiController]
    public class StripeWebhookController : ControllerBase
    {
        private readonly Power7Context _context;
        private readonly IConfiguration _config;
        private readonly EmailService _emailService;

        public StripeWebhookController(Power7Context context, IConfiguration config, EmailService emailService)
        {
            _context = context;
            _config = config;
            _emailService = emailService;
        }

        [HttpPost]
        public async Task<IActionResult> Index()
        {
            var json = await new StreamReader(HttpContext.Request.Body).ReadToEndAsync();
            var webhookSecret = _config["Stripe:WebhookSecret"];

            try
            {
                var stripeEvent = EventUtility.ConstructEvent(
                    json,
                    Request.Headers["Stripe-Signature"],
                    webhookSecret
                );

                if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted)
                {
                    var session = stripeEvent.Data.Object as Session;
                    if (session != null && session.Metadata.TryGetValue("orderId", out var orderIdStr) && int.TryParse(orderIdStr, out int orderId))
                    {
                        using var transaction = await _context.Database.BeginTransactionAsync();

                        var order = await _context.Orders
                            .Include(o => o.OrderItems)
                            .Include(o => o.User)
                            .FirstOrDefaultAsync(o => o.Id == orderId);

                        if (order != null && order.PaymentStatus != "Paid")
                        {
                            foreach (var item in order.OrderItems)
                            {
                                var product = await _context.Products.FindAsync(item.ProductId);
                                if (product == null || product.Stock < item.Quantity)
                                {
                                    await transaction.RollbackAsync();
                                    return BadRequest("Insufficient stock during webhook confirmation");
                                }

                                product.Stock -= item.Quantity;
                            }

                            order.PaymentStatus = "Paid";
                            order.OrderStatus = "Paid";

                            await _context.SaveChangesAsync();
                            await transaction.CommitAsync();

                            if (order.User != null)
                            {
                                await _emailService.SendOrderConfirmationAsync(order.User.Email, order.Id, order.TotalPrice);
                            }
                        }
                    }
                }

                return Ok();
            }
            catch (StripeException)
            {
                return BadRequest();
            }
        }
    }
}