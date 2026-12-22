using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;
using appointza.Authentication.Services;
using appointza.Models;
using appointza.Utils;

namespace appointza.FirebaseNotification.Services
{
    public class FirebaseAdminNotificationService
    {
        private static readonly object _firebaseInitLock = new();
        private readonly ILogger<FirebaseAdminNotificationService> _logger;
        private readonly UsersService _usersService;
        private readonly IConfiguration? _configuration;

        public FirebaseAdminNotificationService(
            ILogger<FirebaseAdminNotificationService> logger,
            UsersService usersService,
            IConfiguration? configuration = null)
        {
            _logger = logger;
            _usersService = usersService;
            _configuration = configuration;
            // Don't initialize Firebase here - do it lazily when first needed
        }

        private string? ResolveServiceAccountPath()
        {
            var explicitCandidates = new[]
            {
                _configuration?["ApplicationSettings:firebase:service_account_path"],
                Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS"),
            };

            foreach (var candidate in explicitCandidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate.Trim()))
                {
                    return candidate.Trim();
                }
            }

            var searchDirectories = new[]
            {
                AppContext.BaseDirectory,
                Directory.GetCurrentDirectory(),
                Path.Combine(Directory.GetCurrentDirectory(), ".."),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            }
            .Where(dir => !string.IsNullOrWhiteSpace(dir))
            .Distinct(StringComparer.OrdinalIgnoreCase);

            var possibleFileNames = new[]
            {
                "appointza-a0d00-firebase-adminsdk-fbsvc-a47b9588ba.json",
                "appointza-a0d00-firebase-adminsdk-fbsvc-6b82ca7db4.json",
                "appointza-a0d00-firebase-adminsdk-*.json"
            };

            foreach (var directory in searchDirectories)
            {
                if (!Directory.Exists(directory))
                    continue;

                foreach (var fileName in possibleFileNames)
                {
                    if (fileName.Contains('*'))
                    {
                        var files = Directory.GetFiles(directory, fileName);
                        if (files.Length > 0)
                            return files[0];
                    }
                    else
                    {
                        var path = Path.Combine(directory, fileName);
                        if (File.Exists(path))
                            return path;
                    }
                }
            }

            return null;
        }

        private void InitializeFirebase()
        {
            lock (_firebaseInitLock)
            {
                if (FirebaseApp.DefaultInstance != null)
                    return;

                try
                {
                    var serviceAccountPath = ResolveServiceAccountPath();

                    if (serviceAccountPath == null)
                    {
                        _logger.LogError(
                            "Firebase service account file not found in AppContext.BaseDirectory ({BaseDir}), CurrentDirectory ({CurrDir}), Desktop, Downloads, GOOGLE_APPLICATION_CREDENTIALS, or ApplicationSettings:firebase:service_account_path.",
                            AppContext.BaseDirectory,
                            Directory.GetCurrentDirectory());

                        throw new FileNotFoundException("Service account file not found. Please copy the Firebase service account JSON file (appointza-a0d00-firebase-adminsdk-*.json) to the application directory.");
                    }

                    _logger.LogInformation("Found Firebase service account file at: {ServiceAccountPath}", serviceAccountPath);

#pragma warning disable CS0618
                    var credential = GoogleCredential.FromFile(serviceAccountPath);
#pragma warning restore CS0618
                    var projectId = _configuration?["ApplicationSettings:firebase:project_id"];
                    FirebaseApp.Create(new AppOptions()
                    {
                        Credential = credential,
                        ProjectId = string.IsNullOrWhiteSpace(projectId) ? "appointza-a0d00" : projectId.Trim()
                    });

                    _logger.LogInformation("Firebase Admin SDK initialized successfully with service account file");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to initialize Firebase Admin SDK");
                    throw;
                }
            }
        }

        public static IReadOnlyList<string> GetDistinctPushTokens(Users? user)
        {
            if (user == null)
                return Array.Empty<string>();

            var candidates = new[]
            {
                user.androidpushnotification,
                user.iospushnotification,
                user.webpushnotification,
                user.push_token
            };

            var tokens = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in candidates)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                var trimmed = raw.Trim();
                if (seen.Add(trimmed))
                    tokens.Add(trimmed);
            }
            return tokens;
        }

        public virtual async Task<(bool Success, string? ErrorMessage)> SendNotificationAsync(
            string pushToken,
            string title,
            string body,
            Dictionary<string, string>? data = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pushToken))
                {
                    _logger.LogWarning("Push token is empty");
                    return (false, "Push token is empty");
                }

                if (FirebaseApp.DefaultInstance == null)
                {
                    try
                    {
                        InitializeFirebase();
                    }
                    catch (Exception initEx)
                    {
                        _logger.LogError(initEx, "Failed to initialize Firebase Admin SDK");
                        return (false, $"Failed to initialize Firebase: {initEx.Message}");
                    }
                }

                var messageData = data != null
                    ? new Dictionary<string, string>(data)
                    : new Dictionary<string, string>();

                var message = new Message()
                {
                    Token = pushToken.Trim(),
                    Notification = new Notification()
                    {
                        Title = title,
                        Body = body
                    },
                    Data = messageData,
                    Android = new AndroidConfig()
                    {
                        Priority = Priority.High,
                        Notification = new AndroidNotification()
                        {
                            ChannelId = "fcm_default_channel"
                        }
                    }
                };

                var response = await FirebaseMessaging.DefaultInstance.SendAsync(message);
                _logger.LogInformation("Notification sent successfully. Message ID: {MessageId}", response);
                return (true, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending notification to token");
                return (false, ex.Message);
            }
        }

        private async Task<(bool Success, string? ErrorMessage)> SendToUserAsync(
            long userId,
            string title,
            string body,
            Dictionary<string, string> data)
        {
            var users = await _usersService.Select(new UsersSelectReq { id = userId });
            if (users == null || users.Count == 0)
                return (false, $"User not found: {userId}");

            var user = users.First();
            var tokens = GetDistinctPushTokens(user);
            if (tokens.Count == 0)
                return (false, "User has no push token");

            var errors = new List<string>();
            var anySucceeded = false;

            foreach (var token in tokens)
            {
                var (ok, err) = await SendNotificationAsync(token, title, body, data);
                if (ok)
                {
                    anySucceeded = true;
                }
                else if (!string.IsNullOrWhiteSpace(err))
                {
                    errors.Add(err);
                }
            }

            return anySucceeded
                ? (true, null)
                : (false, errors.Count > 0 ? string.Join("; ", errors.Distinct()) : "Failed to send notification");
        }

        public async Task<(bool Success, string? ErrorMessage)> SendAppointmentSuccessNotificationAsync(long userId, string appointmentDetails)
        {
            try
            {
                return await SendToUserAsync(
                    userId,
                    "Appointment Confirmed ✅",
                    appointmentDetails,
                    new Dictionary<string, string>
                    {
                        { "type", "appointment_success" },
                        { "user_id", userId.ToString() }
                    }
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending appointment success notification for user: {UserId}", userId);
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? ErrorMessage)> SendPaymentSuccessNotificationAsync(long userId, string paymentDetails, decimal amount)
        {
            try
            {
                return await SendToUserAsync(
                    userId,
                    "Payment Successful 💳",
                    $"{paymentDetails}\nAmount: ₹{amount}",
                    new Dictionary<string, string>
                    {
                        { "type", "payment_success" },
                        { "user_id", userId.ToString() },
                        { "amount", amount.ToString() }
                    }
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending payment success notification for user: {UserId}", userId);
                return (false, ex.Message);
            }
        }
    }
}


