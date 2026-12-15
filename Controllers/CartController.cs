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

        // get /cart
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

        // post cart/add
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int productId, int quantity = 1)
        {
            if (quantity < 1)
            {
                TempData["Error"] = "The quantity must be at least 1";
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
                TempData["Error"] = $"Insufficient stock for {product.Name}. Available: {product.Stock} pcs.";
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
            TempData["Success"] = $"{product.Name} the product was added in the cart";
            return RedirectToAction("Index");
        }

        // post cart/updatequantity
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
                TempData["Error"] = $"You can't add {quantity} pcs. from {item.Product.Name}. Max stock: {item.Product.Stock}.";
                return RedirectToAction("Index");
            }
            else
            {
                item.Quantity = quantity;
            }

            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        // post cart/remove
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