using Library_System.Models;
using Library_System.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Library_System.Controllers
{
    [Authorize] // Require login for all cart and checkout actions
    public class CartController : Controller
    {
        private readonly LibraryDbContext _context;
        private readonly EmailService _emailService;

        public CartController(LibraryDbContext context, EmailService emailService)
        {
            _context = context;
            _emailService = emailService;
        }

        // View Cart
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            int userId = GetCurrentUserId();
            var cartItems = await _context.CartItems
                .Include(c => c.Book)
                .ThenInclude(b => b!.Author)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            return View(cartItems);
        }

        // Add Book to Cart
        [HttpPost]
        public async Task<IActionResult> AddToCart(int bookId, int quantity = 1)
        {
            int userId = GetCurrentUserId();
            var book = await _context.Books.FindAsync(bookId);
            if (book == null)
            {
                return NotFound();
            }

            if (book.Stock < quantity)
            {
                return Json(new { success = false, message = $"Only {book.Stock} units left in stock." });
            }

            var cartItem = await _context.CartItems
                .FirstOrDefaultAsync(c => c.UserId == userId && c.BookId == bookId);

            if (cartItem != null)
            {
                if (book.Stock < cartItem.Quantity + quantity)
                {
                    return Json(new { success = false, message = $"Cannot add more. Only {book.Stock} units available in stock." });
                }
                cartItem.Quantity += quantity;
            }
            else
            {
                cartItem = new CartItem
                {
                    UserId = userId,
                    BookId = bookId,
                    Quantity = quantity
                };
                _context.CartItems.Add(cartItem);
            }

            await _context.SaveChangesAsync();
            return Json(new { success = true, message = $"\"{book.Title}\" added to cart!" });
        }

        // Update Cart Item Quantity
        [HttpPost]
        public async Task<IActionResult> UpdateQuantity(int cartItemId, int quantity)
        {
            if (quantity <= 0)
            {
                return await RemoveItem(cartItemId);
            }

            var cartItem = await _context.CartItems
                .Include(c => c.Book)
                .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == GetCurrentUserId());

            if (cartItem == null)
            {
                return NotFound();
            }

            if (cartItem.Book!.Stock < quantity)
            {
                return Json(new { success = false, message = $"Only {cartItem.Book.Stock} units left in stock." });
            }

            cartItem.Quantity = quantity;
            await _context.SaveChangesAsync();

            // Calculate new totals
            var cartItems = await _context.CartItems.Include(c => c.Book).Where(c => c.UserId == GetCurrentUserId()).ToListAsync();
            decimal subtotal = cartItems.Sum(c => c.Book!.Price * c.Quantity);
            decimal total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
            decimal discount = subtotal - total;

            return Json(new { 
                success = true, 
                itemSubtotal = (cartItem.Book.DiscountedPrice * cartItem.Quantity).ToString("F2"),
                subtotal = subtotal.ToString("F2"),
                discount = discount.ToString("F2"),
                total = total.ToString("F2")
            });
        }

        // Remove Cart Item
        [HttpPost]
        public async Task<IActionResult> RemoveItem(int cartItemId)
        {
            var cartItem = await _context.CartItems
                .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == GetCurrentUserId());

            if (cartItem == null)
            {
                return NotFound();
            }

            _context.CartItems.Remove(cartItem);
            await _context.SaveChangesAsync();

            // Calculate new totals
            var cartItems = await _context.CartItems.Include(c => c.Book).Where(c => c.UserId == GetCurrentUserId()).ToListAsync();
            decimal subtotal = cartItems.Sum(c => c.Book!.Price * c.Quantity);
            decimal total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
            decimal discount = subtotal - total;

            return Json(new { 
                success = true, 
                message = "Item removed.",
                subtotal = subtotal.ToString("F2"),
                discount = discount.ToString("F2"),
                total = total.ToString("F2"),
                cartEmpty = !cartItems.Any()
            });
        }

        // Checkout Page
        [HttpGet]
        public async Task<IActionResult> Checkout()
        {
            int userId = GetCurrentUserId();
            var cartItems = await _context.CartItems
                .Include(c => c.Book)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            if (!cartItems.Any())
            {
                return RedirectToAction("Index");
            }

            ViewBag.CartItems = cartItems;
            ViewBag.Total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);

            return View();
        }

        // Process checkout and simulated payment gateway
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessCheckout(string shippingAddress, string cardHolderName, string cardNumber, string expiryDate, string cvv)
        {
            int userId = GetCurrentUserId();
            var cartItems = await _context.CartItems
                .Include(c => c.Book)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            if (!cartItems.Any())
            {
                ModelState.AddModelError(string.Empty, "Your cart is empty.");
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(shippingAddress))
            {
                ModelState.AddModelError(string.Empty, "Shipping Address is required.");
                ViewBag.CartItems = cartItems;
                ViewBag.Total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
                return View("Checkout");
            }

            // Simple Card Validation Simulation
            var cleanCardNumber = cardNumber.Replace(" ", "").Replace("-", "");
            if (cleanCardNumber.Length < 15 || cleanCardNumber.Length > 16)
            {
                ModelState.AddModelError(string.Empty, "Invalid Credit Card number format. Must be 15-16 digits.");
                ViewBag.CartItems = cartItems;
                ViewBag.Total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
                return View("Checkout");
            }

            // Deduct book stock and verify availability
            foreach (var item in cartItems)
            {
                if (item.Book!.Stock < item.Quantity)
                {
                    ModelState.AddModelError(string.Empty, $"Sorry, '{item.Book.Title}' does not have enough stock available ({item.Book.Stock} units remaining).");
                    ViewBag.CartItems = cartItems;
                    ViewBag.Total = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
                    return View("Checkout");
                }
            }

            // Deduct stock
            foreach (var item in cartItems)
            {
                item.Book!.Stock -= item.Quantity;
            }

            decimal totalAmount = cartItems.Sum(c => c.Book!.DiscountedPrice * c.Quantity);
            string transactionId = "TXN-" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper();

            // Create Order
            var order = new Order
            {
                UserId = userId,
                OrderDate = DateTime.UtcNow,
                TotalAmount = totalAmount,
                Status = "Pending", // Admin workflow is: Pending -> Approved -> Shipped -> Delivered
                ShippingAddress = shippingAddress,
                PaymentStatus = "Completed", // Payment succeeded simulation
                TransactionId = transactionId
            };

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            // Create Order Items
            foreach (var item in cartItems)
            {
                var orderItem = new OrderItem
                {
                    OrderId = order.Id,
                    BookId = item.BookId,
                    Price = item.Book!.DiscountedPrice,
                    Quantity = item.Quantity
                };
                _context.OrderItems.Add(orderItem);
            }

            // Clear Cart
            _context.CartItems.RemoveRange(cartItems);
            await _context.SaveChangesAsync();

            // Send Email Notification (Simulated)
            var user = await _context.Users.FindAsync(userId);
            if (user != null)
            {
                string subject = $"Order Confirmation - #{order.Id}";
                string body = $"Hi {user.Username},\n\n" +
                              $"Thank you for your purchase! We have received your order #{order.Id}.\n\n" +
                              $"**Transaction Details**:\n" +
                              $"- Transaction ID: {transactionId}\n" +
                              $"- Total Paid: ${totalAmount:F2}\n" +
                              $"- Delivery Address: {shippingAddress}\n\n" +
                              $"We will notify you when your order status updates to Shipped. You can track this order in your chatbot helper or order dashboard!\n\n" +
                              $"Happy reading,\nLibrary E-Commerce Team";

                await _emailService.SendEmailAsync(user.Id, user.Email, subject, body);
            }

            return RedirectToAction("Confirmation", new { id = order.Id });
        }

        // Order confirmation
        [HttpGet]
        public async Task<IActionResult> Confirmation(int id)
        {
            var order = await _context.Orders
                .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Book)
                .FirstOrDefaultAsync(o => o.Id == id && o.UserId == GetCurrentUserId());

            if (order == null)
            {
                return NotFound();
            }

            return View(order);
        }

        // Orders list for user
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            var orders = await _context.Orders
                .Where(o => o.UserId == GetCurrentUserId())
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            return View(orders);
        }

        private int GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int id))
            {
                return id;
            }
            throw new InvalidOperationException("User is not authenticated.");
        }
    }
}
