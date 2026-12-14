using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;
using Stripe.Checkout;
using System.Security.Claims;

namespace Power7.Controllers
{
    [Authorize]
    public class CheckoutController : Controller
    {
        private readonly Power7Context _context;

        public CheckoutController(Power7Context context)
        {
            _context = context;
        }

        private int GetUserIdInt() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        private string GetUserIdString() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        // GET: /Checkout
        public async Task<IActionResult> Index()
        {
            var userIdInt = GetUserIdInt();
            var userIdStr = GetUserIdString();

            var cartItems = await _context.Cart_Items
                .Include(c => c.Product)
                .Where(c => c.UserId == userIdStr)
                .ToListAsync();

            if (!cartItems.Any())
            {
                TempData["Error"] = "Coșul este gol.";
                return RedirectToAction("Index", "Cart");
            }

            ViewBag.Addresses = await _context.Addresses.Where(a => a.UserId == userIdInt).ToListAsync();
            ViewBag.DeliveryMethods = await _context.DeliveryMethods.ToListAsync();
            ViewBag.Subtotal = cartItems.Sum(c => (c.Product?.Price ?? 0) * c.Quantity);

            return View(cartItems);
        }

        // POST: /Checkout/CreateOrderAndPay
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateOrderAndPay(
            int? selectedAddressId,
            string? newFullName,
            string? newDetails,
            string? newCity,
            int deliveryMethodId)
        {
            var userIdInt = GetUserIdInt();
            var userIdStr = GetUserIdString();

            var cartItems = await _context.Cart_Items
                .Include(c => c.Product)
                .Where(c => c.UserId == userIdStr)
                .ToListAsync();

            if (!cartItems.Any())
            {
                return RedirectToAction("Index", "Cart");
            }

            // 1. Validare / Salvare adresă (A4 + A5)
            int finalAddressId;
            if (selectedAddressId.HasValue && selectedAddressId.Value > 0)
            {
                var existingAddr = await _context.Addresses
                    .FirstOrDefaultAsync(a => a.Id == selectedAddressId.Value && a.UserId == userIdInt);
                if (existingAddr == null) return BadRequest("Adresă invalidă.");
                finalAddressId = existingAddr.Id;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(newFullName) || string.IsNullOrWhiteSpace(newDetails) || string.IsNullOrWhiteSpace(newCity))
                {
                    TempData["Error"] = "Selectează o adresă existentă sau completează o adresă nouă.";
                    return RedirectToAction(nameof(Index));
                }

                var newAddress = new Address
                {
                    UserId = userIdInt,
                    FullName = newFullName.Trim(),
                    Details = newDetails.Trim(),
                    City = newCity.Trim()
                };
                _context.Addresses.Add(newAddress);
                await _context.SaveChangesAsync();
                finalAddressId = newAddress.Id;
            }

            // 2. Validare metodă de livrare și stocuri pe server
            var deliveryMethod = await _context.DeliveryMethods.FindAsync(deliveryMethodId);
            if (deliveryMethod == null) return BadRequest("Metodă de livrare invalidă.");

            foreach (var item in cartItems)
            {
                if (item.Product == null || item.Product.Stock < item.Quantity)
                {
                    TempData["Error"] = $"Stoc insuficient pentru {item.Product?.Name}.";
                    return RedirectToAction("Index", "Cart");
                }
            }

            decimal subtotal = cartItems.Sum(c => c.Product!.Price * c.Quantity);
            decimal total = subtotal + deliveryMethod.Cost;

            // 3. Creare comandă Unpaid (A6: devine Paid DOAR din webhook!)
            var order = new Order
            {
                UserId = userIdInt,
                AddressId = finalAddressId,
                DeliveryMethodId = deliveryMethod.Id,
                OrderDate = DateTime.UtcNow,
                TotalPrice = total,
                PaymentStatus = "Unpaid",
                OrderStatus = "New",
                OrderItems = cartItems.Select(c => new OrderItem
                {
                    ProductId = c.ProductId,
                    Quantity = c.Quantity,
                    UnitPrice = c.Product!.Price
                }).ToList()
            };

            _context.Orders.Add(order);
            _context.Cart_Items.RemoveRange(cartItems);
            await _context.SaveChangesAsync();

            // 4. Creare sesiune Stripe Checkout
            var domain = $"{Request.Scheme}://{Request.Host}";
            var lineItems = order.OrderItems.Select(oi =>
            {
                var prod = cartItems.First(c => c.ProductId == oi.ProductId).Product!;
                return new SessionLineItemOptions
                {
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        UnitAmount = (long)(oi.UnitPrice * 100), // în bani (subdiviziuni RON)
                        Currency = "ron",
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = prod.Name
                        }
                    },
                    Quantity = oi.Quantity
                };
            }).ToList();

            // Adăugăm și costul de livrare ca linie separată în Stripe
            lineItems.Add(new SessionLineItemOptions
            {
                PriceData = new SessionLineItemPriceDataOptions
                {
                    UnitAmount = (long)(deliveryMethod.Cost * 100),
                    Currency = "ron",
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = $"Livrare: {deliveryMethod.Name}"
                    }
                },
                Quantity = 1
            });

            var options = new SessionCreateOptions
            {
                LineItems = lineItems,
                Mode = "payment",
                SuccessUrl = $"{domain}/Checkout/Success?orderId={order.Id}",
                CancelUrl = $"{domain}/Checkout/Cancel?orderId={order.Id}",
                Metadata = new Dictionary<string, string>
    {
        { "orderId", order.Id.ToString() }
    }
            };

            var service = new SessionService();
            Session session = await service.CreateAsync(options);

            order.StripeSessionId = session.Id;
            await _context.SaveChangesAsync();

            return Redirect(session.Url);
        }

        // GET: /Checkout/Success?orderId=5 (Doar afișează numărul comenzii; nu marchează Paid!)
        public async Task<IActionResult> Success(int orderId)
        {
            var userIdInt = GetUserIdInt();
            var order = await _context.Orders
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Product)
                .Include(o => o.DeliveryMethod)
                .Include(o => o.Address)
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userIdInt);

            if (order == null) return NotFound();
            return View(order);
        }

        // GET: /Checkout/Cancel?orderId=5
        public async Task<IActionResult> Cancel(int orderId)
        {
            var userIdInt = GetUserIdInt();
            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userIdInt);

            if (order == null) return NotFound();
            return View(order);
        }
    }
}