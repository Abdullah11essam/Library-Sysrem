using Library_System.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add DbContext with SQLite
builder.Services.AddDbContext<LibraryDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=library.db"));

// Add Cookie Authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Login"; // Redirect back to login if unauthorized
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
    });

// Add Session
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Add services to the container.
builder.Services.AddControllersWithViews();

// Register Custom Chatbot and Email Services
// (We will create these services shortly)
builder.Services.AddScoped<Library_System.Services.BookChatbotService>();
builder.Services.AddScoped<Library_System.Services.EmailService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// Seed Database
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<LibraryDbContext>();
        context.Database.EnsureCreated();
        DbInitializer.Initialize(context);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
    }
}

app.Run();

// Simple Helper to Seed Database
public static class DbInitializer
{
    public static void Initialize(LibraryDbContext context)
    {
        // 1. Seed Categories
        if (!context.Categories.Any())
        {
            var categories = new List<Category>
            {
                new Category { Name = "Fiction", Slug = "fiction", Description = "Novels, short stories, and creative writings." },
                new Category { Name = "Science & Technology", Slug = "science-tech", Description = "Books covering physics, astronomy, computer science, and engineering." },
                new Category { Name = "History", Slug = "history", Description = "Explore past events, historical accounts, and civilizational dynamics." },
                new Category { Name = "Business & Finance", Slug = "business-finance", Description = "Personal development, financial advice, investing, and market economics." },
                new Category { Name = "Biography", Slug = "biography", Description = "Read about the lives, struggles, and achievements of historic individuals." }
            };
            context.Categories.AddRange(categories);
            context.SaveChanges();
        }

        // 2. Seed Authors
        if (!context.Authors.Any())
        {
            var authors = new List<Author>
            {
                new Author { Name = "George Orwell", Bio = "George Orwell was an English novelist, essayist, journalist, and critic, famous for his dystopian masterpiece Nineteen Eighty-Four.", ImageUrl = "https://images.unsplash.com/photo-1544716278-ca5e3f4abd8c?auto=format&fit=crop&q=80&w=200" },
                new Author { Name = "Albert Einstein", Bio = "Albert Einstein was a German-born theoretical physicist, widely acknowledged to be one of the greatest and most influential physicists of all time.", ImageUrl = "https://images.unsplash.com/photo-1507679799987-c73779587ccf?auto=format&fit=crop&q=80&w=200" },
                new Author { Name = "Robert Kiyosaki", Bio = "Robert Toru Kiyosaki is an American businessman and author. Kiyosaki is the founder of Rich Dad Company and famous for Rich Dad Poor Dad.", ImageUrl = "https://images.unsplash.com/photo-1519085360753-af0119f7cbe7?auto=format&fit=crop&q=80&w=200" },
                new Author { Name = "Walter Isaacson", Bio = "Walter Isaacson is an American author, journalist, and professor, known for writing biography bestsellers including Steve Jobs and Leonardo da Vinci.", ImageUrl = "https://images.unsplash.com/photo-1472099645785-5658abf4ff4e?auto=format&fit=crop&q=80&w=200" },
                new Author { Name = "Jane Austen", Bio = "Jane Austen was an English novelist known primarily for her six major novels, which interpret, critique and comment upon the British landed gentry.", ImageUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&q=80&w=200" }
            };
            context.Authors.AddRange(authors);
            context.SaveChanges();
        }

        // 3. Seed Books
        if (!context.Books.Any())
        {
            var fiction = context.Categories.First(c => c.Slug == "fiction");
            var science = context.Categories.First(c => c.Slug == "science-tech");
            var history = context.Categories.First(c => c.Slug == "history");
            var business = context.Categories.First(c => c.Slug == "business-finance");
            var biography = context.Categories.First(c => c.Slug == "biography");

            var orwell = context.Authors.First(a => a.Name == "George Orwell");
            var einstein = context.Authors.First(a => a.Name == "Albert Einstein");
            var kiyosaki = context.Authors.First(a => a.Name == "Robert Kiyosaki");
            var isaacson = context.Authors.First(a => a.Name == "Walter Isaacson");
            var austen = context.Authors.First(a => a.Name == "Jane Austen");

            var books = new List<Book>
            {
                new Book
                {
                    Title = "1984",
                    Description = "A dystopian social science fiction novel and cautionary tale about totalitarian surveillance, control, and state power.",
                    AuthorId = orwell.Id,
                    CategoryId = fiction.Id,
                    Price = 14.99m,
                    DiscountPercentage = 10,
                    Stock = 45,
                    ImageUrl = "https://images.unsplash.com/photo-1543002588-bfa74002ed7e?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Animal Farm",
                    Description = "A satirical allegorical novella reflecting events leading up to the Russian Revolution of 1917 and then into the Stalinist era.",
                    AuthorId = orwell.Id,
                    CategoryId = fiction.Id,
                    Price = 9.99m,
                    DiscountPercentage = 0,
                    Stock = 30,
                    ImageUrl = "https://images.unsplash.com/photo-1541963463532-d68292c34b19?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "The Special and General Theory of Relativity",
                    Description = "Albert Einstein explains the theories of relativity in an accessible format to anyone interested in the foundational mechanics of space and time.",
                    AuthorId = einstein.Id,
                    CategoryId = science.Id,
                    Price = 19.99m,
                    DiscountPercentage = 20,
                    Stock = 15,
                    ImageUrl = "https://images.unsplash.com/photo-1451187580459-43490279c0fa?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Rich Dad Poor Dad",
                    Description = "A financial education classic exploring the difference in mindset, investment strategies, and asset building between the rich and the poor.",
                    AuthorId = kiyosaki.Id,
                    CategoryId = business.Id,
                    Price = 16.99m,
                    DiscountPercentage = 0,
                    Stock = 50,
                    ImageUrl = "https://images.unsplash.com/photo-1592496431122-2349e0fbc666?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Steve Jobs",
                    Description = "The exclusive, bestselling biography of Apple's co-founder Steve Jobs, portraying a life of intense passion, creative genius, and revolution.",
                    AuthorId = isaacson.Id,
                    CategoryId = biography.Id,
                    Price = 24.99m,
                    DiscountPercentage = 15,
                    Stock = 25,
                    ImageUrl = "https://images.unsplash.com/photo-1531297484001-80022131f5a1?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                },
                new Book
                {
                    Title = "Pride and Prejudice",
                    Description = "A romantic novel of manners following the turbulent relationship between Elizabeth Bennet and Fitzwilliam Darcy.",
                    AuthorId = austen.Id,
                    CategoryId = fiction.Id,
                    Price = 12.49m,
                    DiscountPercentage = 5,
                    Stock = 40,
                    ImageUrl = "https://images.unsplash.com/photo-1512820790803-83ca734da794?auto=format&fit=crop&q=80&w=400",
                    CreatedAt = DateTime.UtcNow
                }
            };
            context.Books.AddRange(books);
            context.SaveChanges();
        }

        // 4. Seed Users
        if (!context.Users.Any())
        {
            // ===== Admin Accounts =====
            var adminUsers = new List<User>
            {
                new User
                {
                    Username = "admin",
                    Email = "admin@library.com",
                    PasswordHash = HashPassword("admin123"),
                    Role = "Admin"
                },
                new User
                {
                    Username = "superadmin",
                    Email = "superadmin@library.com",
                    PasswordHash = HashPassword("super123"),
                    Role = "Admin"
                },
                new User
                {
                    Username = "manager",
                    Email = "manager@library.com",
                    PasswordHash = HashPassword("manager123"),
                    Role = "Admin"
                },
                new User
                {
                    Username = "admin_abdullah",
                    Email = "abdullah@library.com",
                    PasswordHash = HashPassword("Abdullah@2026"),
                    Role = "Admin"
                }
            };

            // ===== Customer Accounts =====
            var customerUsers = new List<User>
            {
                new User
                {
                    Username = "user",
                    Email = "user@library.com",
                    PasswordHash = HashPassword("user123"),
                    Role = "Customer"
                },
                new User
                {
                    Username = "john",
                    Email = "john@example.com",
                    PasswordHash = HashPassword("john123"),
                    Role = "Customer"
                }
            };

            context.Users.AddRange(adminUsers);
            context.Users.AddRange(customerUsers);
            context.SaveChanges();
        }

        // 5. Seed Events
        if (!context.Events.Any())
        {
            var events = new List<Event>
            {
                new Event
                {
                    Title = "Summer Book Festival",
                    Description = "Kick off summer with 20% off Science & Technology books, and 10% off Fiction!",
                    DiscountPercentage = 20,
                    StartDate = DateTime.UtcNow.AddDays(-2),
                    EndDate = DateTime.UtcNow.AddDays(7),
                    IsActive = true
                },
                new Event
                {
                    Title = "Mid-Year Literary Campaign",
                    Description = "Special discounts on bestselling biographies and business titles to boost your knowledge.",
                    DiscountPercentage = 15,
                    StartDate = DateTime.UtcNow.AddDays(-5),
                    EndDate = DateTime.UtcNow.AddDays(15),
                    IsActive = true
                }
            };
            context.Events.AddRange(events);
            context.SaveChanges();
        }
    }

    private static string HashPassword(string password)
    {
        using var sha256 = SHA256.Create();
        var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
        var builder = new StringBuilder();
        foreach (var b in bytes)
        {
            builder.Append(b.ToString("x2"));
        }
        return builder.ToString();
    }
}
