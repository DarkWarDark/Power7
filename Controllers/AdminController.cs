using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;

namespace Power7.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly Power7Context _context;
        private readonly IWebHostEnvironment _env;

        public AdminController(Power7Context context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        // GET: /Admin/Products
        public async Task<IActionResult> Products()
        {
            var products = await _context.Products
                .Include(p => p.Category)
                .OrderByDescending(p => p.Id)
                .ToListAsync();
            return View(products);
        }

        // GET: /Admin/CreateProduct
        public async Task<IActionResult> CreateProduct()
        {
            ViewBag.Categories = await _context.Categories.ToListAsync();
            return View();
        }

        // POST: /Admin/CreateProduct
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateProduct(Product product, IFormFile? imageFile)
        {
            ModelState.Remove("Category");
            ModelState.Remove("Image_url");

            if (!ModelState.IsValid)
            {
                ViewBag.Categories = await _context.Categories.ToListAsync();
                return View(product);
            }

            product.Image_url = await SaveImageAsync(imageFile) ?? "/images/placeholder.jpg";

            _context.Products.Add(product);
            await _context.SaveChangesAsync();
            TempData["Success"] = "The product was added successfully.";
            return RedirectToAction(nameof(Products));
        }

        // GET: /Admin/EditProduct/5
        public async Task<IActionResult> EditProduct(int id)
        {
            var product = await _context.Products.FindAsync(id);
            if (product == null) return NotFound();

            ViewBag.Categories = await _context.Categories.ToListAsync();
            return View(product);
        }

        // POST: /Admin/EditProduct/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProduct(int id, Product product, IFormFile? imageFile)
        {
            if (id != product.Id) return BadRequest();

            ModelState.Remove("Category");
            ModelState.Remove("Image_url");

            if (!ModelState.IsValid)
            {
                ViewBag.Categories = await _context.Categories.ToListAsync();
                return View(product);
            }

            var existing = await _context.Products.FindAsync(id);
            if (existing == null) return NotFound();

            existing.Name = product.Name;
            existing.Description = product.Description;
            existing.Price = product.Price;
            existing.Stock = product.Stock;
            existing.CategoryId = product.CategoryId;

            if (imageFile != null && imageFile.Length > 0)
            {
                existing.Image_url = await SaveImageAsync(imageFile) ?? existing.Image_url;
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = "The product was updated.";
            return RedirectToAction(nameof(Products));
        }

        // POST: /Admin/DeleteProduct
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var product = await _context.Products.FindAsync(id);
            if (product != null)
            {
                bool hasOrders = await _context.OrderItems.AnyAsync(oi => oi.ProductId == id);
                if (hasOrders)
                {
                    TempData["Error"] = $"Cannot delete '{product.Name}' because it appears in existing orders. Set stock to 0 instead.";
                    return RedirectToAction(nameof(Products));
                }

                _context.Products.Remove(product);
                await _context.SaveChangesAsync();
                TempData["Success"] = "The product was deleted.";
            }
            return RedirectToAction(nameof(Products));
        }

        // GET: /Admin/Categories
        public async Task<IActionResult> Categories()
        {
            return View(await _context.Categories.ToListAsync());
        }

        // POST: /Admin/CreateCategory
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCategory(string name)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                _context.Categories.Add(new Category { Name = name.Trim() });
                await _context.SaveChangesAsync();
                TempData["Success"] = "Category added.";
            }
            return RedirectToAction(nameof(Categories));
        }

        // POST: /Admin/DeleteCategory
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var category = await _context.Categories
                .Include(c => c.Products)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (category != null)
            {
                if (category.Products != null && category.Products.Any())
                {
                    TempData["Error"] = $"Cannot delete '{category.Name}' because it still has {category.Products.Count} products.";
                    return RedirectToAction(nameof(Categories));
                }

                _context.Categories.Remove(category);
                await _context.SaveChangesAsync();
                TempData["Success"] = "Category deleted.";
            }
            return RedirectToAction(nameof(Categories));
        }

        // GET: /Admin/Orders?status=Paid
        public async Task<IActionResult> Orders(string? status)
        {
            var query = _context.Orders
                .Include(o => o.User)
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Product)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(o => o.OrderStatus == status);
            }

            ViewBag.SelectedStatus = status;
            return View(await query.OrderByDescending(o => o.OrderDate).ToListAsync());
        }

        // POST: /Admin/UpdateOrderStatus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string newStatus)
        {
            var allowedStatuses = new[] { "New", "Paid", "Shipped", "Delivered", "Cancelled", "StockIssue" };
            if (!allowedStatuses.Contains(newStatus)) return BadRequest();

            var order = await _context.Orders
                .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Product)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null) return NotFound();

            if (order.OrderStatus == "Cancelled" && newStatus != "Cancelled")
            {
                TempData["Error"] = "A cancelled order cannot be reopened.";
                return RedirectToAction(nameof(Orders));
            }

            // Restaurare stoc dacă o comandă plătită este anulată
            if (newStatus == "Cancelled" && order.OrderStatus != "Cancelled" && order.OrderStatus != "StockIssue" && order.PaymentStatus == "Paid")
            {
                foreach (var item in order.OrderItems)
                {
                    if (item.Product != null)
                    {
                        item.Product.Stock += item.Quantity;
                    }
                }
            }

            order.OrderStatus = newStatus;
            await _context.SaveChangesAsync();

            TempData["Success"] = $"Order #{order.Id} status changed to {newStatus}.";
            return RedirectToAction(nameof(Orders));
        }

        private async Task<string?> SaveImageAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0) return null;

            var uploadsFolder = Path.Combine(_env.WebRootPath, "images");
            Directory.CreateDirectory(uploadsFolder);

            var uniqueFileName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
            var filePath = Path.Combine(uploadsFolder, uniqueFileName);

            using var stream = new FileStream(filePath, FileMode.Create);
            await file.CopyToAsync(stream);

            return $"/images/{uniqueFileName}";
        }
    }
}