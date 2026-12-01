using System.Text.RegularExpressions;

namespace AMRTechHub.Services
{
    // Email/SMS delivery stub: records every outbound message to logs/outbound-notifications.log
    // so the workflow is complete without an external provider. Swap the Write method for a
    // real SMTP/SMS gateway later without touching callers.
    public class OutboundMessenger
    {
        private readonly ILogger<OutboundMessenger> _logger;
        private readonly string _logPath;

        public OutboundMessenger(ILogger<OutboundMessenger> logger, IWebHostEnvironment env)
        {
            _logger = logger;
            _logPath = Path.Combine(env.ContentRootPath, "logs", "outbound-notifications.log");
        }

        public void SendToContact(string? contact, string subject, string body)
        {
            if (string.IsNullOrWhiteSpace(contact)) return;

            string cleanContact = contact.Trim();
            if (cleanContact.Contains('@'))
                SendEmail(cleanContact, subject, body);
            else if (Regex.IsMatch(cleanContact, @"^\d{11}$"))
                SendSms(cleanContact, body);
        }

        public void SendEmail(string to, string subject, string body) => Write("EMAIL", to, subject, body);

        public void SendSms(string phone, string message) => Write("SMS", phone, "Repair update", message);

        private void Write(string channel, string to, string subject, string body)
        {
            try
            {
                string? folder = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                string entry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{channel}] to={to} | subject={subject} | {body}{Environment.NewLine}";
                File.AppendAllText(_logPath, entry);
                _logger.LogInformation("Outbound {Channel} to {To}: {Subject} - {Body}", channel, to, subject, body);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to record outbound {Channel} message.", channel);
            }
        }
    }
}
