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

        // get /checout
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
                TempData["Error"] = "The cart is empty";
                return RedirectToAction("Index", "Cart");
            }

            ViewBag.Addresses = await _context.Addresses.Where(a => a.UserId == userIdInt).ToListAsync();
            ViewBag.DeliveryMethods = await _context.DeliveryMethods.ToListAsync();
            ViewBag.Subtotal = cartItems.Sum(c => (c.Product?.Price ?? 0) * c.Quantity);

            return View(cartItems);
        }

        // post checkout/CreateOrderAndPay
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
                return RedirectToAction("Index", "Cart");

            // validare metoda de livrare si stoc
            var deliveryMethod = await _context.DeliveryMethods.FindAsync(deliveryMethodId);
            if (deliveryMethod == null) return BadRequest("Invalid delivery method");

            foreach (var item in cartItems)
            {
                if (item.Product == null || item.Product.Stock < item.Quantity)
                {
                    TempData["Error"] = $"Insufficient stock for {item.Product?.Name}.";
                    return RedirectToAction("Index", "Cart");
                }
            }

            // validare si salvare adresa
            int finalAddressId;
            if (selectedAddressId.HasValue && selectedAddressId.Value > 0)
            {
                var existingAddr = await _context.Addresses
                    .FirstOrDefaultAsync(a => a.Id == selectedAddressId.Value && a.UserId == userIdInt);
                if (existingAddr == null) return BadRequest("Invalid address");
                finalAddressId = existingAddr.Id;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(newFullName) || string.IsNullOrWhiteSpace(newDetails) || string.IsNullOrWhiteSpace(newCity))
                {
                    TempData["Error"] = "Select an already existing address or complete with a new address";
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

            decimal subtotal = cartItems.Sum(c => c.Product!.Price * c.Quantity);
            decimal total = subtotal + deliveryMethod.Cost;

            // 3. creare comanda unpaid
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
            await _context.SaveChangesAsync();

            //  sesiune stripe
            static long ToBani(decimal amount) =>
                (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

            var domain = $"{Request.Scheme}://{Request.Host}";
            var lineItems = cartItems.Select(c => new SessionLineItemOptions
            {
                PriceData = new SessionLineItemPriceDataOptions
                {
                    UnitAmount = ToBani(c.Product!.Price),
                    Currency = "ron",
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = c.Product.Name
                    }
                },
                Quantity = c.Quantity
            }).ToList();

            if (deliveryMethod.Cost > 0)
            {
                lineItems.Add(new SessionLineItemOptions
                {
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        UnitAmount = ToBani(deliveryMethod.Cost),
                        Currency = "ron",
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = $"Livrare: {deliveryMethod.Name}"
                        }
                    },
                    Quantity = 1
                });
            }

            var options = new SessionCreateOptions
            {
                LineItems = lineItems,
                Mode = "payment",
                SuccessUrl = $"{domain}/Checkout/Success?orderId={order.Id}",
                CancelUrl = $"{domain}/Checkout/Cancel?orderId={order.Id}",
                Metadata = new Dictionary<string, string> { { "orderId", order.Id.ToString() } }
            };

            var service = new SessionService();
            Session session = await service.CreateAsync(options);

            order.StripeSessionId = session.Id;
            await _context.SaveChangesAsync();

            return Redirect(session.Url);
        }

        // get checkout/succes/orderid=
        public async Task<IActionResult> Success(int orderId)
        {
            var userIdInt = GetUserIdInt();
            var order = await _context.Orders
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Product)
                .Include(o => o.DeliveryMethod)
                .Include(o => o.Address)
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userIdInt);

            if (order == null) return NotFound();

            // verificare directa la stripe in caz ca weebhookul nu a ajuns
            if (order.PaymentStatus != "Paid" && !string.IsNullOrEmpty(order.StripeSessionId))
            {
                var session = await new SessionService().GetAsync(order.StripeSessionId);

                if (session.PaymentStatus == "paid")
                {
                    using var transaction = await _context.Database.BeginTransactionAsync();

                    bool enoughStock = order.OrderItems.All(i =>
                        i.Product != null && i.Product.Stock >= i.Quantity);

                    if (enoughStock)
                    {
                        foreach (var item in order.OrderItems)
                            item.Product!.Stock -= item.Quantity;
                        order.OrderStatus = "Paid";
                    }
                    else
                    {
                        order.OrderStatus = "StockIssue";
                    }

                    order.PaymentStatus = "Paid";

                    var userIdStr = GetUserIdString();
                    _context.Cart_Items.RemoveRange(
                        _context.Cart_Items.Where(c => c.UserId == userIdStr));

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
            }

            return View(order);
        }

        // get checkout/cancel/orderid=
        public async Task<IActionResult> Cancel(int orderId)
        {
            var userIdInt = GetUserIdInt();
            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userIdInt);

            if (order == null) return NotFound();
            if (order.PaymentStatus != "Paid")
            {
                order.OrderStatus = "Cancelled";
                await _context.SaveChangesAsync();
            }
            return View(order);
        }
    }
}