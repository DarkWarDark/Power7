using System.Net;
using System.Net.Mail;

namespace Power7.Services
{
    public class EmailService
    {
        private readonly IConfiguration _config;

        public EmailService(IConfiguration config)
        {
            _config = config;
        }

        public async Task SendOrderConfirmationAsync(string toEmail, int orderId, decimal total)
        {
            var host = _config["Mailtrap:Host"];
            var port = int.Parse(_config["Mailtrap:Port"] ?? "2525");
            var username = _config["Mailtrap:Username"];
            var password = _config["Mailtrap:Password"];

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username))
                return;

            using var client = new SmtpClient(host, port)
            {
                Credentials = new NetworkCredential(username, password),
                EnableSsl = true
            };

            var mail = new MailMessage("no-reply@power7.ro", toEmail)
            {
                Subject = $"Confirmation for order Power7 #{orderId}",
                Body = $"Thank you for your order! Order #{orderId} with a total of {total:0.00} RON was confirmed and paid successfully"
            };

            await client.SendMailAsync(mail);
        }
    }
}