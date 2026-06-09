using Library_System.Models;
using Library_System.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library_System.Controllers
{
    [Authorize(Roles = "Admin")] // Restrict entire controller to Admin
    public class AdminController : Controller
    {
        private readonly LibraryDbContext _context;
        private readonly EmailService _emailService;

        public AdminController(LibraryDbContext context, EmailService emailService)
        {
            _context = context;
            _emailService = emailService;
        }

        // Admin Dashboard
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            var totalSales = await _context.Orders.Where(o => o.PaymentStatus == "Completed").SumAsync(o => o.TotalAmount);
            var totalOrders = await _context.Orders.CountAsync();
            var totalBooks = await _context.Books.CountAsync();
            var activeEvents = await _context.Events.CountAsync(e => e.IsActive && e.StartDate <= DateTime.UtcNow && e.EndDate >= DateTime.UtcNow);

            var recentOrders = await _context.Orders
                .Include(o => o.User)
                .OrderByDescending(o => o.OrderDate)
                .Take(5)
                .ToListAsync();

            ViewBag.TotalSales = totalSales;
            ViewBag.TotalOrders = totalOrders;
            ViewBag.TotalBooks = totalBooks;
            ViewBag.ActiveEvents = activeEvents;

            return View(recentOrders);
        }

        // Export sales report to Excel/CSV
        [HttpGet]
        public async Task<IActionResult> ExportSales()
        {
            var orders = await _context.Orders
                .Include(o => o.User)
                .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Book)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            var csvBuilder = new StringBuilder();
            
            // Add header
            csvBuilder.AppendLine("Order ID,Date,Customer,Shipping Address,Transaction ID,Payment Status,Workflow Status,Total Amount,Books Purchased");

            foreach (var o in orders)
            {
                var booksStr = string.Join(" | ", o.OrderItems.Select(oi => $"{oi.Book?.Title} (Qty {oi.Quantity})"));
                
                // Escape values for CSV safety
                var shippingAddressEscaped = $"\"{o.ShippingAddress.Replace("\"", "\"\"")}\"";
                var booksStrEscaped = $"\"{booksStr.Replace("\"", "\"\"")}\"";
                
                csvBuilder.AppendLine($"{o.Id},{o.OrderDate:yyyy-MM-dd HH:mm},{o.User?.Username},{shippingAddressEscaped},{o.TransactionId},{o.PaymentStatus},{o.Status},{o.TotalAmount:F2},{booksStrEscaped}");
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csvBuilder.ToString())).ToArray();
            return File(bytes, "text/csv; charset=utf-8", $"sales_report_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        }

        #region Order Management Workflow

        // Order list
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            var orders = await _context.Orders
                .Include(o => o.User)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();
            return View(orders);
        }

        // Update workflow status
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string status)
        {
            var order = await _context.Orders
                .Include(o => o.User)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
            {
                return NotFound();
            }

            string oldStatus = order.Status;
            order.Status = status;
            await _context.SaveChangesAsync();

            // Send notification to the user about status changes (e.g. Shipped, Delivered)
            if (order.User != null && oldStatus != status)
            {
                string subject = $"Order #{order.Id} Status Update: {status}";
                string body = $"Hi {order.User.Username},\n\n" +
                              $"The status of your order #{order.Id} has been updated to: **{status}**.\n\n" +
                              $"**Details**:\n" +
                              $"- Shipping Address: {order.ShippingAddress}\n" +
                              $"- Transaction ID: {order.TransactionId}\n" +
                              $"- Order Total: ${order.TotalAmount:F2}\n\n" +
                              $"You can view and track your orders anytime on your dashboard or ask our virtual AI assistant.\n\n" +
                              $"Thank you for shopping with us!\nLibrary Team";

                await _emailService.SendEmailAsync(order.UserId, order.User.Email, subject, body);
            }

            TempData["SuccessMessage"] = $"Order #{orderId} status updated to {status}. Notification email sent to {order.User?.Email}.";
            return RedirectToAction("Orders");
        }

        #endregion

        #region Books Management CRUD

        [HttpGet]
        public async Task<IActionResult> Books()
        {
            var books = await _context.Books
                .Include(b => b.Author)
                .Include(b => b.Category)
                .OrderByDescending(b => b.Id)
                .ToListAsync();
            return View(books);
        }

        [HttpGet]
        public async Task<IActionResult> CreateBook()
        {
            ViewBag.Authors = new SelectList(await _context.Authors.ToListAsync(), "Id", "Name");
            ViewBag.Categories = new SelectList(await _context.Categories.ToListAsync(), "Id", "Name");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateBook(Book book)
        {
            if (ModelState.IsValid)
            {
                book.CreatedAt = DateTime.UtcNow;
                _context.Books.Add(book);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Book \"{book.Title}\" created successfully.";
                return RedirectToAction("Books");
            }
            ViewBag.Authors = new SelectList(await _context.Authors.ToListAsync(), "Id", "Name");
            ViewBag.Categories = new SelectList(await _context.Categories.ToListAsync(), "Id", "Name");
            return View(book);
        }

        [HttpGet]
        public async Task<IActionResult> EditBook(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book == null)
            {
                return NotFound();
            }
            ViewBag.Authors = new SelectList(await _context.Authors.ToListAsync(), "Id", "Name", book.AuthorId);
            ViewBag.Categories = new SelectList(await _context.Categories.ToListAsync(), "Id", "Name", book.CategoryId);
            return View(book);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditBook(Book book)
        {
            if (ModelState.IsValid)
            {
                _context.Entry(book).State = EntityState.Modified;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Book \"{book.Title}\" updated successfully.";
                return RedirectToAction("Books");
            }
            ViewBag.Authors = new SelectList(await _context.Authors.ToListAsync(), "Id", "Name", book.AuthorId);
            ViewBag.Categories = new SelectList(await _context.Categories.ToListAsync(), "Id", "Name", book.CategoryId);
            return View(book);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteBook(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book != null)
            {
                _context.Books.Remove(book);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Book deleted successfully.";
            }
            return RedirectToAction("Books");
        }

        #endregion

        #region Authors Management CRUD

        [HttpGet]
        public async Task<IActionResult> Authors()
        {
            var authors = await _context.Authors.ToListAsync();
            return View(authors);
        }

        [HttpGet]
        public IActionResult CreateAuthor()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAuthor(Author author)
        {
            if (ModelState.IsValid)
            {
                _context.Authors.Add(author);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Author \"{author.Name}\" created successfully.";
                return RedirectToAction("Authors");
            }
            return View(author);
        }

        [HttpGet]
        public async Task<IActionResult> EditAuthor(int id)
        {
            var author = await _context.Authors.FindAsync(id);
            if (author == null)
            {
                return NotFound();
            }
            return View(author);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditAuthor(Author author)
        {
            if (ModelState.IsValid)
            {
                _context.Entry(author).State = EntityState.Modified;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Author \"{author.Name}\" updated successfully.";
                return RedirectToAction("Authors");
            }
            return View(author);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAuthor(int id)
        {
            var author = await _context.Authors.FindAsync(id);
            if (author != null)
            {
                _context.Authors.Remove(author);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Author deleted successfully.";
            }
            return RedirectToAction("Authors");
        }

        #endregion

        #region Categories Management CRUD

        [HttpGet]
        public async Task<IActionResult> Categories()
        {
            var categories = await _context.Categories.ToListAsync();
            return View(categories);
        }

        [HttpGet]
        public IActionResult CreateCategory()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCategory(Category category)
        {
            if (ModelState.IsValid)
            {
                if (string.IsNullOrWhiteSpace(category.Slug))
                {
                    category.Slug = category.Name.ToLower().Replace(" ", "-");
                }
                _context.Categories.Add(category);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Category \"{category.Name}\" created successfully.";
                return RedirectToAction("Categories");
            }
            return View(category);
        }

        [HttpGet]
        public async Task<IActionResult> EditCategory(int id)
        {
            var category = await _context.Categories.FindAsync(id);
            if (category == null)
            {
                return NotFound();
            }
            return View(category);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCategory(Category category)
        {
            if (ModelState.IsValid)
            {
                if (string.IsNullOrWhiteSpace(category.Slug))
                {
                    category.Slug = category.Name.ToLower().Replace(" ", "-");
                }
                _context.Entry(category).State = EntityState.Modified;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Category \"{category.Name}\" updated successfully.";
                return RedirectToAction("Categories");
            }
            return View(category);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var category = await _context.Categories.FindAsync(id);
            if (category != null)
            {
                _context.Categories.Remove(category);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Category deleted successfully.";
            }
            return RedirectToAction("Categories");
        }

        #endregion

        #region Events and Promotions System

        [HttpGet]
        public async Task<IActionResult> Events()
        {
            var events = await _context.Events.OrderByDescending(e => e.Id).ToListAsync();
            return View(events);
        }

        [HttpGet]
        public IActionResult CreateEvent()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateEvent(Event ev)
        {
            if (ModelState.IsValid)
            {
                _context.Events.Add(ev);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Promotion \"{ev.Title}\" created successfully.";
                return RedirectToAction("Events");
            }
            return View(ev);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TriggerEventEmail(int id)
        {
            var ev = await _context.Events.FindAsync(id);
            if (ev == null)
            {
                return NotFound();
            }

            string subject = $"🔔 Promotion Announcement: {ev.Title}";
            string body = $"Greetings Book Lovers!\n\n" +
                          $"We are thrilled to announce a new sales event: **{ev.Title}**!\n\n" +
                          $"**Details**:\n" +
                          $"- {ev.Description}\n" +
                          $"- Promotion Discount: **{ev.DiscountPercentage}% Off** on eligible books!\n" +
                          $"- Duration: From {ev.StartDate:MMMM dd} to {ev.EndDate:MMMM dd, yyyy}\n\n" +
                          $"Head over to our library website, log in, browse, and fill your cart today!\n\n" +
                          $"Happy shopping,\nLibrary Sales Team";

            int sentCount = await _emailService.SendBroadcastAnnouncementAsync(subject, body);
            TempData["SuccessMessage"] = $"Broadcast email for \"{ev.Title}\" sent successfully to {sentCount} recipients.";
            return RedirectToAction("Events");
        }

        #endregion

        #region Email Marketing System

        [HttpGet]
        public IActionResult EmailMarketing()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendMarketingCampaign(string subject, string body)
        {
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(body))
            {
                ModelState.AddModelError(string.Empty, "Subject and Body are required.");
                return View("EmailMarketing");
            }

            int sentCount = await _emailService.SendBroadcastAnnouncementAsync(subject, body);
            TempData["SuccessMessage"] = $"Marketing campaign broadcasted successfully to {sentCount} users.";
            return RedirectToAction("EmailLogs");
        }

        [HttpGet]
        public async Task<IActionResult> EmailLogs()
        {
            var logs = await _emailService.GetAllEmailLogsAsync();
            return View(logs);
        }

        #endregion
    }
}
