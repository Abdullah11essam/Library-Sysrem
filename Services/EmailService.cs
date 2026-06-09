using Library_System.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Library_System.Services
{
    public class EmailService
    {
        private readonly LibraryDbContext _context;

        public EmailService(LibraryDbContext context)
        {
            _context = context;
        }

        // Send simulated email notification to a specific user
        public async Task<bool> SendEmailAsync(int? userId, string recipientEmail, string subject, string body)
        {
            try
            {
                var email = new EmailNotification
                {
                    UserId = userId,
                    RecipientEmail = recipientEmail,
                    Subject = subject,
                    Body = body,
                    SentAt = DateTime.UtcNow,
                    IsRead = false
                };

                _context.EmailNotifications.Add(email);
                await _context.SaveChangesAsync();

                // Console logging for verification
                Console.WriteLine($"[SIMULATED EMAIL SENT] TO: {recipientEmail} | SUBJECT: {subject}");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EMAIL ERROR] {ex.Message}");
                return false;
            }
        }

        // Send broadcast announcement to all users and all subscribers
        public async Task<int> SendBroadcastAnnouncementAsync(string subject, string body)
        {
            try
            {
                // Get all users
                var users = await _context.Users.ToListAsync();
                // Get all additional subscribers that aren't registered users
                var subscribers = await _context.NewsletterSubscriptions.ToListAsync();

                var sentCount = 0;
                var processedEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // Send to registered users
                foreach (var user in users)
                {
                    if (!processedEmails.Contains(user.Email))
                    {
                        await SendEmailAsync(user.Id, user.Email, subject, body);
                        processedEmails.Add(user.Email);
                        sentCount++;
                    }
                }

                // Send to additional newsletter subscribers
                foreach (var sub in subscribers)
                {
                    if (!processedEmails.Contains(sub.Email))
                    {
                        await SendEmailAsync(null, sub.Email, subject, body);
                        processedEmails.Add(sub.Email);
                        sentCount++;
                    }
                }

                return sentCount;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[BROADCAST ERROR] {ex.Message}");
                return 0;
            }
        }

        // Fetch logs for Admin UI
        public async Task<List<EmailNotification>> GetAllEmailLogsAsync()
        {
            return await _context.EmailNotifications
                .Include(e => e.User)
                .OrderByDescending(e => e.SentAt)
                .ToListAsync();
        }

        // Fetch user specific notifications
        public async Task<List<EmailNotification>> GetUserNotificationsAsync(int userId)
        {
            return await _context.EmailNotifications
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.SentAt)
                .ToListAsync();
        }

        // Mark as read
        public async Task MarkAsReadAsync(int notificationId)
        {
            var notification = await _context.EmailNotifications.FindAsync(notificationId);
            if (notification != null)
            {
                notification.IsRead = true;
                await _context.SaveChangesAsync();
            }
        }
    }
}
