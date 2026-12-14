using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;
using System.Security.Claims;

namespace Power7.Controllers
{
    [Authorize]
    public class CartController : Controller
    {
        private readonly Power7Context _context;

        public CartController(Power7Context context)
        {
            _context = context;
        }

        private string GetCurrentUserId()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        }

        // GET: /Cart
        public async Task<IActionResult> Index()
        {
            var userId = GetCurrentUserId();

            var cartItems = await _context.Cart_Items
                .Include(c => c.Product)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            decimal total = cartItems.Sum(item => (item.Product?.Price ?? 0) * item.Quantity);
            ViewBag.CartTotal = total;

            return View(cartItems);
        }

        // POST: /Cart/Add
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int productId, int quantity = 1)
        {
            if (quantity < 1)
            {
                TempData["Error"] = "Cantitatea trebuie să fie cel puțin 1.";
                return RedirectToAction("Index", "Catalog");
            }

            var product = await _context.Products.FindAsync(productId);
            if (product == null)
            {
                return NotFound();
            }

            var userId = GetCurrentUserId();
            var existingItem = await _context.Cart_Items
                .FirstOrDefaultAsync(c => c.UserId == userId && c.ProductId == productId);

            int newQuantity = (existingItem?.Quantity ?? 0) + quantity;

            if (newQuantity > product.Stock)
            {
                TempData["Error"] = $"Stoc insuficient pentru {product.Name}. Disponibil: {product.Stock} buc.";
                return RedirectToAction("Index", "Catalog");
            }

            if (existingItem != null)
            {
                existingItem.Quantity = newQuantity;
            }
            else
            {
                _context.Cart_Items.Add(new Cart_Item
                {
                    UserId = userId,
                    ProductId = productId,
                    Quantity = quantity
                });
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = $"{product.Name} a fost adăugat în coș.";
            return RedirectToAction("Index");
        }

        // POST: /Cart/UpdateQuantity
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateQuantity(int cartItemId, int quantity)
        {
            var userId = GetCurrentUserId();
            var item = await _context.Cart_Items
                .Include(c => c.Product)
                .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);

            if (item == null) return NotFound();

            if (quantity <= 0)
            {
                _context.Cart_Items.Remove(item);
            }
            else if (item.Product != null && quantity > item.Product.Stock)
            {
                TempData["Error"] = $"Nu poți comanda {quantity} buc. din {item.Product.Name}. Stoc maxim: {item.Product.Stock}.";
                return RedirectToAction("Index");
            }
            else
            {
                item.Quantity = quantity;
            }

            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        // POST: /Cart/Remove
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(int cartItemId)
        {
            var userId = GetCurrentUserId();
            var item = await _context.Cart_Items
                .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);

            if (item != null)
            {
                _context.Cart_Items.Remove(item);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("Index");
        }
    }
}