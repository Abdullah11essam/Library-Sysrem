using Library_System.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Library_System.Services
{
    public class BookChatbotService
    {
        private readonly LibraryDbContext _context;

        public BookChatbotService(LibraryDbContext context)
        {
            _context = context;
        }

        public async Task<string> ProcessQueryAsync(string query, int? userId)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return "Hello! I am your Library AI Assistant. How can I help you today? You can ask me about books, authors, current promotions, or track your orders!";
            }

            string cleanQuery = query.ToLower().Trim();

            // 1. Greet User
            if (IsMatch(cleanQuery, @"\b(hi|hello|hey|greetings|good morning|good afternoon)\b"))
            {
                var greeting = "Hello! I'm your AI Librarian. Here are some things you can ask me:\n" +
                               "- **Find books**: \"Do you have books by Orwell?\" or \"Show me sci-tech books\"\n" +
                               "- **Discounts**: \"Are there any books on sale?\" or \"What are the current events?\"\n" +
                               "- **Order Status**: \"Where is my order?\" or \"Track order #1\"\n" +
                               "- **About us**: \"What categories do you have?\"";
                return greeting;
            }

            // 2. Track specific order
            var orderMatch = Regex.Match(cleanQuery, @"order\s*(?:number|id|#)?\s*(\d+)");
            if (orderMatch.Success)
            {
                int orderId = int.Parse(orderMatch.Groups[1].Value);
                var order = await _context.Orders
                    .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.Book)
                    .FirstOrDefaultAsync(o => o.Id == orderId);

                if (order == null)
                {
                    return $"I couldn't find an order with ID **#{orderId}**. Please check the number and try again.";
                }

                // If user is logged in, ensure they own the order, unless they are admin
                if (userId.HasValue)
                {
                    var user = await _context.Users.FindAsync(userId.Value);
                    if (user != null && user.Role != "Admin" && order.UserId != userId.Value)
                    {
                        return "For security reasons, I can only share details about your own orders. Please make sure you are logged in to the correct account.";
                    }
                }
                else
                {
                    return $"I found Order **#{order.Id}**, but to view its details, please log in first.";
                }

                string itemsList = string.Join(", ", order.OrderItems.Select(oi => $"`{oi.Book?.Title}` (x{oi.Quantity})"));
                return $"### 📦 Order Status: Order #{order.Id}\n" +
                       $"- **Date Placed**: {order.OrderDate:MMMM dd, yyyy}\n" +
                       $"- **Shipping To**: {order.ShippingAddress}\n" +
                       $"- **Items**: {itemsList}\n" +
                       $"- **Total**: **${order.TotalAmount:F2}**\n" +
                       $"- **Payment Status**: `{order.PaymentStatus}`\n" +
                       $"- **Delivery Workflow Status**: 🏷️ **{order.Status}**\n\n" +
                       $"*Need help? Contact support or check your account dashboard.*";
            }

            // General order tracking queries (e.g. "where is my order", "track my orders")
            if (cleanQuery.Contains("order") && (cleanQuery.Contains("track") || cleanQuery.Contains("where") || cleanQuery.Contains("status") || cleanQuery.Contains("my")))
            {
                if (!userId.HasValue)
                {
                    return "I can help you track your orders! Please log in first so I can find your purchase history.";
                }

                var userOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value)
                    .OrderByDescending(o => o.OrderDate)
                    .Take(5)
                    .ToListAsync();

                if (!userOrders.Any())
                {
                    return "You haven't placed any orders yet. Once you make a purchase, you'll be able to track it here!";
                }

                var response = "### 📋 Your Recent Orders:\n";
                foreach (var order in userOrders)
                {
                    response += $"- **Order #{order.Id}** ({order.OrderDate:yyyy-MM-dd}): **${order.TotalAmount:F2}** | Status: `{order.Status}`\n";
                }
                response += "\nTo see details for a specific order, write \"Track order #[number]\"";
                return response;
            }

            // 3. Current Promotions / Events
            if (cleanQuery.Contains("promotion") || cleanQuery.Contains("event") || cleanQuery.Contains("campaign") || cleanQuery.Contains("sale"))
            {
                var activeEvents = await _context.Events
                    .Where(e => e.IsActive && e.StartDate <= DateTime.UtcNow && e.EndDate >= DateTime.UtcNow)
                    .ToListAsync();

                if (!activeEvents.Any())
                {
                    return "There are no active promotional campaigns running right now. However, check out our browse page for individual discounted books!";
                }

                var response = "### 🎉 Active Promotions & Campaigns:\n";
                foreach (var ev in activeEvents)
                {
                    response += $"- **{ev.Title}**: {ev.Description} (Save up to **{ev.DiscountPercentage}%**! Valid until {ev.EndDate:MMMM dd, yyyy})\n";
                }
                return response;
            }

            // 4. Authors search
            if (cleanQuery.Contains("author") || cleanQuery.Contains("write") || cleanQuery.Contains("by"))
            {
                var authors = await _context.Authors.ToListAsync();
                Author? foundAuthor = null;

                foreach (var auth in authors)
                {
                    if (cleanQuery.Contains(auth.Name.ToLower()))
                    {
                        foundAuthor = auth;
                        break;
                    }
                }

                if (foundAuthor != null)
                {
                    var booksByAuthor = await _context.Books
                        .Where(b => b.AuthorId == foundAuthor.Id)
                        .ToListAsync();

                    if (!booksByAuthor.Any())
                    {
                        return $"**{foundAuthor.Name}** is one of our authors, but we currently don't have any books listed by them.";
                    }

                    var response = $"### 📚 Books by {foundAuthor.Name}:\n";
                    foreach (var book in booksByAuthor)
                    {
                        string priceStr = book.DiscountPercentage > 0 
                            ? $"~~${book.Price:F2}~~ **${book.DiscountedPrice:F2}** ({book.DiscountPercentage}% off)" 
                            : $"**${book.Price:F2}**";
                        response += $"- **{book.Title}** - {priceStr} | Stock: {book.Stock} units\n";
                    }
                    return response;
                }
            }

            // 5. Category search
            if (cleanQuery.Contains("category") || cleanQuery.Contains("categories") || cleanQuery.Contains("genre") || cleanQuery.Contains("genres"))
            {
                var categories = await _context.Categories.ToListAsync();
                Category? foundCategory = null;

                foreach (var cat in categories)
                {
                    if (cleanQuery.Contains(cat.Name.ToLower()) || cleanQuery.Contains(cat.Slug))
                    {
                        foundCategory = cat;
                        break;
                    }
                }

                if (foundCategory != null)
                {
                    var booksInCat = await _context.Books
                        .Include(b => b.Author)
                        .Where(b => b.CategoryId == foundCategory.Id)
                        .ToListAsync();

                    if (!booksInCat.Any())
                    {
                        return $"We have a **{foundCategory.Name}** category, but no books are in it at the moment.";
                    }

                    var response = $"### 📖 Books in {foundCategory.Name}:\n";
                    foreach (var book in booksInCat)
                    {
                        string priceStr = book.DiscountPercentage > 0 
                            ? $"~~${book.Price:F2}~~ **${book.DiscountedPrice:F2}**" 
                            : $"**${book.Price:F2}**";
                        response += $"- **{book.Title}** by {book.Author?.Name} - {priceStr}\n";
                    }
                    return response;
                }

                // If they just asked for categories list
                var catList = string.Join(", ", categories.Select(c => $"**{c.Name}**"));
                return $"We have the following book categories: {catList}. Write a category name to see books in it!";
            }

            // 6. Specific Book queries
            var booksList = await _context.Books.Include(b => b.Author).Include(b => b.Category).ToListAsync();
            Book? matchedBook = null;
            foreach (var b in booksList)
            {
                if (cleanQuery.Contains(b.Title.ToLower()))
                {
                    matchedBook = b;
                    break;
                }
            }

            if (matchedBook != null)
            {
                string priceInfo = matchedBook.DiscountPercentage > 0 
                    ? $"~~${matchedBook.Price:F2}~~ **${matchedBook.DiscountedPrice:F2}** ({matchedBook.DiscountPercentage}% discount)" 
                    : $"**${matchedBook.Price:F2}**";

                return $"### 📖 Book Details: {matchedBook.Title}\n" +
                       $"- **Author**: {matchedBook.Author?.Name}\n" +
                       $"- **Category**: {matchedBook.Category?.Name}\n" +
                       $"- **Price**: {priceInfo}\n" +
                       $"- **Stock**: {matchedBook.Stock} items available\n" +
                       $"- **Description**: {matchedBook.Description}\n\n" +
                       $"Would you like to purchase this? Simply visit the browse page and click \"Add to Cart\"!";
            }

            // 7. General search for books matching terms
            var searchTerms = cleanQuery.Split(' ');
            var matches = new List<Book>();
            foreach (var book in booksList)
            {
                if (searchTerms.Any(term => term.Length > 2 && (book.Title.ToLower().Contains(term) || book.Description.ToLower().Contains(term))))
                {
                    matches.Add(book);
                }
            }

            if (matches.Any())
            {
                var response = "### 🔍 Matches I found in the Library:\n";
                foreach (var book in matches.Take(5))
                {
                    response += $"- **{book.Title}** by {book.Author?.Name} (${book.DiscountedPrice:F2})\n";
                }
                return response;
            }

            // 8. General Help response if no matches
            return "I'm not sure I understand that query. I can help you find books, browse authors and categories, review active events, or track your orders. " +
                   "Could you please rephrase your request? For example: \"Show me books by George Orwell\" or \"Track order #1\".";
        }

        private bool IsMatch(string input, string pattern)
        {
            return Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase);
        }
    }
}
