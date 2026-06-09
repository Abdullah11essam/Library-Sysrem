using Library_System.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Library_System.Controllers
{
    public class BooksController : Controller
    {
        private readonly LibraryDbContext _context;

        public BooksController(LibraryDbContext context)
        {
            _context = context;
        }

        // Browse books with optional category, search query, and sorting options
        public async Task<IActionResult> Index(string? category, string? search, string? sort, string? promotion)
        {
            var booksQuery = _context.Books
                .Include(b => b.Author)
                .Include(b => b.Category)
                .AsQueryable();

            // Filter by category slug
            if (!string.IsNullOrEmpty(category))
            {
                booksQuery = booksQuery.Where(b => b.Category!.Slug == category);
                ViewBag.SelectedCategory = category;
            }

            // Search query
            if (!string.IsNullOrEmpty(search))
            {
                var searchLower = search.ToLower();
                booksQuery = booksQuery.Where(b => 
                    b.Title.ToLower().Contains(searchLower) || 
                    b.Author!.Name.ToLower().Contains(searchLower) ||
                    b.Description.ToLower().Contains(searchLower));
                ViewBag.SearchQuery = search;
            }

            // Filter by promotion (books with discount)
            if (promotion == "discounts")
            {
                booksQuery = booksQuery.Where(b => b.DiscountPercentage > 0);
                ViewBag.OnlyDiscounts = true;
            }

            // Sorting
            booksQuery = sort switch
            {
                "price_asc" => booksQuery.OrderBy(b => b.Price * (1 - (b.DiscountPercentage / 100m))),
                "price_desc" => booksQuery.OrderByDescending(b => b.Price * (1 - (b.DiscountPercentage / 100m))),
                "title_asc" => booksQuery.OrderBy(b => b.Title),
                "newest" => booksQuery.OrderByDescending(b => b.CreatedAt),
                _ => booksQuery.OrderByDescending(b => b.Id) // default
            };
            ViewBag.CurrentSort = sort;

            var books = await booksQuery.ToListAsync();
            var categories = await _context.Categories.ToListAsync();

            ViewBag.Categories = categories;

            return View(books);
        }

        // Display book details
        public async Task<IActionResult> Details(int id)
        {
            var book = await _context.Books
                .Include(b => b.Author)
                .Include(b => b.Category)
                .FirstOrDefaultAsync(b => b.Id == id);

            if (book == null)
            {
                return NotFound();
            }

            // Load related books in same category
            var relatedBooks = await _context.Books
                .Include(b => b.Author)
                .Where(b => b.CategoryId == book.CategoryId && b.Id != book.Id)
                .Take(4)
                .ToListAsync();

            ViewBag.RelatedBooks = relatedBooks;

            return View(book);
        }

        // Newsletter Subscription (AJAX POST)
        [HttpPost]
        public async Task<IActionResult> Subscribe(string email)
        {
            if (string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
            {
                return Json(new { success = false, message = "Please enter a valid email address." });
            }

            var normalizedEmail = email.Trim().ToLower();

            // Check if already subscribed
            var exists = await _context.NewsletterSubscriptions
                .AnyAsync(s => s.Email == normalizedEmail);

            if (exists)
            {
                return Json(new { success = true, message = "You are already subscribed to our newsletter!" });
            }

            var subscription = new NewsletterSubscription
            {
                Email = normalizedEmail,
                SubscribedAt = DateTime.UtcNow
            };

            _context.NewsletterSubscriptions.Add(subscription);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Thank you for subscribing! Keep an eye on your inbox for promotions." });
        }
    }
}
