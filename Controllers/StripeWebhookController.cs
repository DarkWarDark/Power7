using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;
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

        public StripeWebhookController(Power7Context context, IConfiguration config)
        {
            _context = context;
            _config = config;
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
                        .FirstOrDefaultAsync(o => o.Id == orderId);

                    // Idempotency: only process once
                    if (order != null && order.PaymentStatus != "Paid")
                    {
                        var productIds = order.OrderItems.Select(i => i.ProductId).ToList();
                        var products = await _context.Products
                            .Where(p => productIds.Contains(p.Id))
                            .ToListAsync();

                        bool enoughStock = order.OrderItems.All(i =>
                            products.FirstOrDefault(p => p.Id == i.ProductId)?.Stock >= i.Quantity);

                        if (enoughStock)
                        {
                            foreach (var item in order.OrderItems)
                                products.First(p => p.Id == item.ProductId).Stock -= item.Quantity;

                            order.OrderStatus = "Paid";
                        }
                        else
                        {
                            // Customer already paid but stock ran out: flag for manual refund
                            order.OrderStatus = "StockIssue";
                        }

                        order.PaymentStatus = "Paid";

                        // Clear the customer's cart now that payment succeeded
                        var userIdStr = order.UserId.ToString();
                        var cart = _context.Cart_Items.Where(c => c.UserId == userIdStr);
                        _context.Cart_Items.RemoveRange(cart);

                        await _context.SaveChangesAsync();
                        await transaction.CommitAsync();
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