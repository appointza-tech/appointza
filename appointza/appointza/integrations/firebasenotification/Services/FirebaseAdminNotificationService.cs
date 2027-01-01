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
        private readonly IServiceScopeFactory? _scopeFactory;

        public FirebaseAdminNotificationService(
            ILogger<FirebaseAdminNotificationService> logger,
            UsersService usersService,
            IConfiguration? configuration = null,
            IServiceScopeFactory? scopeFactory = null)
        {
            _logger = logger;
            _usersService = usersService;
            _configuration = configuration;
            _scopeFactory = scopeFactory;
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
                Path.Combine(AppContext.BaseDirectory, "firebase"),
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

        /// <summary>
        /// Optional inline service account JSON (no file needed on the server):
        /// ApplicationSettings:firebase:service_account_json, FIREBASE_SERVICE_ACCOUNT_JSON,
        /// or FIREBASE_SERVICE_ACCOUNT_JSON_BASE64.
        /// </summary>
        private string? ResolveServiceAccountJson()
        {
            var candidates = new[]
            {
                _configuration?["ApplicationSettings:firebase:service_account_json"],
                Environment.GetEnvironmentVariable("FIREBASE_SERVICE_ACCOUNT_JSON"),
            };
            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.TrimStart().StartsWith("{"))
                {
                    return candidate.Trim();
                }
            }

            var base64 = Environment.GetEnvironmentVariable("FIREBASE_SERVICE_ACCOUNT_JSON_BASE64");
            if (!string.IsNullOrWhiteSpace(base64))
            {
                try
                {
                    var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim()));
                    if (decoded.TrimStart().StartsWith("{"))
                    {
                        return decoded;
                    }
                }
                catch (FormatException)
                {
                    _logger.LogError("FIREBASE_SERVICE_ACCOUNT_JSON_BASE64 is not valid base64");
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
                    GoogleCredential credential;
                    var inlineJson = ResolveServiceAccountJson();
                    if (inlineJson != null)
                    {
#pragma warning disable CS0618
                        credential = GoogleCredential.FromJson(inlineJson);
#pragma warning restore CS0618
                        _logger.LogInformation("Using Firebase service account JSON from configuration/environment");
                    }
                    else
                    {
                        var serviceAccountPath = ResolveServiceAccountPath();

                        if (serviceAccountPath == null)
                        {
                            _logger.LogError(
                                "Firebase service account not found. Push notifications cannot be sent. Put appointza-a0d00-firebase-adminsdk-*.json next to appointza.exe ({BaseDir}) or the working directory ({CurrDir}), or set ApplicationSettings:firebase:service_account_path / GOOGLE_APPLICATION_CREDENTIALS / FIREBASE_SERVICE_ACCOUNT_JSON.",
                                AppContext.BaseDirectory,
                                Directory.GetCurrentDirectory());

                            throw new FileNotFoundException("Service account file not found. Please copy the Firebase service account JSON file (appointza-a0d00-firebase-adminsdk-*.json) to the application directory.");
                        }

                        _logger.LogInformation("Found Firebase service account file at: {ServiceAccountPath}", serviceAccountPath);

#pragma warning disable CS0618
                        credential = GoogleCredential.FromFile(serviceAccountPath);
#pragma warning restore CS0618
                    }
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
                            ChannelId = "fcm_default_channel",
                            Sound = "default"
                        }
                    },
                    Apns = new ApnsConfig()
                    {
                        Headers = new Dictionary<string, string> { { "apns-priority", "10" } },
                        Aps = new Aps() { Sound = "default" }
                    },
                    Webpush = new WebpushConfig()
                    {
                        Headers = new Dictionary<string, string> { { "Urgency", "high" } }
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

        /// <summary>Send a push to every device token stored for one user. Never throws.</summary>
        public virtual async Task<(bool Success, string? ErrorMessage)> SendToUserAsync(
            long userId,
            string title,
            string body,
            string type,
            Dictionary<string, string>? extraData = null)
        {
            try
            {
                if (userId <= 0)
                    return (false, "User id is required");
                var data = BuildData(type, userId, extraData);
                return await SendToUserAsync(userId, title, body, data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Push send failed for user {UserId}", userId);
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Send a push to the business side of an organisation: the owner account(s) whose
        /// users.organisationid is this organisation, plus active staff linked through the staff table
        /// (staff users keep organisationid = 0). Never throws.
        /// </summary>
        public virtual async Task<(bool Success, string? ErrorMessage)> SendToOrganisationAsync(
            long organisationId,
            string title,
            string body,
            string type,
            Dictionary<string, string>? extraData = null,
            long excludeUserId = 0)
        {
            try
            {
                if (organisationId <= 0)
                    return (false, "Organisation id is required");

                var recipients = await _usersService.SelectOrganisationPushRecipients(organisationId);
                var sentTokens = new HashSet<string>(StringComparer.Ordinal);
                var anySucceeded = false;
                var errors = new List<string>();
                var attempted = 0;

                foreach (var user in recipients)
                {
                    if (excludeUserId > 0 && user.id == excludeUserId)
                        continue;

                    foreach (var token in GetDistinctPushTokens(user))
                    {
                        if (!sentTokens.Add(token))
                            continue;
                        attempted++;
                        var (ok, err) = await SendNotificationAsync(token, title, body, BuildData(type, user.id, extraData));
                        if (ok) anySucceeded = true;
                        else if (!string.IsNullOrWhiteSpace(err)) errors.Add(err);
                    }
                }

                if (attempted == 0)
                    return (false, "Organisation has no push tokens");

                return anySucceeded
                    ? (true, null)
                    : (false, errors.Count > 0 ? string.Join("; ", errors.Distinct()) : "Failed to send notification");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Push send failed for organisation {OrganisationId}", organisationId);
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Fire-and-forget booking push to a customer and/or the business. Failures are logged only,
        /// so a push problem can never break a booking, cancel or reschedule.
        /// </summary>
        public void QueueBookingPush(
            long customerUserId,
            long organisationId,
            string? customerTitle,
            string? organisationTitle,
            string body,
            string type,
            Dictionary<string, string>? extraData = null)
        {
            // Copy the extra data: the caller may reuse or change the dictionary after returning.
            var dataCopy = extraData != null ? new Dictionary<string, string>(extraData) : null;
            var scopeFactory = _scopeFactory;
            _ = Task.Run(async () =>
            {
                // The HTTP request (and its DI scope) may be finished by the time this runs,
                // so resolve a fresh service from a new scope when DI is available.
                IServiceScope? scope = null;
                try
                {
                    var sender = this;
                    if (scopeFactory != null)
                    {
                        scope = scopeFactory.CreateScope();
                        sender = scope.ServiceProvider.GetRequiredService<FirebaseAdminNotificationService>();
                    }

                    if (customerUserId > 0 && !string.IsNullOrWhiteSpace(customerTitle))
                    {
                        var (ok, err) = await sender.SendToUserAsync(customerUserId, customerTitle!, body, type, dataCopy);
                        if (!ok) _logger.LogInformation("Customer push ({Type}) not delivered to user {UserId}: {Error}", type, customerUserId, err);
                    }

                    if (organisationId > 0 && !string.IsNullOrWhiteSpace(organisationTitle))
                    {
                        var (ok, err) = await sender.SendToOrganisationAsync(organisationId, organisationTitle!, body, type, dataCopy, excludeUserId: customerUserId);
                        if (!ok) _logger.LogInformation("Business push ({Type}) not delivered for organisation {OrganisationId}: {Error}", type, organisationId, err);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Booking push ({Type}) failed", type);
                }
                finally
                {
                    scope?.Dispose();
                }
            });
        }

        private static Dictionary<string, string> BuildData(string type, long userId, Dictionary<string, string>? extraData)
        {
            var data = extraData != null
                ? new Dictionary<string, string>(extraData)
                : new Dictionary<string, string>();
            data["type"] = type ?? "";
            data["user_id"] = userId.ToString();
            return data;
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
                    $"{paymentDetails}\nAmount: {InrFormatter.Format(amount)}",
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


