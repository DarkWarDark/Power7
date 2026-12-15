using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Power7.Models;
using System.Security.Claims;

namespace Power7.Controllers
{
    [Authorize]
    public class OrdersController : Controller
    {
        private readonly Power7Context _context;

        public OrdersController(Power7Context context)
        {
            _context = context;
        }

        // get orders
        public async Task<IActionResult> Index()
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var orders = await _context.Orders
                .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.Product)
                .Include(o => o.DeliveryMethod)
                .Include(o => o.Address)
                .Where(o => o.UserId == userId)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            return View(orders);
        }
    }
}