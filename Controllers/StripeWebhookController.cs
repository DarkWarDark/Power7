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

                var session = stripeEvent.Data.Object as Session;
                if (session == null ||
                    session.Metadata == null ||
                    !session.Metadata.TryGetValue("orderId", out var orderIdStr) ||
                    !int.TryParse(orderIdStr, out int orderId))
                {
                    return Ok();
                }

                if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted && session.PaymentStatus == "paid")
                {
                    using var transaction = await _context.Database.BeginTransactionAsync();

                    var order = await _context.Orders
                        .Include(o => o.OrderItems)
                        .Include(o => o.User)
                        .FirstOrDefaultAsync(o => o.Id == orderId);

                    // Idempotency: procesăm o singură dată
                    if (order != null && order.PaymentStatus != "Paid")
                    {
                        bool allDecremented = true;

                        foreach (var item in order.OrderItems)
                        {
                            int rowsAffected = await _context.Database.ExecuteSqlInterpolatedAsync(
                                $"UPDATE Products SET Stock = Stock - {item.Quantity} WHERE Id = {item.ProductId} AND Stock >= {item.Quantity}");

                            if (rowsAffected == 0)
                            {
                                allDecremented = false;
                                break;
                            }
                        }

                        if (!allDecremented)
                        {
                            await transaction.RollbackAsync();

                            // Clientul a plătit, dar ultima bucată a fost cumpărată între timp: marcăm pentru refund
                            var freshOrder = await _context.Orders.FirstAsync(o => o.Id == orderId);
                            freshOrder.PaymentStatus = "Paid";
                            freshOrder.OrderStatus = "StockIssue";
                            await _context.SaveChangesAsync();
                            return Ok();
                        }

                        order.OrderStatus = "Paid";
                        order.PaymentStatus = "Paid";

                        // Golim coșul clientului acum că plata a reușit
                        var userIdStr = order.UserId.ToString();
                        var cart = _context.Cart_Items.Where(c => c.UserId == userIdStr);
                        _context.Cart_Items.RemoveRange(cart);

                        await _context.SaveChangesAsync();
                        await transaction.CommitAsync();

                        // Trimitem emailul de confirmare prin Mailtrap (B6)
                        if (order.User != null)
                        {
                            await _emailService.SendOrderConfirmationAsync(order.User.Email, order.Id, order.TotalPrice);
                        }
                    }
                }
                else if (stripeEvent.Type == EventTypes.CheckoutSessionExpired)
                {
                    var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
                    if (order != null && order.PaymentStatus != "Paid")
                    {
                        order.OrderStatus = "Cancelled";
                        await _context.SaveChangesAsync();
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